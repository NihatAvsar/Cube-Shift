"""Check the serialized objects the shipping rig *actually* instantiates.

A valid path to an arbitrary prefab is insufficient: swapping normal and goal
slots, a reimported script GUID, or opposite cube paint invalidate a certificate.
This reader only supports the Text Serialization subset used by the shared rig.
"""
from __future__ import annotations
import colorsys
import re
from pathlib import Path
from level_data import DataError

# slot => (expected prefab, effect script on its referenced root)
SLOTS = {
    "normalTilePrefab": ("NormalTile", "NormalTile"), "startTilePrefab": ("START", "NormalTile"),
    "goalTilePrefab": ("Goal_BehindDoor", "GoalTile"), "redBreakableTilePrefab": ("LEFT_Red_Breaks", "BreakableTile"),
    "breakableExitTilePrefab": ("BreakableExit", "NormalTile"), "yellowButtonTilePrefab": ("RIGHT_Yellow_OpensDoor", "ButtonTile"),
    "yellowDoorTilePrefab": ("DoorTile_YellowGate", "DoorTile"), "greenJumpTilePrefab": ("UP_Green_Jumps", "JumpTile"),
    "jumpLandingTilePrefab": ("JumpLanding", "NormalTile"), "iceSlide1Prefab": ("DOWN_Ice_Slide_1", "IceTile"),
    "iceSlide2Prefab": ("Ice_Slide_Middle", "IceTile"), "iceSlide3Prefab": ("Ice_Slide_Middle", "IceTile"),
    "iceLandingPrefab": ("IceLanding", "NormalTile"), "pressurePlatePrefab": ("PressurePlateTile", "PressurePlateTile"),
    "toggleBridgePrefab": ("ToggleBridgeTile", "ToggleBridgeTile"), "oneTimeTilePrefab": ("OneTimeTile", "OneTimeTile"),
    "turntablePrefab": ("TurntableTile", "TurntableTile"),
}
# World-axis identity at spawn; these agree with the independent integer-roll model.
PANELS = {"Top": ("Blue", (0,1,0), 1), "Bottom": ("White", (0,-1,0), 0),
          "Front": ("Green", (0,0,1), 4), "Back": ("Purple", (0,0,-1), 5),
          "Left": ("Red", (-1,0,0), 2), "Right": ("Yellow", (1,0,0), 3)}
DOC = re.compile(r"^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\Z)",re.M|re.S)


def ensure(ok, message):
    if not ok: raise DataError(message)


def one(items, context):
    found=list(items)
    ensure(len(found)==1, f"{context}: expected one, found {len(found)}")
    return found[0]


def field(body, name):
    return one(re.findall(r"^  "+re.escape(name)+r": ([^\n]+)$",body,re.M),"serialized "+name)


def meta(path):
    return one(re.findall(r"^guid: ([0-9a-f]{32})$",Path(str(path)+".meta").read_text(encoding="utf-8-sig"),re.M),str(path)+".meta")


def docs(text, context):
    rows=[(int(i),(int(kind),s)) for kind,i,s in DOC.findall(text)]
    collections=dict(rows)
    ensure(rows and len(rows)==len(collections),context+": missing or duplicated Unity objects")
    return collections


def external(body, key, guid, fileid, context, ref_type=3):
    m=re.fullmatch(r"\{fileID: (-?\d+), guid: ([0-9a-f]{32}), type: (\d+)\}",field(body,key))
    ensure(m and m[2]==guid and int(m[3])==ref_type and (fileid is None or int(m[1])==fileid),
           f"{context}: {key} points to the wrong asset/object")
    return int(m[1])


def owner(body):
    return int(one(re.findall(r"^  m_GameObject: \{fileID: (-?\d+)\}$",body,re.M),"component owner"))


def component(objects, parent, kind, context):
    return one(((i,s) for i,(k,s) in objects.items() if k==kind and owner(s)==parent),context)


def named_object(objects,name):
    i,s=one(((i,s) for i,(k,s) in objects.items() if k==1 and field(s,"m_Name")==name),name)
    ensure(field(s,"m_IsActive")=="1",name+" is inactive")
    return i


def vector(body,key,names):
    raw=field(body,key)
    axes=re.findall(r"([xyzw]): ([-+.eE\d]+)",raw)
    ensure("".join(k for k,_ in axes)==names,f"{key}: unexpected vector syntax {raw}")
    return tuple(float(v) for _,v in axes)


def check_tile(root, prefab_name, script_name, referenced_root, text):
    path="tile prefab "+prefab_name
    objects=docs(text,path)
    ensure(referenced_root in objects and objects[referenced_root][0]==1 and
           field(objects[referenced_root][1],"m_IsActive")=="1",path+": referenced root not an active GameObject")
    _,transform=component(objects,referenced_root,4,path+" root Transform")
    ensure(field(transform,"m_Father")=="{fileID: 0}",path+": slot references a child, not the root")
    # Assets currently declare exactly one behavioural component; silently permitting an
    # additional effect/helper here would overstate what the independent model proves.
    behaviour=one((s for k,s in objects.values() if k==114),path+" behaviour")
    ensure(owner(behaviour)==referenced_root and field(behaviour,"m_Enabled")=="1",path+": disabled or detached effect")
    external(behaviour,"m_Script",meta(root/"Assets/Scripts/Tiles"/(script_name+".cs")),11500000,path)
    for call in re.findall(r"^\s*m_Calls:([^\n]*)$",text,re.M):
        ensure(call.strip()=="[]",path+": unmodeled persistent Unity event")


def check_level_file(file, script_guid):
    objects=docs(file.read_text(encoding="utf-8-sig"),file.name)
    ensure(len(objects)==1 and objects.get(11400000,(-1,None))[0]==114,file.name+": not one root LevelData")
    body=objects[11400000][1]
    external(body,"m_Script",script_guid,11500000,file.name)
    ensure(owner(body)==0 and field(body,"m_Enabled")=="1",file.name+": disabled or attached LevelData")


def actual_colour(path,label):
    value=one(re.findall(r"^    - _BaseColor: \{r: ([.\d]+), g: ([.\d]+), b: ([.\d]+), a: ([.\d]+)\}$",
                         path.read_text(encoding="utf-8-sig"),re.M),str(path)+" _BaseColor")
    r,g,b,a=map(float,value); hue,saturation,value=colorsys.rgb_to_hsv(r,g,b); hue*=360
    warm=label=="Red" and (hue>=330 or hue<=25)
    bands={"Yellow":(30,75),"Green":(76,175),"Blue":(180,262),"Purple":(263,329)}
    hue_ok=warm or (label in bands and bands[label][0]<=hue<=bands[label][1])
    ok=(saturation<=.2 and value>=.65) if label=="White" else (hue_ok and saturation>=.2 and value>=.3)
    ensure(a>=.8 and ok,str(path)+": authored base colour no longer reads "+label)


def check_no_shipping_solution_reads(root):
    """Keep explicit designer-solution reads in Editor/QA, not the player's notebook."""
    scripts=Path(root)/"Assets/Scripts"
    for path in scripts.rglob("*.cs"):
        if "Editor" in path.relative_to(scripts).parts:
            continue
        body=re.sub(r"//[^\n]*|/\*[\s\S]*?\*/","",path.read_text(encoding="utf-8-sig"))
        ensure(not re.search(r"\.\s*VerifiedSolution\b",body),
               str(path.relative_to(root))+": shipping gameplay reads the designer's VerifiedSolution")


def check_rig(root, rig_text=None):
    root=Path(root)
    rig=root/"Assets/Prefabs/CampaignRig.prefab"
    objects=docs(rig.read_text(encoding="utf-8-sig") if rig_text is None else rig_text,"CampaignRig")
    builder=one((s for k,s in objects.values() if k==114 and
                 "Assembly-CSharp::CubeShift.LevelDesign.LevelBuilder" in s),"LevelBuilder")
    for slot,(name,script) in SLOTS.items():
        prefab=root/"Assets/Prefabs/Tiles"/(name+".prefab")
        rid=external(builder,slot,meta(prefab),None,"CampaignRig")
        check_tile(root,name,script,rid,prefab.read_text(encoding="utf-8-sig"))
    player=named_object(objects,"Player")
    player_tr,_=component(objects,player,4,"Player transform")
    tracker=one((s for k,s in objects.values() if k==114 and owner(s)==player
                 and "Assembly-CSharp::CubeShift.Player.CubeFaceTracker" in s),"player CubeFaceTracker")
    external(tracker,"m_Script",meta(root/"Assets/Scripts/Player/CubeFaceTracker.cs"),11500000,"player")
    rig_panel=named_object(objects,"CubeFacePanels")
    panel_id,transform=component(objects,rig_panel,4,"CubeFacePanels transform")
    ensure(field(transform,"m_Father")==f"{{fileID: {player_tr}}}" and vector(transform,"m_LocalPosition","xyz")==(0,0,0)
           and vector(transform,"m_LocalRotation","xyzw")==(0,0,0,1) and vector(transform,"m_LocalScale","xyz")==(1,1,1),
           "CubeFacePanels: paint does not share the player transform basis")
    for face,(colour,normal,logical) in PANELS.items():
        name=face+"_"+colour
        ensure(int(field(tracker,"current"+face+"Face"))==logical,name+": logical spawn colour mismatch")
        go=named_object(objects,name); _,tr=component(objects,go,4,name+" Transform")
        ensure(field(tr,"m_Father")==f"{{fileID: {panel_id}}}",name+": wrong panel parent")
        pos=vector(tr,"m_LocalPosition","xyz")
        ensure(all(.4<=component*sign<=.65 if sign else abs(component)<=.15 for component,sign in zip(pos,normal)),
               name+": painted on the wrong world axis")
        _,renderer=component(objects,go,23,name+" MeshRenderer")
        ensure(field(renderer,"m_Enabled")=="1",name+": disabled renderer")
        mat=root/"Assets/Materials/Player"/("Face_"+colour+".mat")
        ensure(re.search(r"^  m_Materials:\n  - \{fileID: 2100000, guid: "+meta(mat)+r", type: 2\}$",renderer,re.M),
               name+": renderer points at the wrong face paint")
        actual_colour(mat,colour)
    check_no_shipping_solution_reads(root)
    return meta(root/"Assets/Scripts/LevelDesign/LevelData.cs")
