#!/usr/bin/env python3
"""Fail fast on broken Unity scene entry wiring without requiring a licensed Editor."""
from pathlib import Path
import argparse
import re
import sys

ROOT = Path(__file__).resolve().parents[2]
SCENES = ROOT / "Assets/Scenes"
LEVELS = ROOT / "Assets/Levels"
RIG = ROOT / "Assets/Prefabs/CampaignRig.prefab"
GUID = re.compile(r"^guid: ([0-9a-f]{32})$", re.M)
DOC = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?\n(.*?)(?=^--- !u!|\Z)", re.M | re.S)
REF = re.compile(r"\{fileID: (-?\d+)\}")
EXTERNAL = re.compile(r"\{fileID:\s*(-?\d+),\s*guid:\s*([0-9a-f]{32}),\s*type:\s*(\d+)\}")

class ProjectError(ValueError):
    pass

def need(test, message):
    if not test: raise ProjectError(message)

def documents(file):
    rows = [(int(k),int(i),s) for k,i,s in DOC.findall(file.read_text(encoding="utf8"))]
    need(rows and len({i for _,i,_ in rows}) == len(rows), f"bad/missing/duplicated serialized objects: {file}")
    return {i:(k,s) for k,i,s in rows}

def verify_local_refs(file, docs):
    ids = set(docs)
    for i,(_,body) in docs.items():
        missing = {int(x) for x in REF.findall(body)} - ids - {0}
        need(not missing, f"{file}:{i} has dangling internal references {missing}")

def project_index():
    index = {}
    for m in sorted((ROOT/"Assets").rglob("*.meta")):
        match = GUID.search(m.read_text(encoding="utf-8-sig",errors="replace"))
        if match:
            g=match[1]; original=Path(str(m)[:-5])
            need(g not in index, f"duplicate GUID {g}: {m}, {index.get(g)}")
            index[g]=original
    return index

def asset_ref(source,field,path,index):
    # Check both the destination GUID and the target object's local ID.
    match = re.search(r"^  " + field + r": (" + EXTERNAL.pattern + r")$", source, re.M)
    need(match, f"{field}: serialized asset reference missing for {path.name}")
    file_id,g,_ = int(match[2]), match[3], match[4]
    need(index.get(g)==path, f"{field}: points to {index.get(g)}, not {path}")
    return file_id

def check_rig(index):
    docs=documents(RIG); verify_local_refs(RIG,docs)
    roots = [i for i,(k,s) in docs.items() if k in (4,224) and re.search(r"^  m_Father: \{fileID: 0\}",s,re.M)]
    need(len(roots)==1, "rig must have exactly one prefab root")
    target=int(re.search(r"^  m_GameObject: \{fileID: (-?\d+)\}",docs[roots[0]][1],re.M)[1])
    need("  m_Name: CampaignRig" in docs[target][1], "prefab root has wrong name")
    behaviours = [s for k,s in docs.values() if k==114]
    def find_script(name):
        found=[s for s in behaviours if re.search(r"^  m_EditorClassIdentifier: .*\."+name+r"$",s,re.M)]
        need(len(found)==1, f"rig must have one {name}; found {len(found)}")
        source = next((p for p in index.values() if p.name==name+".cs"), None)
        need(source is not None, f"script missing: {name}")
        need(asset_ref(found[0],"m_Script",source,index)==11500000, f"invalid script id {name}")
        return found[0]
    for name in ("PlayerCubeController","PlayerInputHandler","LevelManager","CameraFollow"):
        find_script(name)
    builder=find_script("LevelBuilder")
    refs = re.findall(r"^  (\w+Prefab): (.*)$",builder,re.M)
    need(len(refs)==17, f"rig expects 17 wired tile slots, got {len(refs)}")
    for field, ref in refs:
        m=EXTERNAL.fullmatch(ref); need(m, field+" missing")
        dest=index.get(m[2]); need(dest and dest.is_file() and dest.suffix==".prefab", f"{field} missing prefab")
        objs=documents(dest); need(int(m[1]) in objs and objs[int(m[1])][0]==1, f"{field}: bad prefab root ID")
        verify_local_refs(dest,objs)
    for link in ("levelManager","playerTransform"):
        need(re.search(r"^  "+link+r": \{fileID: [1-9]\d*\}$",builder,re.M), f"no {link} on shared rig")
    need("m_Name: GeneratedTiles" not in RIG.read_text(encoding="utf-8-sig"), "shared rig includes stale baked tiles")
    return target

def check_project(count=50):
    index=project_index(); rigid=check_rig(index)
    settings=(ROOT/"ProjectSettings/EditorBuildSettings.asset").read_text(encoding="utf-8-sig")
    actual=[(int(e),ROOT/p,g) for e,p,g in re.findall(r"^  - enabled: (\d+)\n    path: ([^\n]+)\n    guid: (\w+)$",settings,re.M)]
    names=["MainMenu"]+[f"Level_{n:02d}" for n in range(1,count+1)]
    expected=[SCENES/(name+".unity") for name in names]
    need([p for e,p,g in actual if e]==expected,"build scene list must be ordered MainMenu then 01..50, no active sample scenes")
    for enabled,path,guid in actual:
        need(index.get(guid)==path, f"build scene GUID mismatch: {path}")
    known=set()
    for i,name in enumerate(names[1:],1):
        scene=SCENES/(name+".unity"); level=LEVELS/(name+".asset"); docs=documents(scene)
        verify_local_refs(scene,docs)
        components=[body for kind,body in docs.values() if kind==114]
        need(len(components)==1 and "CampaignSceneEntry" in components[0], name+" needs exactly one entry component")
        entry=components[0]
        need(asset_ref(entry,"m_Script",ROOT/"Assets/Scripts/LevelDesign/CampaignSceneEntry.cs",index)==11500000,name+" bad entry binding")
        need(asset_ref(entry,"gameplayRig",RIG,index)==rigid, name+" bad gameplay prefab fileID")
        need(asset_ref(entry,"level",level,index)==11400000, name+" bad data fileID")
        need(level not in known, name+" reuses a previous asset"); known.add(level)
        data=documents(level); need(data.get(11400000,[None])[0]==114, name+" missing level object")
        need(re.search(r"^  levelName: "+name+r"$",data[11400000][1],re.M), name+" serialized level ID mismatched")
    return len(actual),len(known)

def main():
    try:
        scenes,levels=check_project()
        print(f"PASS: {scenes} shipping scene entries; {levels} unique authored assets; one fully wired shared rig; all local scene/rig/prefab links resolve.")
    except (ProjectError, OSError, ValueError) as exc:
        print(f"FAIL: {exc}",file=sys.stderr); return 1
    return 0

if __name__=="__main__": raise SystemExit(main())
