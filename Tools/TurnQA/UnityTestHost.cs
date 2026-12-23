// Managed host for the production puzzle scripts, NOT a Unity rendering/physics/player test.
// Lifecycle and frame boundaries are explicit. Domain state, legal movement, turn timing,
// tile effects, scoring gate and undo all come from the source-linked game code.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using N = System.Numerics;

namespace UnityEngine
{
    public sealed class SerializeField : Attribute { }
    public sealed class MinAttribute : Attribute { public MinAttribute(float _) { } }
    public sealed class RangeAttribute : Attribute { public RangeAttribute(float _, float __) { } }
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string _) { } }
    public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string _) { } }
    public sealed class ContextMenu : Attribute { public ContextMenu(string _) { } }
    public sealed class RequireComponent : Attribute { public RequireComponent(Type _) { } }
    public sealed class DefaultExecutionOrderAttribute : Attribute {public DefaultExecutionOrderAttribute(int _) {}}
    public enum RuntimeInitializeLoadType {BeforeSceneLoad,SubsystemRegistration}
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType _){} }
    public sealed class DisallowMultipleComponent : Attribute { }
    public sealed class CreateAssetMenuAttribute : Attribute { public string fileName, menuName; }
    public sealed class TextAreaAttribute : Attribute { public TextAreaAttribute(int _, int __) { } }

    public struct Vector2
    {
        public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public float sqrMagnitude=>x*x+y*y;
        public Vector2 normalized=>sqrMagnitude>0?this*(1f/MathF.Sqrt(sqrMagnitude)):zero;
        public static Vector2 zero=>new(0,0);public static Vector2 operator-(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator+(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);public static Vector2 operator*(Vector2 a,float f)=>new(a.x*f,a.y*f);
        public static bool operator==(Vector2 a,Vector2 b)=>(a-b).sqrMagnitude<.0000001f;public static bool operator!=(Vector2 a,Vector2 b)=>!(a==b);
        public override bool Equals(object o)=>o is Vector2 v&&this==v;public override int GetHashCode()=>HashCode.Combine(x,y);
    }
    public readonly struct Vector2Int : IEquatable<Vector2Int>
    {
        public readonly int x,y; public Vector2Int(int x,int y){this.x=x;this.y=y;}
        public static Vector2Int zero=>new(0,0); public static Vector2Int up=>new(0,1); public static Vector2Int down=>new(0,-1);
        public static Vector2Int left=>new(-1,0); public static Vector2Int right=>new(1,0);
        public static Vector2Int operator +(Vector2Int a,Vector2Int b)=>new(a.x+b.x,a.y+b.y);
        public bool Equals(Vector2Int b)=>x==b.x&&y==b.y; public override bool Equals(object o)=>o is Vector2Int b&&Equals(b);
        public override int GetHashCode()=>HashCode.Combine(x,y); public static bool operator==(Vector2Int a,Vector2Int b)=>a.Equals(b);
        public static bool operator!=(Vector2Int a,Vector2Int b)=>!a.Equals(b); public override string ToString()=>$"({x},{y})";
    }
    public struct Vector3
    {
        public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        internal N.Vector3 N3=>new(x,y,z); internal static Vector3 From(N.Vector3 n)=>new(n.X,n.Y,n.Z);
        public static Vector3 zero=>new(0,0,0); public static Vector3 one=>new(1,1,1);
        public static Vector3 up=>new(0,1,0); public static Vector3 down=>new(0,-1,0);
        public static Vector3 right=>new(1,0,0); public static Vector3 left=>new(-1,0,0);
        public static Vector3 forward=>new(0,0,1); public static Vector3 back=>new(0,0,-1);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>From(a.N3+b.N3);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>From(a.N3-b.N3);
        public static Vector3 operator *(Vector3 a,float s)=>From(a.N3*s);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>From(N.Vector3.Lerp(a.N3,b.N3,t));
        public static Vector3 Cross(Vector3 a,Vector3 b)=>From(N.Vector3.Cross(a.N3,b.N3));
        public static float Dot(Vector3 a,Vector3 b)=>N.Vector3.Dot(a.N3,b.N3);
        public static float Distance(Vector3 a,Vector3 b)=>N.Vector3.Distance(a.N3,b.N3);
        public override string ToString()=>$"({x:0.###},{y:0.###},{z:0.###})";
    }
    public struct Quaternion
    {
        internal N.Quaternion value; internal Quaternion(N.Quaternion q){value=q;}
        public static Quaternion identity=>new(N.Quaternion.Identity);
        public static Quaternion operator *(Quaternion a,Quaternion b)=>new(N.Quaternion.Normalize(a.value*b.value));
        public static Vector3 operator *(Quaternion a,Vector3 b)=>Vector3.From(N.Vector3.Transform(b.N3,a.value));
        public static Quaternion AngleAxis(float angle,Vector3 axis)=>new(N.Quaternion.CreateFromAxisAngle(N.Vector3.Normalize(axis.N3),angle*MathF.PI/180f));
        public static Quaternion Euler(float x,float y,float z)=>AngleAxis(y,Vector3.up)*AngleAxis(x,Vector3.right)*AngleAxis(z,Vector3.forward);
        public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>new(N.Quaternion.Slerp(a.value,b.value,t));
        public static Quaternion FromToRotation(Vector3 from,Vector3 to)
        {
            var a=N.Vector3.Normalize(from.N3);var b=N.Vector3.Normalize(to.N3);float dot=N.Vector3.Dot(a,b);
            if(dot>.99999f)return identity;
            if(dot<-.99999f)return AngleAxis(180,MathF.Abs(a.X)<.8f?Vector3.From(N.Vector3.Cross(a,N.Vector3.UnitX)):Vector3.From(N.Vector3.Cross(a,N.Vector3.UnitZ)));
            return new Quaternion(N.Quaternion.Normalize(new N.Quaternion(N.Vector3.Cross(a,b),1+dot)));
        }
        public static Quaternion LookRotation(Vector3 forward,Vector3 up)
        {
            N.Vector3 f=N.Vector3.Normalize(forward.N3),r=N.Vector3.Normalize(N.Vector3.Cross(up.N3,f)),u=N.Vector3.Cross(f,r);
            return new Quaternion(N.Quaternion.CreateFromRotationMatrix(new N.Matrix4x4(r.X,r.Y,r.Z,0,u.X,u.Y,u.Z,0,f.X,f.Y,f.Z,0,0,0,0,1)));
        }
    }
    public readonly struct Color { public readonly float r,g,b,a; public Color(float r,float g,float b,float a=1){this.r=r;this.g=g;this.b=b;this.a=a;}
        public static Color white=>new(1,1,1); public static Color operator*(Color c,float f)=>new(c.r*f,c.g*f,c.b*f,c.a*f);}
    public readonly struct Color32
    { private readonly byte r,g,b,a;public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;} public static implicit operator Color(Color32 c)=>new(c.r/255f,c.g/255f,c.b/255f,c.a/255f);}
    public static class Mathf
    {
        public const float PI=MathF.PI,Deg2Rad=MathF.PI/180f;public static float Cos(float x)=>MathF.Cos(x);
        public static float GammaToLinearSpace(float c)=>c<=.04045f?c/12.92f:MathF.Pow((c+.055f)/1.055f,2.4f);
        public static float Abs(float x)=>MathF.Abs(x); public static int Abs(int x)=>Math.Abs(x);
        public static float Max(float a,float b)=>MathF.Max(a,b); public static int Max(int a,int b)=>Math.Max(a,b); public static int Min(int a,int b)=>Math.Min(a,b);public static float Min(float a,float b)=>MathF.Min(a,b);
        public static float Clamp01(float x)=>Math.Clamp(x,0,1); public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
        public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b); public static float Sin(float x)=>MathF.Sin(x);
        public static int RoundToInt(float x)=>(int)MathF.Round(x,MidpointRounding.ToEven);
        public static float SmoothStep(float a,float b,float t){t=Clamp01(t);return a+(b-a)*t*t*(3-2*t);}
    }
    public enum FindObjectsInactive { Exclude, Include }
    public enum HideFlags {None,DontSave}
    public partial class Object
    {
        public virtual string name {get;set;}="";public HideFlags hideFlags;internal bool destroyed;public static implicit operator bool(Object obj)=>obj!=null;
        // Match Unity's managed wrapper null test separately from CLR reference null.
        // Two destroyed wrappers are not the same object solely because both are invalid.
        public static bool operator==(Object a,Object b)
        {
            if(ReferenceEquals(a,b))return true;
            if(ReferenceEquals(a,null))return b.destroyed;
            if(ReferenceEquals(b,null))return a.destroyed;
            return false;
        }
        public static bool operator!=(Object a,Object b)=>!(a==b);
        public override bool Equals(object other)=>other is Object o?this==o:other is null&&this==null;
        public override int GetHashCode()=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object obj){if(obj!=null)TestHost.QueueDestroy(obj);}
        public static T[] FindObjectsByType<T>(FindObjectsInactive mode) where T:Component =>
            TestHost.Objects.Where(g=>!g.asset&&!g.destroyed&&(mode==FindObjectsInactive.Include||g.activeInHierarchy)).SelectMany(g=>g.Parts).OfType<T>().ToArray();
        public static T FindAnyObjectByType<T>() where T:Component => FindObjectsByType<T>(FindObjectsInactive.Exclude).FirstOrDefault();
    }
    public class ScriptableObject : Object { }
    public class Component : Object
    {
        public GameObject gameObject {get;internal set;} public Transform transform=>gameObject.transform;
        public override string name{get=>gameObject!=null?gameObject.name:base.name;set{if(gameObject==null)base.name=value;else gameObject.name=value;}}
        public T GetComponent<T>() where T:Component=>gameObject.GetComponent<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive=false) where T:Component=>gameObject.Descendants<T>(includeInactive).ToArray();
        public T GetComponentInChildren<T>(bool includeInactive=false) where T:Component=>gameObject.Descendants<T>(includeInactive).FirstOrDefault();
    }
    public partial class GameObject : Object
    {
        internal readonly List<Component> Parts=new(); public readonly Transform transform;
        public bool activeSelf {get;private set;}=true; public SceneManagement.Scene scene=>new();
        public GameObject(string name="", params Type[] types) { this.name=name;transform=new Transform();Attach(transform);TestHost.Objects.Add(this);foreach(var t in types)Attach((Component)Activator.CreateInstance(t)); }
        private void Attach(Component c){c.gameObject=this;c.name=name;Parts.Add(c);}
        public T AddComponent<T>() where T:Component,new(){T t=new();Attach(t);return t;}
        public T GetComponent<T>() where T:Component=>Parts.OfType<T>().FirstOrDefault();
        public T GetComponentInChildren<T>(bool includeInactive=false) where T:Component=>Descendants<T>(includeInactive).FirstOrDefault();
        public void SetActive(bool active){activeSelf=active;}
        internal IEnumerable<T> Descendants<T>(bool inactive) where T:Component
        {
            if(!inactive&&!activeInHierarchy)yield break;
            foreach(T t in Parts.OfType<T>())yield return t;
            foreach(var child in transform.Children)foreach(T t in child.gameObject.Descendants<T>(inactive))yield return t;
        }
    }
    public partial class Transform : Component
    {
        internal List<Transform> Children=new(); public Transform parent {get;private set;}
        public Vector3 localScale=Vector3.one,localPosition; public Quaternion localRotation=Quaternion.identity;
        public Vector3 lossyScale=>parent==null?localScale:Vector3.From(parent.lossyScale.N3*localScale.N3);
        public Vector3 position {get=>parent==null?localPosition:parent.position+parent.rotation*Vector3.From(parent.lossyScale.N3*localPosition.N3);set {
            if(parent==null)localPosition=value; else localPosition=Vector3.From(N.Vector3.Transform((value-parent.position).N3,N.Quaternion.Inverse(parent.rotation.value))/parent.lossyScale.N3);}}
        public Quaternion rotation {get=>parent==null?localRotation:parent.rotation*localRotation;set=>localRotation=parent==null?value:new Quaternion(N.Quaternion.Inverse(parent.rotation.value))*value;}
        public void SetParent(Transform p,bool worldPositionStays){var pos=position;var rot=rotation;parent?.Children.Remove(this);parent=p;p?.Children.Add(this);if(worldPositionStays)SetPositionAndRotation(pos,rot);}
        public bool IsChildOf(Transform t){for(Transform a=this;a!=null;a=a.parent)if(a==t)return true;return false;}
        public void SetPositionAndRotation(Vector3 p,Quaternion r){position=p;rotation=r;}
    }
    public class MonoBehaviour : Component
    {
        public bool enabled=true; public bool isActiveAndEnabled=>enabled&&gameObject.activeInHierarchy;
        protected Coroutine StartCoroutine(IEnumerator it)=>TestHost.Start(this,it);
        protected void StopCoroutine(Coroutine c){if(c!=null)c.stopped=true;}
        protected void StopAllCoroutines()=>TestHost.StopOwner(this);
    }
    public sealed class Coroutine
    {
        internal readonly Stack<IEnumerator> stack=new(); internal MonoBehaviour owner; internal float wait;internal bool stopped;
        internal void Advance()
        {
            if(stopped)return;
            if(owner!=null&&!owner.gameObject.activeInHierarchy){stopped=true;return;}
            if(wait>0){wait-=Time.deltaTime;if(wait>0)return;}
            while(stack.Count>0)
            {
                var top=stack.Peek();
                if(!top.MoveNext())
                {
                    stack.Pop();
                    if(stack.Count>0&&TestHost.DeferNestedHandoff){TestHost.DeferredHandoffs++;return;}
                    continue;
                }
                if(top.Current is IEnumerator child){stack.Push(child);continue;}
                if(top.Current is WaitForSeconds delay)wait=delay.Seconds;
                return;
            }
            stopped=true;
        }
    }
    public sealed class WaitForSeconds { internal readonly float Seconds;public WaitForSeconds(float s){Seconds=s;} }
    public static class Time { public static float time,unscaledTime,timeScale=1;public static double timeAsDouble=>time;
        public static double unscaledTimeAsDouble=>unscaledTime;public static float deltaTime=>TestHost.FrameSeconds*timeScale; }
    public static class Screen {public static int width=390,height=844;public static float dpi;}
    // Test supplies the projection of world points; runtime mapper chooses an axis. This is
    // not a camera/lens/viewport implementation, which belongs to the licensed native gate.
    public sealed class Camera:MonoBehaviour
    {
        public static Camera main;public int pixelWidth=640,pixelHeight=480;
        public Func<Vector3,Vector3> Project=p=>new Vector3(p.x*80,p.z*80,7);
        public Vector3 WorldToScreenPoint(Vector3 p)=>Project(p);
    }
    // Isolated substitute for the native platform store only. Real ProgressManager and
    // CampaignPreferences apply all scoring/best/compatibility decisions above it.
    public class PlayerPrefsException : System.Exception { }
    // Real Unity 6000.4.9f1 verified: these three are siblings, not subclasses of each other.
    public class UnityException : SystemException {public UnityException(string message):base(message){}}
    public class MissingReferenceException : SystemException {public MissingReferenceException(string message):base(message){}}
    public class MissingComponentException : SystemException {public MissingComponentException(string message):base(message){}}
    public static class PlayerPrefs
    {
        private static readonly Dictionary<string,object> values=new();
        private static readonly Dictionary<string,object> disk=new();
        public static string TestFailOn; // "SetInt", "SetFloat", "SetString", "DeleteKey", "Save", "Read"
        public static int TestFaultAfter,TestFailures,TestReadCalls,TestMutationCalls,TestSaveCalls;
        private static void Fault(string op)
        {
            if(op=="Read")TestReadCalls++;
            else if(op=="Save")TestSaveCalls++;
            else TestMutationCalls++;
            if(TestFailOn!=op)return;
            if(TestFaultAfter>0){TestFaultAfter--;return;}
            TestFailures++;throw new PlayerPrefsException();
        }
        public static bool HasKey(string key){Fault("Read");return values.ContainsKey(key);}
        public static void SetString(string key,string val){Fault("SetString");values[key]=val;}
        public static void SetInt(string key,int val){Fault("SetInt");values[key]=val;}
        public static void SetFloat(string key,float val){Fault("SetFloat");values[key]=val;}
        public static string GetString(string k,string v){Fault("Read");return values.TryGetValue(k,out var x)&&x is string value?value:v;}
        public static int GetInt(string k,int v){Fault("Read");return values.TryGetValue(k,out var x)&&x is int value?value:v;}
        public static float GetFloat(string k,float v){Fault("Read");return values.TryGetValue(k,out var x)&&x is float value?value:v;}
        public static void DeleteKey(string k){Fault("DeleteKey");values.Remove(k);}
        public static void Save(){Fault("Save");disk.Clear();foreach(var entry in values)disk[entry.Key]=entry.Value;}
        public static bool TestIsDurable(string key)=>disk.ContainsKey(key);
        private static void ColdCache()
        {
            // Simulate *process* destruction, not a scene transition. Native static
            // caches would be freshly initialized by the CLR. Never called during play.
            typeof(CubeShift.Core.CampaignPreferences).GetMethod("ResetStoreCache",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,null);
            TestFailOn=null;TestFaultAfter=TestFailures=TestReadCalls=TestMutationCalls=TestSaveCalls=0;
        }
        public static void TestClear(){values.Clear();disk.Clear();ColdCache();}
        public static void TestPowerCycle(){values.Clear();foreach(var entry in disk)values[entry.Key]=entry.Value;ColdCache();}
    }
    public static class Application { public static bool isPlaying=>true; public static bool CanStreamedLevelBeLoaded(string _)=>true;public static void Quit(){} }
    public static class Debug
    {
        private static List<string> expected;
        public static void Log(object _,Object context=null){} public static void LogWarning(object value,Object context=null){global::PresentationFaultPort.Warning(value);}
        public static void LogError(object msg,Object context=null){if(expected==null)throw new Exception(msg.ToString());expected.Add(msg.ToString());}
        internal static string[] CaptureErrors(Action body)
        {
            if(expected!=null)throw new InvalidOperationException("nested error capture");expected=new();
            try{body();return expected.ToArray();}finally{expected=null;}
        }
    }
    public sealed class Mesh : Object
    {
        public Vector3[] vertices=Array.Empty<Vector3>();public int[] triangles=Array.Empty<int>();
        public void SetVertices(List<Vector3> v){vertices=v.ToArray();}public void SetTriangles(List<int> t,int submesh){triangles=t.ToArray();}
        public void SetUVs(int channel,List<Vector2> uvs){}public void RecalculateTangents(){}
        public void RecalculateNormals(){}public void RecalculateBounds(){}
    }
    public sealed class Material : Object
    {
        private readonly Dictionary<int,Color> colors=new(); public Material(){}
        public Material(Material other){if(other!=null)foreach(var x in other.colors)colors[x.Key]=x.Value;}
        public bool HasProperty(int key)=>colors.ContainsKey(key);public bool HasProperty(string key)=>HasProperty(Shader.PropertyToID(key));
        public Color GetColor(int key)=>colors.GetValueOrDefault(key);public void SetColor(int key,Color c){colors[key]=c;}public void SetFloat(string key,float v){}
    }
    public sealed class MeshFilter : Component { public Mesh sharedMesh; }
    public class Collider: Component { public bool enabled=true; }
    public class Renderer:Component
    {
        public bool enabled=true;public Material[] sharedMaterials=Array.Empty<Material>();public Rendering.ShadowCastingMode shadowCastingMode;public bool receiveShadows;
        public Material sharedMaterial{get=>sharedMaterials.FirstOrDefault();set=>sharedMaterials=new[]{value};}
        public Rendering.LightProbeUsage lightProbeUsage;public Rendering.ReflectionProbeUsage reflectionProbeUsage;
        private MaterialPropertyBlock block=new();
        public void GetPropertyBlock(MaterialPropertyBlock target)=>target.Copy(block);
        public void SetPropertyBlock(MaterialPropertyBlock value)=>block.Copy(value);
    }
    public sealed class MeshRenderer : Renderer { }
    public class MaterialPropertyBlock
    {
        internal Dictionary<int,Color> values=new(); public bool isEmpty=>values.Count==0;
        public void SetColor(int k,Color v){values[k]=v;}public void SetColor(string k,Color v)=>SetColor(Shader.PropertyToID(k),v);public bool HasColor(int k)=>values.ContainsKey(k);public Color GetColor(int k)=>values.TryGetValue(k,out var c)?c:default;
        internal void Copy(MaterialPropertyBlock b){values.Clear();if(b!=null)foreach(var kv in b.values)values[kv.Key]=kv.Value;}
    }
    public static class Shader { public static int PropertyToID(string s)=>StringComparer.Ordinal.GetHashCode(s); }

    public static partial class TestHost
    {
        public static readonly List<GameObject> Objects=new(); private static readonly List<Coroutine> jobs=new();
        public static float FrameSeconds=1f/60f; public static int ResultCount; public static string SceneName="Level_01";
        public static int ResultStage,ResultMoves,ResultRank;public static float ResultSeconds;public static bool ResultIsBest;
        // Adversarial scheduler variant only: separate the completion of a nested
        // enumerator and its parent's next domain effect by one sampled frame.
        public static bool DeferNestedHandoff;public static int DeferredHandoffs;
        public static void Reset(float frame=.025f,bool resetSave=true)
        {
            Objects.Clear();jobs.Clear();deferred.Clear();FrameSeconds=frame;Time.time=Time.unscaledTime=0;Time.timeScale=1;
            SceneManagement.SceneManager.Loads=0;SceneManagement.SceneManager.LastLoaded=null;
            ResultCount=ResultStage=ResultMoves=ResultRank=0;ResultSeconds=0;ResultIsBest=false;
            SceneName="Level_01";if(resetSave)PlayerPrefs.TestClear();
            InputSystem.Gamepad.current=null;InputSystem.Keyboard.current=null;InputSystem.Touchscreen.current=null;InputSystem.Mouse.current=null;EventSystems.EventSystem.current=null;
            Camera.main=null;Screen.dpi=0;DeferNestedHandoff=false;DeferredHandoffs=0;
        }
        public static void Lifecycle(Component c,string name)
        {
            try{c.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)?.Invoke(c,null);}
            catch(TargetInvocationException e){throw e.InnerException??e;}
        }
        internal static Coroutine Start(MonoBehaviour owner,IEnumerator it){var c=new Coroutine{owner=owner};c.stack.Push(it);jobs.Add(c);c.Advance();return c;}
        internal static void StopOwner(MonoBehaviour owner){foreach(var c in jobs)if(c.owner==owner)c.stopped=true;}
        public static void Tick(){Time.time+=Time.deltaTime;Time.unscaledTime+=FrameSeconds;foreach(var c in jobs.ToArray())c.Advance();jobs.RemoveAll(c=>c.stopped);FlushDestroyed();}
    }
}
namespace UnityEngine.Rendering
{public enum ShadowCastingMode {Off,On}public enum LightProbeUsage {Off,BlendProbes}public enum ReflectionProbeUsage{Off,BlendProbes}}
namespace UnityEngine.Events
{
    public class UnityEvent{public event Action Fired;public void Invoke()=>Fired?.Invoke();}
    public class UnityEvent<T>{public event Action<T> Fired;public void Invoke(T x)=>Fired?.Invoke(x);}
}
namespace UnityEngine.SceneManagement
{
    public readonly struct Scene : IEquatable<Scene>
    {
        public string name=>TestHost.SceneName;public int buildIndex=>CubeShift.Core.CampaignRules.SceneNumber(name);public bool Equals(Scene other)=>true;
        public override bool Equals(object other)=>other is Scene;public override int GetHashCode()=>1;
        public static bool operator ==(Scene a,Scene b)=>true;public static bool operator!=(Scene a,Scene b)=>false;
    }
    public static class SceneManager
    {
        public static int Loads;public static string LastLoaded;
        public static void LoadScene(int index){Loads++;LastLoaded=$"Level_{index:00}";}
        public static void LoadScene(string scene){Loads++;LastLoaded=scene;}
    }
}
