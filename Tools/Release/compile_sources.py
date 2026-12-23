#!/usr/bin/env python3
"""Compile game/editor C# against actual Unity assemblies. NOT a substitute for Play Mode or a player build.
Use a Unity 6000.4.9f1 installation, its built-in UGUI/TMP and pinned com.unity.inputsystem 1.19.0 source."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--data",type=Path,required=True,help="Editor's Data directory")
    p.add_argument("--input-package",type=Path,required=True,help="Extracted com.unity.inputsystem package root")
    p.add_argument("--dotnet",type=Path,required=True,help="dotnet executable (SDK 10 host tested)")
    p.add_argument("--out",type=Path,required=True,help="Scratch output directory, outside Assets/")
    p.add_argument("--version-executable",type=Path,help="Optional: query the matching Editor with -version (does not load the project). Reject a version other than the one in ProjectVersion.txt.")
    p.add_argument("--only-game",action="store_true",help="Reuse package assemblies already compiled by this command")
    a=p.parse_args(); data=a.data.resolve(); inp=a.input_package.resolve(); out=a.out.resolve(); dotnet=a.dotnet.resolve()
    if a.version_executable:
        import re
        requested=re.search(r'(?m)^m_EditorVersion: ([^\s]+)$',(ROOT/"ProjectSettings/ProjectVersion.txt").read_text(encoding="utf-8-sig"))
        try:
            arg=subprocess.run([str(a.version_executable.resolve()),"-version"],capture_output=True,text=True,encoding="utf-8",
                               errors="replace",timeout=30,check=True)
        except (OSError,subprocess.SubprocessError) as ex:p.error("Cannot verify the Editor version: "+str(ex))
        if not requested or requested[1] not in (arg.stdout+"\n"+arg.stderr).split():p.error("Editor CLI version differs from ProjectVersion.txt")
        print("Verified Editor version via -version:",requested[1],flush=True)
    if (ROOT/"Assets") in [out,*out.parents]:p.error("Output must be outside Assets/")
    out.mkdir(exist_ok=True,parents=True)
    if json.loads((inp/"package.json").read_text(encoding="utf-8-sig"))["version"]!="1.19.0":p.error("Wrong Input System package")
    ui=data/"Resources/PackageManager/BuiltInPackages/com.unity.ugui/Runtime"
    csc=data/"DotNetSdkRoslyn/csc.dll"
    engine=data/"Managed/UnityEngine"
    # These are exactly the profiles distributed with this Editor. Do not substitute
    # .NET 10 runtime assemblies merely because the host for Roslyn is .NET 10.
    profile=[data/"NetStandard/ref/2.1.0/netstandard.dll",*sorted((data/"NetStandard/compat/2.1.0/shims").rglob("*.dll"))]
    common=[*profile,*sorted(engine.glob("UnityEngine*.dll"))]
    edit=[*sorted(engine.glob("UnityEditor*.dll"))]
    uivers=[f"UNITY_{y}_{m}_OR_NEWER" for y in range(2017,2024) for m in range(1,5)]+[f"UNITY_6000_{m}_OR_NEWER" for m in range(5)]
    defines=["UNITY_64","UNITY_STANDALONE","UNITY_STANDALONE_LINUX","ENABLE_INPUT_SYSTEM","ENABLE_AUDIO","ENABLE_PHYSICS","ENABLE_PHYSICS2D","ENABLE_TERRAIN","ENABLE_ANIMATION","ENABLE_UNITYEVENTS","NET_STANDARD_2_1","NET_STANDARD_2_0","CSHARP_7_OR_LATER","CSHARP_7_3_OR_NEWER","UNITY_ASSERTIONS",*uivers]
    def src(root,exclude=()):
        return sorted(f for f in root.rglob("*.cs") if not any(item in f.relative_to(root).parts for item in exclude))
    def compile(name,files,refs=(),extra=(),android=False):
        dll=out/(name+".dll"); rsp=out/(name+".rsp")
        refs=list(dict.fromkeys([*common,*refs]))
        symbols=[x for x in defines if not(android and x in ("UNITY_STANDALONE","UNITY_STANDALONE_LINUX"))]+(["UNITY_ANDROID"] if android else [])
        lines=["-nologo","-utf8output","-nostdlib+","-target:library","-langversion:9","-unsafe","-optimize+","-deterministic+","-warn:2",f'-out:"{dll}"',"-define:"+(";".join([*symbols,*extra]))]+[f'-r:"{x}"' for x in refs]+[f'"{x}"' for x in files]
        rsp.write_text("\n".join(lines), encoding="utf-8", newline="\n"); env=dict(os.environ,DOTNET_ROLL_FORWARD="Major",DOTNET_CLI_TELEMETRY_OPTOUT="1",DOTNET_CLI_FORCE_UTF8_ENCODING="1")
        proc=subprocess.run([str(dotnet),str(csc),"@"+str(rsp)],env=env,capture_output=True,text=True,encoding="utf-8",errors="replace")
        (out/(name+".log")).write_text(proc.stdout+proc.stderr, encoding="utf-8", newline="\n")
        if proc.returncode:
            print((proc.stdout+proc.stderr)[-16000:],file=sys.stderr);raise SystemExit(proc.returncode)
        print(f"PASS {name}: {len(files)} source files",flush=True);return dll
    bridge=out/"Unity.InternalAPIEngineBridge.004.dll";ugui=out/"UnityEngine.UI.dll";tmp=out/"Unity.TextMeshPro.dll";inputs=out/"Unity.InputSystem.dll"
    if not a.only_game:
        compile(bridge.stem,src(ui/"InternalBridge"))
        compile(ugui.stem,src(ui/"UGUI"),[bridge],["PACKAGE_PHYSICS","PACKAGE_PHYSICS2D","PACKAGE_TILEMAP","PACKAGE_ANIMATION","PACKAGE_UITOOLKIT","PACKAGE_INPUTSYSTEM"])
        compile(tmp.stem,src(ui/"TMP"),[ugui,bridge])
        specs=json.loads((inp/"InputSystem/Unity.InputSystem.asmdef").read_text(encoding="utf-8-sig"))["versionDefines"]
        active=[v["define"] for v in specs if v["name"] in {"Unity","com.unity.modules.xr","com.unity.modules.physics","com.unity.modules.physics2d","com.unity.ugui"} and not v["expression"].startswith("6000.5")]
        compile(inputs.stem,src(inp/"InputSystem",{"InputForUI"}),[ugui,bridge],active)
    # Unity's default Assembly-CSharp also includes the original TMP example and URP
    # readme scripts. Keep them in the smoke check even though they ship in no scene.
    game=src(ROOT/"Assets/Scripts",{"Editor"})+src(ROOT/"Assets/TextMesh Pro/Examples & Extras/Scripts")+src(ROOT/"Assets/TutorialInfo/Scripts",{"Editor"})
    editor=[f for f in (ROOT/"Assets/Scripts").rglob("*.cs") if "Editor" in f.relative_to(ROOT/"Assets/Scripts").parts]
    editor+=src(ROOT/"Assets/Editor") if (ROOT/"Assets/Editor").exists() else []
    editor+=src(ROOT/"Assets/TutorialInfo/Scripts/Editor")
    deps=[bridge,ugui,tmp,inputs,*sorted((ROOT/"Assets/GoogleMobileAds").glob("*.dll"))]
    # The vendor editor extension is a separate asmdef with optional targeting hooks.
    vendor=[*sorted((ROOT/"Assets/ExternalDependencyManager/Editor").rglob("*.dll"))]
    platformtools=[x for x in (data/"Tools/BuildPipeline").glob("UnityEditor*.dll")]
    compile("GoogleMobileAds.Editor",src(ROOT/"Assets/GoogleMobileAds/Editor"),[*deps,*edit,*vendor,*platformtools],["UNITY_EDITOR","UNITY_EDITOR_LINUX"])
    runtime=compile("Assembly-CSharp",game,[*deps,*edit],["UNITY_EDITOR","UNITY_EDITOR_LINUX"])
    compile("Assembly-CSharp-Editor",sorted(editor),[*deps,*edit,runtime],["UNITY_EDITOR","UNITY_EDITOR_LINUX"])
    # Second pass with no editor symbols verifies the release player takes no editor-only dependency.
    compile("CubeShift.PlayerCompile",game,deps)
    compile("CubeShift.AndroidPlayerCompile",game,deps,android=True)
    print("Real compiler/reference smoke passed. This does not run an Editor or produce a Unity player.")
if __name__=="__main__": main()
