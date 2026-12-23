#!/usr/bin/env python3
"""Structural Unity import preflight. No mock GameObjects and no claim of executing the native importer."""
import argparse
import json
from pathlib import Path
import re
import sys
from check_project import ROOT,RIG,SCENES,EXTERNAL,documents,need,project_index

# Versioned package identifiers verified directly against the specified packages' .meta files;
# --unity-data / --input-package verify them again against a local official installation.
PACKAGES={
 'com.unity.ugui':('2.0.0',{
  'f4688fdb7df04437aeb418b961361dc5':'Runtime/TMP/TextMeshProUGUI.cs',
  '71c1514a6bd24e1e882cebbe1904ce04':'Runtime/TMP/TMP_FontAsset.cs',
  '76c392e42b5098c458856cdf6ecaaaa1':'Runtime/UGUI/EventSystem/EventSystem.cs',
  'fe87c0e1cc204ed48ad3b37840f39efc':'Runtime/UGUI/UI/Core/Image.cs',
  'dc42784cf147c0c48a680349fa168899':'Runtime/UGUI/UI/Core/GraphicRaycaster.cs',
  '0cd44c1031e13a943bb63640046fad76':'Runtime/UGUI/UI/Core/Layout/CanvasScaler.cs'}),
 'com.unity.render-pipelines.universal':('17.4.0',{
  '933532a4fcc9baf4fa0491de14d08ed7':'Shaders/Lit.shader',
  'de640fe3d0db1804a85f9fc8f5cadab6':'Runtime/UniversalRendererData.cs',
  'bf2edee5c58d82540a51f03df9d42094':'Runtime/Data/UniversalRenderPipelineAsset.cs',
  'd0353a89b1f911e48b9e16bdc9f2e058':'Editor/AssetVersion.cs'}),
 'com.unity.inputsystem':('1.19.0',{
  'ca9f5fa95ffab41fb9a615ab714db018':'InputSystem/Plugins/PlayerInput/DefaultInputActions.inputactions',
  '01614664b831546d2ae94a42149d80ac':'InputSystem/Plugins/UI/InputSystemUIInputModule.cs'})}
BUILTIN={'0000000000000000f000000000000000','0000000000000000e000000000000000'}
DYNAMIC={'CubeShiftSound/contact-atlas':'.bytes','CubeShiftEffects/SignalShard':'.shader','CubeShift/Atlas':'.asset','CubeShift/CircuitSignalInk':'.mat','CubeShift/FloorContact':'.mat'}
SERIALIZED={'.asset','.prefab','.mat','.unity'}

def field(body,key):
    m=re.search(r'^  '+key+r': \{fileID: (-?\d+)\}$',body,re.M)
    if not m:raise ValueError(key+' field missing')
    return int(m[1])
def fields(body,key,items):
    hit=re.search(r'^  '+key+r':(?: \[\])?\n((?:  - '+items+r'\{fileID: -?\d+\}\n)*)',body,re.M)
    need(hit is not None,'missing serialized list '+key)
    return [int(n) for n in re.findall(r'fileID: (-?\d+)',hit[1])]
def hierarchy(path,doc):
    """Test both directions of component ownership, ordered children, roots and cycles."""
    owner={};tf={};parents={};listed={};roots_declared=None
    for obj,(kind,body) in doc.items():
        if kind==1:
            ids=fields(body,'m_Component','component: ')
            need(len(ids)==len(set(ids)),f'{path}: component listed twice on {obj}')
            transforms=[i for i in ids if i in doc and doc[i][0] in (4,224)]
            need(len(transforms)==1,f'{path}: missing/extra transform on {obj}')
            for i in ids:
                need(i in doc and i not in owner and field(doc[i][1],'m_GameObject')==obj,f'{path}: wrong owner for {i}')
                owner[i]=obj
        elif kind in (4,224):
            tf[obj]=field(body,'m_GameObject');parents[obj]=field(body,'m_Father')
            listed[obj]=fields(body,'m_Children','')
        elif kind==1660057539:
            need(roots_declared is None,f'{path}: repeated root declaration')
            roots_declared=fields(body,'m_Roots','')
    for i,(_,body) in doc.items():
        if re.search(r'^  m_GameObject: ',body,re.M):need(i in owner,f'{path}: unattached component {i}')
    for i,parent in parents.items():
        children=listed[i];need(len(children)==len(set(children)),f'{path}: repeated child under {i}')
        need(all(child in tf and parents[child]==i for child in children),f'{path}: missing/reparented child under {i}')
        need(not parent or parent in tf and i in listed[parent],f'{path}: not present in parent for {i}')
        ancestors={i};current=parent
        while current:
            need(current not in ancestors,f'{path}: transform loop at {i}')
            ancestors.add(current);current=parents[current]
    roots={i for i,p in parents.items() if not p}
    if path.suffix=='.unity':
        need(roots_declared and len(roots_declared)==len(roots) and set(roots_declared)==roots,f'{path}: wrong scene roots')
    else:need(len(roots)==1 and roots_declared is None,f'{path}: wrong prefab roots')
    return len(owner)
def play_camera(doc):
    """Camera.main must resolve to the actual active orthographic player view + listener.
    Validate hierarchy activation, not merely that a Camera component exists."""
    def scalar(body,key):
        m=re.search(r'^  '+re.escape(key)+r': ([^\n]+)$',body,re.M)
        need(m is not None,'missing camera/rig value: '+key)
        return m[1]
    cameras=[body for kind,body in doc.values() if kind==20]
    need(len(cameras)==1,'campaign rig needs exactly one play camera')
    c=cameras[0];holder=field(c,'m_GameObject');go=doc[holder][1]
    need(scalar(go,'m_TagString')=='MainCamera' and scalar(c,'m_Enabled')=='1','Camera.main is unavailable')
    transforms={field(body,'m_GameObject'):(i,body) for i,(k,body) in doc.items() if k in (4,224)}
    seen=set();item=transforms[holder]
    while item:
        fid,body=item;need(fid not in seen,'camera hierarchy cycle');seen.add(fid)
        owner=field(body,'m_GameObject');need(scalar(doc[owner][1],'m_IsActive')=='1','camera parent or camera is disabled')
        parent=field(body,'m_Father')
        item=(parent,doc[parent][1]) if parent else None
    need(scalar(c,'orthographic')=='1' and float(scalar(c,'orthographic size'))>0,'expected ordinary orthographic play')
    near=float(scalar(c,'near clip plane'));far=float(scalar(c,'far clip plane'))
    need(0<near<far,'invalid camera clipping range')
    need(field(c,'m_TargetTexture')==0 and scalar(c,'m_TargetDisplay')=='0','camera renders to a different output')
    viewport=re.search(r'^  m_NormalizedViewPortRect:\n    serializedVersion: \d+\n    x: 0\n    y: 0\n    width: 1\n    height: 1$',c,re.M)
    need(viewport,'play camera must fill the primary viewport')
    visible_layers(c,'m_CullingMask','play camera')
    listeners=[b for k,b in doc.values() if k==81 and scalar(b,'m_Enabled')=='1']
    need(len(listeners)==1 and field(listeners[0],'m_GameObject')==holder,'active camera/listener mismatch')

def visible_layers(body,key,label):
    mask=re.search(r'^  '+key+r':\n    serializedVersion: \d+\n    m_Bits: (\d+)',body,re.M)
    need(mask and int(mask[1])&9==9,label+' hides actor/floor or printed transparent effects')

def renderer_profiles(idx):
    graphics=(ROOT/'ProjectSettings/GraphicsSettings.asset').read_text(encoding='utf-8-sig')
    quality=(ROOT/'ProjectSettings/QualitySettings.asset').read_text(encoding='utf-8-sig')
    def target(text,key):
        match=re.search(r'^\s*'+key+r':\s*(?:- )?'+EXTERNAL.pattern,text,re.M)
        need(match is not None and int(match[1])==11400000,key+' expected an imported pipeline reference')
        return idx.get(match[2])
    default=target(graphics,'m_CustomRenderPipeline')
    sections=quality.split('  m_QualitySettings:\n',1)[1].split('  m_TextureMipmapLimitGroupNames:',1)[0]
    profiles=[part for part in sections.split('  - serializedVersion: ') if '    name: ' in part]
    platform=quality.split('  m_PerPlatformDefaultQuality:',1)[1]
    checked=set()
    for os in ('Android','iPhone','Standalone'):
        found=re.search(r'^    '+os+r': (\d+)$',platform,re.M)
        need(found and int(found[1])<len(profiles),os+' unknown default quality level')
        source=profiles[int(found[1])];profile=re.search(r'^    name: ([^\n]+)',source,re.M)[1]
        pipeline=target(source,'customRenderPipeline');need(pipeline and pipeline.is_file(),os+' default pipeline missing')
        if os=='Standalone':need(pipeline==default,'desktop fallback pipeline differs from intended quality asset')
        if pipeline in checked:continue
        checked.add(pipeline);pairs=documents(pipeline);bound=pairs[11400000][1]
        need('guid: bf2edee5c58d82540a51f03df9d42094' in bound,pipeline.name+' is not a universal pipeline')
        refs=EXTERNAL.findall(bound.split('  m_RendererDataList:',1)[1].split('  m_DefaultRendererIndex:',1)[0])
        selector=int(re.search(r'^  m_DefaultRendererIndex: (\d+)',bound,re.M)[1]);need(selector<len(refs),'bad default renderer index')
        renderer=idx.get(refs[selector][1]);need(renderer and renderer.is_file(),profile+' renderer missing')
        doc=documents(renderer)[11400000][1]
        need('guid: de640fe3d0db1804a85f9fc8f5cadab6' in doc,'missing UniversalRendererData')
        for name in ('m_OpaqueLayerMask','m_TransparentLayerMask'):
            visible_layers(doc,name,profile)
        scale=float(re.search(r'^  m_RenderScale: ([\d.]+)$',bound,re.M)[1]);need(.25<=scale<=2,profile+' invalid render scale')
        print(f'{profile}: {pipeline.name} → {renderer.name}; opaque/transparent layers 0 and 3 visible; internal render scale {scale:g}.')
    need(len(checked)==2,'expected distinct mobile and desktop profiles')
def check(unity_data=None,input_package=None):
    idx=project_index();manifest=json.loads((ROOT/'Packages/manifest.json').read_text(encoding='utf-8-sig'))['dependencies']
    lock=json.loads((ROOT/'Packages/packages-lock.json').read_text(encoding='utf-8-sig'))['dependencies']
    package_files={}
    for package,(version,ids) in PACKAGES.items():
        need(manifest.get(package)==version and lock.get(package,{}).get('version')==version,package+' version differs from import evidence')
        package_files.update(ids)
        if unity_data:
            base=input_package if package=='com.unity.inputsystem' else unity_data/'Resources/PackageManager/BuiltInPackages'/package
            pkg=json.loads((base/'package.json').read_text(encoding='utf-8-sig'))
            need(pkg.get('name')==package and pkg.get('version')==version,'installed package mismatch: '+package)
            for guid,rel in ids.items():
                source=base/rel;meta=Path(str(source)+'.meta')
                need(source.is_file() and re.search(r'^guid: '+guid+r'$',meta.read_text(encoding='utf-8-sig'),re.M),
                     'missing official package GUID: '+rel)
    # Check every production Resources.Load call, not just a separate curator's checklist.
    expected=set()
    for script in (ROOT/'Assets/Scripts').rglob('*.cs'):
        if 'Editor' in script.relative_to(ROOT).parts:continue
        raw=script.read_text(encoding='utf-8-sig')
        constants=dict(re.findall(r'const string (\w+)\s*=\s*"([^"]+)"',raw))
        for typ,expr in re.findall(r'Resources\.Load<([\w.]+)>\(([^)]+)\)',raw):
            key=expr.strip().strip('"') if expr.strip().startswith('"') else constants.get(expr.strip())
            need(key and key in DYNAMIC,f'{script.name}: untracked runtime resource {expr}')
            expected.add(key)
    need(expected==set(DYNAMIC),'runtime resource manifest no longer matches production call sites')
    dynamic={}
    for res in (ROOT/'Assets').rglob('Resources'):
        if not res.is_dir() or 'Editor' in res.relative_to(ROOT).parts:continue
        for name,ext in DYNAMIC.items():
            path=res/(name+ext)
            if path.is_file():
                need(name not in dynamic,'duplicate Resources key: '+name);dynamic[name]=path
    need(dynamic.keys()==DYNAMIC.keys(),'missing runtime-loaded atlas, audio or shader')
    roots=[SCENES/'MainMenu.unity',*(SCENES/f'Level_{n:02}.unity' for n in range(1,51)),*dynamic.values()]
    dest_ids={};visited=set();packages=set();edges=0;components=0
    for path in roots:
        if path in visited:continue
        visited.add(path);need(path.is_file() and Path(str(path)+'.meta').is_file(),f'missing asset + .meta: {path}')
        if path.suffix.lower() not in SERIALIZED:continue
        doc=dest_ids.get(path)
        if doc is None:doc=dest_ids[path]=documents(path)
        if path.suffix in ('.unity','.prefab'):components+=hierarchy(path,doc)
        for _,body in doc.values():
            for fileid,g,t in EXTERNAL.findall(body):
                edges+=1;fid=int(fileid)
                if g in BUILTIN:need(t=='0',f'{path}: bad builtin reference type');continue
                if g in package_files:
                    src=package_files[g]
                    if src.endswith('.cs'):need(fid==11500000,f'{path}: package script ID mismatch')
                    elif src.endswith('.shader'):need(fid==4800000,f'{path}: package shader ID mismatch')
                    packages.add(g);continue
                dest=idx.get(g)
                need(dest is not None and dest.is_file(),f'{path}: unresolved external GUID {g}')
                if dest.suffix.lower() in SERIALIZED:
                    if dest not in dest_ids:dest_ids[dest]=documents(dest)
                    need(fid in dest_ids[dest],f'{path}: missing {dest.name} local ID {fid}')
                elif dest.suffix.lower() in ('.cs','.shader','.ttf'):
                    expected={'.cs':11500000,'.shader':4800000,'.ttf':12800000}[dest.suffix.lower()]
                    need(fid==expected,f'{path}: invalid typed {dest.name} ID {fid}')
                roots.append(dest)
    # Protect atlas presentation against an asset pointing at the wrong scene's data while still being valid YAML.
    atlas=dynamic['CubeShift/Atlas'];main=dest_ids[atlas][11400000][1];level_list=main.split('  levels:\n',1)[1]
    attached=[idx.get(g) for _,g,_ in EXTERNAL.findall(level_list)]
    need(attached==[ROOT/'Assets/Levels'/f'Level_{n:02}.asset' for n in range(1,51)],'atlas selection order differs from numbered scenes')
    play_camera(dest_ids[RIG]);renderer_profiles(idx)
    print(f'PASS: {len(visited)} reachable files from 51 shipping scenes + {len(DYNAMIC)} runtime resources; {edges} typed external references; {components} owned hierarchy components, coherent child trees/roots; {len(packages)} declared external package GUIDs.')
    if unity_data:print(f'PASS: {len(package_files)} package GUIDs independently verified from the installed pinned URP, uGUI/TMP and Input System metadata (no native importer).')
def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--unity-data',type=Path);p.add_argument('--input-package',type=Path);a=p.parse_args(argv)
    if bool(a.unity_data)!=bool(a.input_package):p.error('supply both package paths or neither')
    try:check(a.unity_data,a.input_package)
    except (KeyError,IndexError,ValueError,OSError) as e:print('FAIL: '+str(e),file=sys.stderr);return 1
    return 0
if __name__=='__main__':raise SystemExit(main())
