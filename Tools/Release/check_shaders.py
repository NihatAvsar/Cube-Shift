#!/usr/bin/env python3
"""Optional standalone HLSL smoke using Microsoft DXC (no Unity process/license).

The project's actual HLSLPROGRAM text and the Editor's untouched, pinned URP
headers are used. This does not compile ShaderLab, recreate Unity keyword/code
generation or guarantee the target-2.5 GPU/device support of an imported asset.
No dependency is downloaded or installed by this script.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SHADERS = (
    "Assets/Art/CircuitSignalInk.shader",
    "Assets/Art/FloorContact.shader",
    "Assets/Scripts/Audio/Effects/Resources/CubeShiftEffects/SignalShard.shader",
)
PIPELINES = ("com.unity.render-pipelines.core",
             "com.unity.render-pipelines.universal",
             "com.unity.render-pipelines.universal-config")
PIN = "17.4.0"
CORE = 'Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl'
BACKENDS = (
    ("dxil-desktop", "D3D11", False, False),
    ("spirv-desktop", "VULKAN", False, False),
    ("spirv-mobile", "VULKAN", True, False),
    ("spirv-mobile-fp16", "VULKAN", True, True),
)


class CheckError(RuntimeError):
    pass


def require(ok, detail):
    if not ok: raise CheckError(detail)


def extract_shader(path):
    """Extract only this simple project's one HLSLPROGRAM; leave ordinary HLSL
    preprocessing intact. Unexpected ShaderLab pragmas must not disappear."""
    text=path.read_text(encoding="utf-8-sig")
    require('"RenderPipeline"="UniversalPipeline"' in text,path.name+": expected URP pass")
    blocks=re.findall(r"\bHLSLPROGRAM\b(.*?)\bENDHLSL\b",text,re.S)
    require(len(blocks)==1 and not re.search(r"\b(?:HLSLINCLUDE|CGPROGRAM|CGINCLUDE)\b",text),
            path.name+": unsupported multiple/shared shader blocks")
    targets={}; entries={}; source=[]
    for line in blocks[0].splitlines(keepends=True):
        if m:=re.match(r"\s*#\s*pragma\s+(.*)$",line):
            words=m[1].split()
            require(len(words)==2 and words[0] in ("target","vertex","fragment"),
                    path.name+": unmodeled Unity pragma: "+m[1])
            key,value=words
            require(key not in targets,path.name+": duplicate pragma "+key);targets[key]=value
            if key in ("vertex","fragment"):
                require(re.fullmatch(r"[A-Za-z_]\w*",value),path.name+": invalid entry point")
                entries[key]=value
            source.append("\n") # preserve source-relative line numbers
        else:
            source.append(line)
    require(set(entries)=={"vertex","fragment"},path.name+": need both explicit entries")
    target=targets.get("target","2.5") # Unity's default unextended graphics target
    require(re.fullmatch(r"[0-9]\.[0-9]",target),path.name+": invalid Unity target")
    code="".join(source)
    require(re.search(r'^\s*#\s*include\s+"'+re.escape(CORE)+r'"',code,re.M),
            path.name+": actual pinned Core.hlsl include missing")
    return code,entries,target.replace(".","")


def packages(official):
    official=official.resolve()
    lock=json.loads((ROOT/"Packages/packages-lock.json").read_text(encoding="utf-8-sig"))["dependencies"]
    for name in PIPELINES:
        metadata=official/name/"package.json"
        require(metadata.is_file(),f"missing official package {name} at {official.name}")
        actual=json.loads(metadata.read_text(encoding="utf-8-sig"))
        want=lock.get(name,{}).get("version")
        require(want==PIN and actual.get("version")==want and actual.get("name")==name,
                f"{name}: project lock/version mismatch (required {PIN}, project {want}, include {actual.get('version')})")
    require((official/PIPELINES[1]/"ShaderLibrary/Core.hlsl").is_file(),"URP Core.hlsl missing")
    return official


def unity_macro():
    text=(ROOT/"ProjectSettings/ProjectVersion.txt").read_text(encoding="utf-8-sig")
    m=re.search(r"^m_EditorVersion: (\d+)\.(\d+)\.(\d+)[a-z]\d+",text,re.M)
    require(m,"unknown project's Unity version")
    major,minor,patch=map(int,m.groups())
    require(minor<10 and patch<10,"inspect editor major/minor/patch macro before compiling")
    return str(major*100+minor*10+patch)


def verify_dxil(blob, stage):
    """Check genuine DXIL program, container extent and expected shader kind."""
    require(len(blob)>=32 and blob[:4]==b"DXBC","missing DXIL container")
    _,size,count=struct.unpack_from("<III",blob,20)
    require(size==len(blob) and 1<=count<=64 and 32+4*count<=size,"invalid DXIL header")
    programs=0
    for offset in struct.unpack_from(f"<{count}I",blob,32):
        require(offset+8<=size,"invalid DXIL part")
        length=struct.unpack_from("<I",blob,offset+4)[0]
        require(offset+8+length<=size,"truncated DXIL part")
        if blob[offset:offset+4]==b"DXIL":
            programs+=1
            require(length>=24 and blob[offset+16:offset+20]==b"DXIL","empty DXIL program")
            version=struct.unpack_from("<I",blob,offset+8)[0]
            require(version>>16== (1 if stage=="vertex" else 0),"DXIL shader kind mismatch")
    require(programs==1,"expected one DXIL program part")


def verify_spirv(blob, stage, entry):
    """Check SPIR-V magic, complete instruction stream, actual entry and execution
    model. DXC additionally runs its built-in target validator (never -Vd)."""
    require(len(blob)>=20 and len(blob)%4==0,"truncated SPIR-V module")
    words=struct.unpack(f"<{len(blob)//4}I",blob)
    require(words[0]==0x07230203 and words[3]>1 and words[4]==0,"invalid SPIR-V header")
    i=5; entries=[]
    while i<len(words):
        count,op=words[i]>>16,words[i]&65535
        require(count>0 and i+count<=len(words),"invalid SPIR-V instruction")
        if op==15: # OpEntryPoint: execution model, id, NUL-terminated name, interface ids
            require(count>=4,"invalid OpEntryPoint")
            raw=struct.pack(f"<{count-3}I",*words[i+3:i+count])
            require(b"\0" in raw,"unterminated entry name")
            entries.append((words[i+1],raw.split(b"\0",1)[0].decode("utf8")))
        i+=count
    require(entries==[(0 if stage=="vertex" else 4,entry)],f"SPIR-V entry/model mismatch: {entries}")


def invoke(compiler,args,cwd):
    return subprocess.run([str(compiler),*map(str,args)],cwd=cwd,capture_output=True,
                          text=True,encoding="utf-8",errors="replace",timeout=60)


def diagnostics(message):
    """Print project warnings and retain vendor warnings in the report, without
    editing includes/suppressing compiler warnings or treating them as errors."""
    warnings=[]
    for line in message.splitlines():
        if "warning:" not in line: continue
        m=re.match(r"^(.+?):(\d+):(\d+): warning: (.+)$",line)
        if m:
            path=m[1].replace("\\","/")
            vendor="/Packages/" in path # exact include root created by this tool
            file=path.split("/Packages/",1)[1] if vendor else path.rsplit("/",1)[-1]
            warnings.append(dict(origin="vendor" if vendor else "project",file=file,line=int(m[2]),message=m[4]))
        else:
            warnings.append(dict(origin="compiler",message=line))
    return warnings


def optional_executable(name, label):
    if not name: return None
    path=shutil.which(name)
    require(path,label+" executable not found")
    return Path(path).resolve()


def compile_args(source, dest, stage, entry, target, mode, directory):
    label,api,mobile,fp16=mode
    profile=("vs" if stage=="vertex" else "ps")+"_6_"+("2" if fp16 else "0")
    args=["-E",entry,"-T",profile,"-HV","2021","-I",directory,
          "-D",f"SHADER_API_{api}=1","-D",f"SHADER_STAGE_{stage.upper()}=1",
          "-D","UNITY_COMPILER_DXC=1","-D",f"SHADER_TARGET={target}",
          "-D",f"UNITY_VERSION={unity_macro()}"]
    if api=="VULKAN":
        args+=["-spirv","-fspv-target-env=vulkan1.1"]
    if mobile: args+=["-D","SHADER_API_MOBILE=1"]
    if fp16: args+=["-enable-16bit-types"]
    return [*args,source,"-Fo",dest]


def precision_stress():
    """Synthetic CPU rounding-boundary model, NOT a shader/GPU execution.

    Compare the old early half assignment to float math and one half conversion
    at the final bounded alpha, over the actual contact and chip edge formulas.
    Fused arithmetic, interpolator behavior and derivative hardware may differ.
    """
    floor,_,_=extract_shader(ROOT/SHADERS[1])
    shard,_,_=extract_shader(ROOT/SHADERS[2])
    for code,values in ((floor,("d2","fade","alpha")),(shard,("d","coverage","alpha"))):
        for name in values:
            require(re.search(r"\bfloat\s+"+name+r"\s*=",code),f"{name}: premature narrowing of edge math")
        require(re.search(r"return\s*\(half4\)\s*float4\(",code),"missing deliberate final output cast")
    def quant(v,size):
        return struct.unpack(size,struct.pack(size,v))[0]
    def float32(v): return quant(v,"<f")
    def half(v): return quant(v,"<e")
    def bound(x): return max(0.0,min(1.0,x))
    def fade(d2,edge):
        t=bound((d2-edge)/(1-edge))
        return 1-t*t*(3-2*t)
    def cover(d,pixel_span): return bound(.5-d/max(pixel_span,.035))

    results={}
    def measure(name,samples):
        old_peak=new_peak=0.0
        count=0
        for ref,old,new in samples:
            require(0<=old<=1 and 0<=new<=1,name+": alpha escaped the normalized range")
            old_peak=max(old_peak,abs(old-ref));new_peak=max(new_peak,abs(new-ref));count+=1
        require(count>1000 and new_peak<=old_peak and new_peak<=0.00025,
                f"{name}: final normalized binary16 alpha exceeded its numerical budget")
        results[name]=dict(samples=count,old_max_absolute_alpha_error=old_peak,new_max_absolute_alpha_error=new_peak)
        print(f"PASS synthetic {name}: {count:,} bounded samples; peak alpha error {old_peak:.8f} → {new_peak:.8f}")

    def radial_samples():
        # Runtime contact opacity is at most .39 and is supplied as float.
        for i in range(-64,65):
            x=float32(i/64)
            for j in range(-64,65):
                z=float32(j/64)
                exact=x*x+z*z
                distance=float32(float32(x*x)+float32(z*z))
                for opacity in (.006,.1,.23,.39):
                    a=float32(opacity)
                    yield (a*fade(exact,.18),
                           half(bound(a*half(fade(half(distance),half(.18))))),
                           half(bound(float32(a*float32(fade(distance,float32(.18)))))))
    def chamfer_samples():
        # Synthetic signed distances and fwidth samples; the production shader
        # still computes the real derivative. Vertex alpha is already compact.
        for i in range(-1000,1001):
            d=float32(i/2500)
            for pixel in (0,.01,.035,.075,.15,.25):
                width=float32(pixel)
                for alpha in (0,.2,.5,.85,1):
                    a=half(alpha)
                    yield (a*cover(d,width),half(bound(a*half(cover(d,width)))),
                           half(bound(float32(a*float32(cover(d,width))))))
    measure("floor radial",radial_samples())
    measure("chamfer derivative",chamfer_samples())
    require(fade(0,.18)==1 and fade(1,.18)==0 and fade(2,.18)==0,
            "radial coverage must vanish at and beyond radius one")
    require(cover(0,0)==.5 and cover(-1,0)==1 and cover(1,0)==0,
            "chip edge center/support or zero derivative clamp changed")
    return results


def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--packages",required=True,type=Path,help="official Unity 6000.4.9f1 BuiltInPackages or equivalent pinned package root")
    p.add_argument("--dxc",default="dxc",help="Microsoft DirectXShaderCompiler executable on PATH or absolute/relative path")
    p.add_argument("--spirv-val",help="optional separate Khronos SPIRV-Tools validator executable")
    p.add_argument("--dxv",help="optional separate Microsoft DXIL validator executable")
    p.add_argument("--report",type=Path,help="optional summary JSON, no generated shader binaries")
    a=p.parse_args(argv)
    try:
        compiler=shutil.which(a.dxc)
        require(compiler,"standalone Microsoft DXC is required; no compiler fallback to Unity")
        compiler=Path(compiler).resolve()
        spirv_val=optional_executable(a.spirv_val,"spirv-val")
        dxv=optional_executable(a.dxv,"dxv")
        official=packages(a.packages)
        require(not Path(tempfile.gettempdir()).resolve().is_relative_to(ROOT),
                "set TEMP/TMPDIR outside project: scratch shader source must not enter Unity")
        results=[]
        with tempfile.TemporaryDirectory(prefix="cubeshift-shaders-") as tmp:
            directory=Path(tmp)
            # Only exact pinned packages are visible to the include resolver. No
            # modified headers, fake helper functions or project includes shadow them.
            include=directory/"Packages"; include.mkdir()
            for name in PIPELINES:
                source=official/name; dest=include/name
                try: dest.symlink_to(source,target_is_directory=True)
                except OSError: shutil.copytree(source,dest) # Windows with symlinks disabled
            v=invoke(compiler,["--version"],directory)
            require(v.returncode==0 and v.stdout.strip(),"could not identify DXC version")
            print("Compiler:",v.stdout.strip())
            for shader in SHADERS:
                code,entries,target=extract_shader(ROOT/shader)
                source=directory/(Path(shader).stem+".hlsl");source.write_text(code,encoding="utf-8",newline="\n")
                for mode in BACKENDS:
                    for stage,entry in entries.items():
                        label=mode[0]
                        dest=directory/(source.stem+"-"+label+"-"+stage+".bin")
                        r=invoke(compiler,compile_args(source,dest,stage,entry,target,mode,directory),directory)
                        require(r.returncode==0 and dest.is_file(),f"{source.stem}/{label}/{stage}: DXC exit {r.returncode}\n{r.stdout}{r.stderr}")
                        blob=dest.read_bytes()
                        external=None
                        if mode[1]=="VULKAN":
                            verify_spirv(blob,stage,entry)
                            if spirv_val:
                                validator=invoke(spirv_val,["--target-env","vulkan1.1",dest],directory)
                                require(validator.returncode==0,f"{label}/{stage} spirv-val: {validator.stderr}{validator.stdout}")
                                external="spirv-val"
                        else:
                            verify_dxil(blob,stage)
                            if dxv:
                                validator=invoke(dxv,[dest],directory)
                                require(validator.returncode==0 and "Validation succeeded" in validator.stdout+validator.stderr,
                                        f"{label}/{stage} dxv: {validator.stderr}{validator.stdout}")
                                external="dxv"
                        warnings=diagnostics(r.stdout+"\n"+r.stderr)
                        vendor=sum(w["origin"]=="vendor" for w in warnings)
                        results.append(dict(shader=shader,configuration=label,stage=stage,entry=entry,
                                            shaderlab_target=int(target)/10,bytes=len(blob),sha256=hashlib.sha256(blob).hexdigest(),
                                            external_validator=external,warnings=warnings))
                        print(f"PASS {source.stem:18} {label:19} {stage:8} {len(blob):6} bytes"
                              +(f"; {external}" if external else "")+
                              (f"; {vendor} vendor warning(s), {len(warnings)-vendor} project/compiler warning(s)" if warnings else ""))
                        for w in warnings:
                            if w["origin"]!="vendor": print("  WARNING",w.get("file",""),w.get("line",""),w["message"])
            # A genuinely invalid token in an entry point must fail for a code
            # error. Never alter the project or any vendor header for this check.
            code,entries,target=extract_shader(ROOT/SHADERS[0])
            changed,count=re.subn(r"(return\s+)input\.color;",r"\1qa_undefined_colour;",code)
            require(count==1,"negative-control location changed; inspect rather than fake a failure")
            bad=directory/"invalid.hlsl";bad.write_text(changed,encoding="utf-8",newline="\n")
            dest=directory/"must-not-compile.bin"
            r=invoke(compiler,compile_args(bad,dest,"fragment",entries["fragment"],target,BACKENDS[0],directory),directory)
            require(r.returncode!=0 and "qa_undefined_colour" in r.stderr and not dest.exists(),
                    "invalid actual shader was not rejected for the expected source error")
            synthetic=precision_stress()
            if a.report:
                a.report.write_text(json.dumps(dict(ok=True,compiler=v.stdout.strip(),urp=PIN,results=results,
                    negative_control="undefined fragment symbol rejected",synthetic_precision=synthetic,unity_imported=False,gpu_tested=False),indent=2)+"\n",
                    encoding="utf-8",newline="\n")
        vendor_warnings=sum(w["origin"]=="vendor" for r in results for w in r["warnings"])
        other_warnings=sum(w["origin"]!="vendor" for r in results for w in r["warnings"])
        print(f"PASS: {len(results)} standalone entry-point compilations against pinned URP/Core {PIN}; "
              f"{sum(bool(r['external_validator']) for r in results)} separate validator passes; negative control rejected.")
        print(f"Warnings (not suppressed): {vendor_warnings} vendor occurrences, {other_warnings} project/compiler occurrences.")
        print("Not a Unity import, ShaderLab/variant compilation, shader-model-2.5 guarantee, device or GPU run.")
        return 0
    except (CheckError,OSError,ValueError,subprocess.TimeoutExpired) as e:
        print("FAIL: "+str(e),file=sys.stderr);return 1


if __name__=="__main__":sys.exit(main())
