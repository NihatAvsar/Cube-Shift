// Narrow, read-only Unity YAML fixture decoder. This is not an importer: unsupported
// object/serialized field types fail rather than silently approximating a puzzle prefab.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using Obj=UnityEngine.Object;

internal static partial class Program
{
    private sealed class YObject
    {
        public int Kind;public string Id,Body;
        public Dictionary<string,string> Fields;
        public string Get(string key)=>Fields.TryGetValue(key,out var value)?value:throw new FormatException("Missing "+key+" in "+Id);
        public string LocalRef(string key)=>FileId(Get(key));
    }
    private static string FileId(string value)=>Regex.Match(value,@"fileID: (-?\d+)").Groups[1].Value;
    private static string YGuid(string value)=>Regex.Match(value,@"guid: ([a-f0-9]{32})").Groups[1].Value;
    private static float YFloat(string value)=>float.Parse(value,CultureInfo.InvariantCulture);
    private static float[] Numbers(string value)=>Regex.Matches(value,@"[a-z]+: ([+\d.eE-]+)").Select(m=>YFloat(m.Groups[1].Value)).ToArray();
    private static Vector3 V3(string value){var a=Numbers(value);return a.Length==3?new Vector3(a[0],a[1],a[2]):throw new FormatException(value);}
    private static Quaternion Quat(string value){var a=Numbers(value);return a.Length==4?new Quaternion(new System.Numerics.Quaternion(a[0],a[1],a[2],a[3])):throw new FormatException(value);}
    private static YObject[] ObjectsOf(string yaml)
    {
        return Regex.Matches(yaml.Replace("\r",""),@"(?ms)^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\z)").Select(m=>{
            var body=m.Groups[3].Value;
            return new YObject{Kind=I(m.Groups[1].Value),Id=m.Groups[2].Value,Body=body,
                Fields=Regex.Matches(body,@"(?m)^  ([A-Za-z_][A-Za-z_0-9]*):[ \t]*(.*?)$").ToDictionary(f=>f.Groups[1].Value,f=>f.Groups[2].Value.Trim())};
        }).ToArray();
    }
    private sealed class BuilderAssets
    {
        internal readonly YObject[] Rig;
        internal readonly YObject Builder,Player;
        internal readonly Dictionary<LevelTileType,GameObject> PrefabSlots=new();
        private readonly Dictionary<string,Material> materials=new();
        private readonly Dictionary<string,Type> tileTypes=new();
        public BuilderAssets(string root)
        {
            foreach(string file in Directory.GetFiles(Path.Combine(root,"Assets/Materials"),"*.mat.meta",SearchOption.AllDirectories))
            {
                var material=new Material{name=Path.GetFileNameWithoutExtension(file[..^5])};
                material.SetColor(Shader.PropertyToID("_BaseColor"),ReadSwatch(file[..^5]));
                materials.Add(GuidFromMeta(File.ReadAllText(file)),material);
            }
            foreach(Type type in Expected.Skip(1).Distinct())
                tileTypes.Add(GuidFromMeta(File.ReadAllText(Path.Combine(root,"Assets/Scripts/Tiles",type.Name+".cs.meta"))),type);
            Rig=ObjectsOf(File.ReadAllText(Path.Combine(root,"Assets/Prefabs/CampaignRig.prefab")));
            YObject ByScript(string rel)
            {
                var guid=GuidFromMeta(File.ReadAllText(Path.Combine(root,rel)));
                return Rig.Single(d=>d.Kind==114&&YGuid(d.Get("m_Script"))==guid);
            }
            Builder=ByScript("Assets/Scripts/LevelDesign/LevelBuilder.cs.meta");
            Player=ByScript("Assets/Scripts/Player/PlayerCubeController.cs.meta");
            var manager=ByScript("Assets/Scripts/Core/LevelManager.cs.meta");var faces=ByScript("Assets/Scripts/Player/CubeFaceTracker.cs.meta");
            Eq(Builder.LocalRef("levelManager"),manager.Id,"serialized builder → manager");
            Eq(Player.LocalRef("levelManager"),manager.Id,"serialized player → manager");Eq(Player.LocalRef("faceTracker"),faces.Id,"serialized cube → faces");
            Eq(Rig.Single(d=>d.Id==Builder.LocalRef("playerTransform")).LocalRef("m_GameObject"),Player.LocalRef("m_GameObject"),"builder → player Transform");
            Eq(Builder.LocalRef("levelData"),"0","rig has stale baked level selection");
            var files=Directory.GetFiles(Path.Combine(root,"Assets/Prefabs/Tiles"),"*.prefab.meta")
                .ToDictionary(path=>GuidFromMeta(File.ReadAllText(path)),path=>path[..^5]);
            for(int i=1;i<Fields.Length;i++)
            {
                var slot=Builder.Get(Fields[i]);var docs=ObjectsOf(File.ReadAllText(files[YGuid(slot)]));
                var rt=docs.Single(d=>d.Kind==4&&d.LocalRef("m_Father")=="0");Eq(rt.LocalRef("m_GameObject"),FileId(slot),"prefab slot root asset ID");
                var go=Materialize(docs,rt.Id,null);
                foreach(var part in go.GetComponentsInChildren<Transform>(true))part.gameObject.asset=true;
                Check(go.GetComponent<TileBase>().GetType()==Expected[i],"wrong serialized tile component "+Fields[i]);
                go.factory=()=>Materialize(docs,rt.Id,null);PrefabSlots[(LevelTileType)i]=go;
            }
        }
        internal void InstallRigPlayer(Board b)
        {
            Materialize(Rig,Builder.LocalRef("playerTransform"),b.Player.gameObject);
            foreach(string key in new[]{"cubeSize","moveDuration","restartDelayAfterFall","fallDistance"})
                Set(b.Player,key,YFloat(Player.Get(key)));
        }
        private GameObject Materialize(YObject[] docs,string rootTransform,GameObject playerRoot)
        {
            var transforms=docs.Where(d=>d.Kind==4).ToDictionary(d=>d.Id);
            var selected=new HashSet<string>{rootTransform};
            int old;
            do{old=selected.Count;foreach(var t in transforms.Values)if(selected.Contains(t.LocalRef("m_Father")))selected.Add(t.Id);}while(old!=selected.Count);
            var objects=new Dictionary<string,Obj>();var rootGo=transforms[rootTransform].LocalRef("m_GameObject");
            var included=new HashSet<string>(selected.Select(id=>transforms[id].LocalRef("m_GameObject")));
            foreach(var doc in docs.Where(d=>d.Kind==1&&included.Contains(d.Id)))
            {
                var go=doc.Id==rootGo&&playerRoot!=null?playerRoot:new GameObject(doc.Get("m_Name"));
                go.SetActive(doc.Get("m_IsActive")=="1");objects[doc.Id]=go;
            }
            foreach(string id in selected)
            {
                var t=transforms[id];var tr=((GameObject)objects[t.LocalRef("m_GameObject")]).transform;
                objects[id]=tr;tr.localPosition=V3(t.Get("m_LocalPosition"));tr.localScale=V3(t.Get("m_LocalScale"));tr.localRotation=Quat(t.Get("m_LocalRotation"));
            }
            foreach(string id in selected)
                if(id!=rootTransform)((Transform)objects[id]).SetParent((Transform)objects[transforms[id].LocalRef("m_Father")],false);
            var scripts=new List<(Component c,YObject d)>();
            foreach(var d in docs)
            {
                if(d.Kind==1||d.Kind==4||!d.Fields.TryGetValue("m_GameObject",out var owner)||!included.Contains(FileId(owner)))continue;
                var go=(GameObject)objects[FileId(owner)];
                switch(d.Kind)
                {
                    case 23:
                        var render=go.AddComponent<MeshRenderer>();render.enabled=d.Get("m_Enabled")=="1";
                        var mat=Regex.Match(d.Body,@"m_Materials:\n  - \{fileID: [^,]*, guid: ([a-f0-9]{32})");
                        if(!mat.Success||!materials.TryGetValue(mat.Groups[1].Value,out var material))throw new FormatException("missing source renderer material at "+go.name);
                        render.sharedMaterial=material;objects[d.Id]=render;break;
                    case 33:
                        var filter=go.AddComponent<MeshFilter>();if(FileId(d.Get("m_Mesh"))=="0")throw new FormatException("missing source mesh");
                        filter.sharedMesh=new Mesh{name=FileId(d.Get("m_Mesh"))=="10202" ? "Cube" : "imported mesh reference"};objects[d.Id]=filter;break;
                    case 65:
                        var box=go.AddComponent<BoxCollider>();box.enabled=d.Get("m_Enabled")=="1";box.size=V3(d.Get("m_Size"));box.center=V3(d.Get("m_Center"));box.isTrigger=d.Get("m_IsTrigger")=="1";objects[d.Id]=box;break;
                    case 114:
                        if(playerRoot!=null)break; // real cube/face components exist on the host; never instantiate scenario UI
                        var component=go.AddComponent(tileTypes[YGuid(d.Get("m_Script"))]);
                        ((MonoBehaviour)component).enabled=d.Get("m_Enabled")=="1";objects[d.Id]=component;scripts.Add((component,d));break;
                    default:throw new NotSupportedException("Unhandled gameplay prefab component "+d.Kind);
                }
            }
            foreach(var (script,d) in scripts)
                for(Type t=script.GetType();t!=null&&typeof(TileBase).IsAssignableFrom(t);t=t.BaseType)
                    foreach(var fld in t.GetFields(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly))
                        if(fld.GetCustomAttribute<SerializeField>()!=null&&d.Fields.TryGetValue(fld.Name,out var scalar))
                            fld.SetValue(script,ReadField(fld.FieldType,scalar,d,objects));
            return (GameObject)objects[rootGo];
        }
        private static object ReadField(Type type,string value,YObject doc,Dictionary<string,Obj> world)
        {
            if(type==typeof(string))return value.Trim('"');if(type==typeof(bool))return value=="1";
            if(type==typeof(int))return I(value);if(type==typeof(float))return YFloat(value);
            if(type.IsEnum)return Enum.ToObject(type,I(value));
            if(type==typeof(Vector2Int))return Point(value);if(type==typeof(Vector3))return V3(value);
            if(type==typeof(Color)){var a=Numbers(value);return new Color(a[0],a[1],a[2],a[3]);}
            if(typeof(Obj).IsAssignableFrom(type)){var id=FileId(value);return id=="0"?null:world[id];}
            if(type.IsArray&&value=="[]")return Array.CreateInstance(type.GetElementType(),0);
            if(value==""&&doc.Body.Contains("m_Calls: []")&&!Regex.IsMatch(doc.Body,@"m_Calls:[ \t]*\n[ \t]+-"))
                return Activator.CreateInstance(type);
            throw new NotSupportedException("Unknown serialized gameplay field: "+type.FullName+" = "+value);
        }
    }
}
