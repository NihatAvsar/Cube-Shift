// Only the engine side of LevelBuilder's surface: scene hierarchy, prefab instantiation and
// end-of-frame destruction. Factories below load serialized prefab structures; they implement
// no movement, circuit, spawn, history or builder behavior.
using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public enum PrimitiveType { Cube }
    public sealed class BoxCollider : Collider
    {
        public Vector3 size=Vector3.one,center;
        public bool isTrigger;
    }
    public partial class GameObject
    {
        internal bool asset;
        internal Func<GameObject> factory;
        public bool activeInHierarchy=>!destroyed&&activeSelf&&(transform.parent==null||transform.parent.gameObject.activeInHierarchy);
        public Component AddComponent(Type type){var c=(Component)Activator.CreateInstance(type);Attach(c);return c;}
        public T[] GetComponentsInChildren<T>(bool inactive=false) where T:Component=>Descendants<T>(inactive).ToArray();
        public static GameObject CreatePrimitive(PrimitiveType type)
        {
            if(type!=PrimitiveType.Cube)throw new NotSupportedException("unsupported fixture primitive");
            var obj=new GameObject("Cube",typeof(MeshRenderer),typeof(MeshFilter),typeof(BoxCollider));
            obj.GetComponent<MeshFilter>().sharedMesh=new Mesh();return obj;
        }
    }
    public partial class Transform
    {
        public Transform Find(string relative)=>Children.FirstOrDefault(c=>c.name==relative);
    }
    public partial class Object
    {
        public static GameObject Instantiate(GameObject prefab,Vector3 location,Quaternion rotation,Transform parent)
        {
            if(prefab==null||!prefab.asset||prefab.factory==null)throw new InvalidOperationException("expected a serialized prefab asset");
            var obj=prefab.factory();obj.transform.SetParent(parent,false);obj.transform.SetPositionAndRotation(location,rotation);
            foreach(var script in obj.GetComponentsInChildren<MonoBehaviour>(true))
                if(script.isActiveAndEnabled){TestHost.Lifecycle(script,"Awake");TestHost.Lifecycle(script,"OnEnable");}
            return obj;
        }
        public static void DestroyImmediate(Object obj)=>TestHost.Release(obj);
    }
    public static partial class TestHost
    {
        internal static readonly List<Object> deferred=new();
        internal static void QueueDestroy(Object obj){if(!obj.destroyed)deferred.Add(obj);}
        internal static void Release(Object obj)
        {
            if(obj==null||obj.destroyed)return;
            if(obj is GameObject go)
            {
                go.SetActive(false);
                foreach(var child in go.transform.Children.ToArray())Release(child.gameObject);
                foreach(var c in go.Parts.ToArray())
                {
                    if(c is MonoBehaviour m){StopOwner(m);Lifecycle(m,"OnDestroy");}
                    if(c is not Transform)c.destroyed=true;
                }
                go.transform.SetParent(null,false);go.transform.destroyed=true;Objects.Remove(go);
            }
            else if(obj is Component c)
            {
                if(c is MonoBehaviour m){StopOwner(m);Lifecycle(m,"OnDestroy");}
                c.gameObject.Parts.Remove(c);
            }
            obj.destroyed=true;
        }
        internal static void FlushDestroyed()
        {
            if(deferred.Count==0)return;
            var list=deferred.ToArray();deferred.Clear();foreach(var obj in list)Release(obj);
        }
    }
}
