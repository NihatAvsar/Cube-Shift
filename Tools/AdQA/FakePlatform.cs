// Deliberately no Unity or real GoogleMobileAds assemblies: all calls stay in this process.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string value){} }
    [AttributeUsage(AttributeTargets.Field)] public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string value){} }
    public class Object
    {
        protected static readonly List<MonoBehaviour> Objects = new();
        protected static T FindAnyObjectByType<T>() where T:MonoBehaviour
        {
            foreach(var m in Objects) if(m is T typed)return typed;
            return null;
        }
        protected static void DontDestroyOnLoad(GameObject owner){}
        protected static void Destroy(GameObject owner)=>owner.Dispose();
        public static int ComponentCount=>Objects.Count;
        public static void Tick(){foreach(var m in Objects.ToArray())Invoke(m,"Update");}
        public static void Lifecycle(string name,bool value)
        {
            foreach(var m in Objects.ToArray())
                m.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(m,new object[]{value});
        }
        internal static void Invoke(MonoBehaviour m,string name)=>
            m.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(m,null);
        public static void DestroyAll()
        {
            // Unsubscribe exactly as a Unity teardown would, without real player objects.
            foreach(var m in Objects.ToArray()) m.gameObject.Dispose();
        }
    }
    public sealed class GameObject:Object
    {
        private MonoBehaviour part;
        public GameObject(string name){}
        public T AddComponent<T>() where T:MonoBehaviour,new()
        {
            T m=new T();part=m;m.gameObject=this;Objects.Add(m);
            Invoke(m,"Awake");Invoke(m,"OnEnable");
            return m;
        }
        internal void Dispose()
        {
            if(part==null)return;
            var old=part;part=null;old.isActiveAndEnabled=false;
            Invoke(old,"OnDisable");Invoke(old,"OnDestroy");Objects.Remove(old);
        }
    }
    public class MonoBehaviour:Object { public GameObject gameObject; public bool isActiveAndEnabled=true; }
    public enum NetworkReachability { NotReachable, ReachableViaCarrierDataNetwork, ReachableViaLocalAreaNetwork }
    public static class Application
    {
        public static bool isPlaying=true,isBatchMode,isFocused=true;
        public static NetworkReachability internetReachability=NetworkReachability.ReachableViaLocalAreaNetwork;
        public static void Reset(){isPlaying=true;isBatchMode=false;isFocused=true;internetReachability=NetworkReachability.ReachableViaLocalAreaNetwork;Time.timeScale=1;}
    }
    public static class Time { public static float timeScale=1; }
    public static class Debug { public static void LogWarning(string value,Object context=null){} }
}
namespace UnityEngine.SceneManagement
{
    public enum LoadSceneMode { Single, Additive }
    public struct Scene { public string name; }
    public static class SceneManager
    {
        public static event Action<Scene,LoadSceneMode> sceneLoaded;
        public static void Travel(string name,LoadSceneMode mode=LoadSceneMode.Single)=>sceneLoaded?.Invoke(new Scene{name=name},mode);
    }
}
namespace GoogleMobileAds.Common
{
    public static class MobileAdsEventExecutor
    {
        private static readonly Queue<Action> pending = new();
        public static void ExecuteInUpdate(Action action)=>pending.Enqueue(action);
        public static void Pump(){while(pending.Count>0)pending.Dequeue()();}
        public static void Reset()=>pending.Clear();
    }
}
namespace GoogleMobileAds.Api
{
    public sealed class InitializationStatus { }
    public sealed class LoadAdError { }
    public sealed class AdError { }
    public sealed class AdRequest { }
    public static class MobileAds
    {
        public static int InitCalls;
        public static bool ThrowOnInit;
        private static readonly Queue<Action<InitializationStatus>> pending=new();
        public static void Initialize(Action<InitializationStatus> callback)
        {
            InitCalls++;
            if(ThrowOnInit)throw new InvalidOperationException("fake initialization");
            pending.Enqueue(callback);
        }
        public static void Finish(bool success=true)=>pending.Dequeue()(success?new InitializationStatus():null);
        public static void Reset(){InitCalls=0;ThrowOnInit=false;pending.Clear();}
    }
    public sealed class InterstitialAd
    {
        private static readonly Queue<Action<InterstitialAd,LoadAdError>> pending=new();
        public static int LoadCalls, ShowCalls, DestroyCalls;
        public static bool ThrowOnLoad;
        public bool CanShow=true,ThrowOnCanShow,ThrowOnShow;
        public int OwnShows, OwnDisposals;
        public event Action OnAdFullScreenContentClosed;
        public event Action<AdError> OnAdFullScreenContentFailed;
        public static void Load(string unit,AdRequest request,Action<InterstitialAd,LoadAdError> callback)
        {
            if(string.IsNullOrEmpty(unit))throw new Exception("missing fake configuration");
            LoadCalls++;
            if(ThrowOnLoad)throw new InvalidOperationException("fake load");
            pending.Enqueue(callback);
        }
        public static InterstitialAd Finish(InterstitialAd ad=null,bool failure=false)
        {
            if(ad==null && !failure) ad=new InterstitialAd();
            pending.Dequeue()(ad,failure?new LoadAdError():null);
            return ad;
        }
        public bool CanShowAd()
        {
            if(ThrowOnCanShow)throw new InvalidOperationException("fake readiness");
            return CanShow && OwnDisposals==0 && OwnShows==0;
        }
        public void Show()
        {
            ShowCalls++;OwnShows++;
            if(ThrowOnShow)throw new InvalidOperationException("fake present");
        }
        public void Close()=>OnAdFullScreenContentClosed?.Invoke();
        public void Fail()=>OnAdFullScreenContentFailed?.Invoke(new AdError());
        public void Destroy(){OwnDisposals++;DestroyCalls++;}
        public static void Reset(){LoadCalls=ShowCalls=DestroyCalls=0;ThrowOnLoad=false;pending.Clear();}
    }
}
