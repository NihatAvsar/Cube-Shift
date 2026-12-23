// Local stand-ins: no Unity runtime, profiler, account, files outside the test directory or network.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { SubsystemRegistration, AfterSceneLoad }
    public sealed class RuntimeInitializeOnLoadMethodAttribute:Attribute
    {public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType value){}}
    public sealed class DefaultExecutionOrderAttribute:Attribute
    {public DefaultExecutionOrderAttribute(int order){}}
    public class Object
    {
        protected static readonly List<MonoBehaviour> Behaviours=new();
        protected static void DontDestroyOnLoad(GameObject value){}
        protected static void Destroy(GameObject value)=>value.Dispose();
        internal static void Invoke(MonoBehaviour m,string method,params object[] values)
        {
            m.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(m,values);
        }
        public static void BeginFrame(float ms,int gcSamples=1,long gcBytes=0)
        {
            Time.frameCount++;
            Time.unscaledDeltaTime=ms/1000f;
            Time.realtimeSinceStartupAsDouble+=ms/1000d;
            ProfilingHarness(gcSamples,gcBytes);
        }
        private static void ProfilingHarness(int count,long bytes)
        {Unity.Profiling.ProfilerRecorder.SampleCount=count;Unity.Profiling.ProfilerRecorder.Bytes=bytes;}
        public static void Late(){foreach(var m in Behaviours.ToArray())if(m.isActiveAndEnabled)Invoke(m,"LateUpdate");}
        public static void Tick(float ms,int gcSamples=1,long gcBytes=0){BeginFrame(ms,gcSamples,gcBytes);Late();}
        public static void SignalFocus(bool focused)
        {
            Application.isFocused=focused;
            foreach(var m in Behaviours.ToArray())Invoke(m,"OnApplicationFocus",focused);
        }
        public static void SignalPause(bool paused)
        {foreach(var m in Behaviours.ToArray())Invoke(m,"OnApplicationPause",paused);}
        public static void Quit()
        {foreach(var m in Behaviours.ToArray())Invoke(m,"OnApplicationQuit");DestroyAll();}
        public static void DestroyAll()
        {foreach(var m in Behaviours.ToArray())m.gameObject.Dispose();}
    }
    public sealed class GameObject:Object
    {
        internal bool disposed;
        private MonoBehaviour component;
        public UnityEngine.SceneManagement.Scene scene;
        public GameObject(string label){scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();}
        public T AddComponent<T>() where T:MonoBehaviour,new()
        {
            T value=new T();component=value;value.gameObject=this;Behaviours.Add(value);
            Invoke(value,"Awake");if(!disposed)Invoke(value,"OnEnable");return value;
        }
        internal void Dispose()
        {
            if(disposed)return;
            disposed=true;
            if(component==null)return;
            var old=component;component=null;old.isActiveAndEnabled=false;
            Invoke(old,"OnDisable");Invoke(old,"OnDestroy");Behaviours.Remove(old);
        }
    }
    public class MonoBehaviour:Object {public GameObject gameObject;public bool isActiveAndEnabled=true;}
    public static class Application
    {public static bool isPlaying=true,isBatchMode,isFocused=true,isEditor;public static string persistentDataPath;}
    public static class Time
    {public static float unscaledDeltaTime,timeScale=1;public static double realtimeSinceStartupAsDouble;public static int frameCount;}
    public static class Debug
    {public static void Log(string value){} public static void LogWarning(string value){}}
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public string name;
        public bool IsValid()=>handle!=0;
        public static bool operator ==(Scene a,Scene b)=>a.handle==b.handle;
        public static bool operator !=(Scene a,Scene b)=>a.handle!=b.handle;
        public override bool Equals(object value)=>value is Scene other && this==other;
        public override int GetHashCode()=>handle;
    }
    public static class SceneManager
    {
        private static Scene current;
        public static event Action<Scene,Scene> activeSceneChanged;
        public static Scene GetActiveScene()=>current;
        public static void Travel(string name)
        {
            Scene old=current;current=new Scene{handle=old.handle+1,name=name};
            activeSceneChanged?.Invoke(old,current);
        }
    }
}
namespace Unity.Profiling
{
    public struct ProfilerCategory{public static readonly ProfilerCategory Memory=new();}
    public struct ProfilerRecorder
    {
        private bool valid;
        public static bool Supported=true;
        public static int StartCalls,DisposeCalls,SampleCount;
        public static long Bytes;
        public bool Valid=>valid;
        public int Count=>valid?SampleCount:0;
        public long LastValue=>Bytes;
        public static ProfilerRecorder StartNew(ProfilerCategory category,string name,int capacity)
        {
            if(name!="GC Allocated In Frame" || capacity!=1)throw new Exception("unexpected profiler marker");
            StartCalls++;return new ProfilerRecorder{valid=Supported};
        }
        public void Dispose(){if(valid){DisposeCalls++;valid=false;}}
    }
}
namespace CubeShift.Core
{
    // The actual accepted-event dispatch itself is tested by TurnQA's real controller & LevelManager.
    // This port only verifies the optional listener's runtime lifecycle, independently of simulation.
    public sealed class LevelManager:UnityEngine.MonoBehaviour
    {
        public static LevelManager Instance;
        public static event Action<LevelManager> AcceptedMoveForDiagnostics;
        public bool IsTransitioning;
        public object ActiveLevel=new();
        public void Accepted()=>AcceptedMoveForDiagnostics?.Invoke(this);
        public static int ListenerCount=>AcceptedMoveForDiagnostics?.GetInvocationList().Length??0;
    }
}
