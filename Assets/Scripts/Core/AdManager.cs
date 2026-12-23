using System;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.SceneManagement;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
#endif

namespace CubeShift.Core
{
    /// <summary>Optional Android interstitial, prepared only for a fresh chapter-ending
    /// stage and shown only if ready at that exact successful campaign boundary.</summary>
    public sealed class AdManager : MonoBehaviour
    {
        private static AdManager instance;
        public static AdManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindAnyObjectByType<AdManager>();
                    if (instance == null) instance = new GameObject("AdManager").AddComponent<AdManager>();
                }
                return instance;
            }
        }

        // Preserve the owner's existing production configuration. No live SDK calls are compiled
        // into the editor (including Android-target editor previews), desktop or other platforms.
        [Header("Ad Unit")]
        [Tooltip("Existing Android interstitial unit. Use a registered test device for ad QA.")]
        [SerializeField] private string androidInterstitialUnitId = "ca-app-pub-7705121801777574/7942640596";

        [Header("Settings")]
        [SerializeField, Tooltip("Compatibility: positive enables chapter breaks only; zero or less disables ads.")]
        private int showAdEveryNLevels = 2;

        private bool Configured => showAdEveryNLevels > 0 && !string.IsNullOrWhiteSpace(androidInterstitialUnitId);

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>Call on entry to a stage, not on menu startup or from any SDK callback.</summary>
        public static void PrepareChapterBreak(int number, bool alreadyCompleted)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (ChapterBreakAdPolicy.Eligible(number,alreadyCompleted) && NetworkAllowed())
                Instance.Prepare(number,alreadyCompleted);
#endif
        }

        /// <summary>Call after recording the successful result. A missing candidate is skipped,
        /// and may not create the SDK, initiate a request or cause a delayed impression.</summary>
        public static void NotifyChapterClear(int number, bool alreadyCompleted)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (instance != null) instance.Clear(number,alreadyCompleted);
#endif
        }

        // Preserve original component method names for historic serialized event bindings.
        // They intentionally cannot show or preload without the new explicit campaign boundary.
        [Obsolete("Use PrepareChapterBreak at an eligible stage entry.")]
        public void LoadInterstitialAd() { }
        [Obsolete("Use NotifyChapterClear with the actual campaign stage and prior completion.")]
        public void ShowInterstitialAdWithInterval() { }
        [Obsolete("Direct interstitial showing is disabled; use an eligible chapter clear.")]
        public void ShowInterstitialAd() { }

        private void OnDestroy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            CancelOpportunity();
            ReleasePresentation();
#endif
            if (instance == this) instance = null;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private readonly ChapterBreakAdPolicy policy = new ChapterBreakAdPolicy();
        private InterstitialAd prepared;
        private InterstitialAd presenting;
        private bool initializationStarted, initialized, suspended;

        private static bool NetworkAllowed() =>
            Application.isPlaying && !Application.isBatchMode && Application.isFocused && Time.timeScale > 0f &&
            Application.internetReachability != NetworkReachability.NotReachable;

        private bool Allowed => instance == this && isActiveAndEnabled && Configured && !suspended && NetworkAllowed();

        private void OnEnable() { if (instance == this) SceneManager.sceneLoaded += OnSceneLoaded; }
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            CancelOpportunity();
        }
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) CancelOpportunity();
        }

        private void OnApplicationFocus(bool focused) { if (!focused) ForfeitOpportunity(); }
        private void OnApplicationPause(bool paused)
        {
            suspended = paused;
            if (paused) ForfeitOpportunity();
        }

        private void Update()
        {
            // The game pause/notes/settings overlay sets timeScale=0. Like app interruption
            // and connectivity loss, it forfeits (not queues) an outstanding chapter ad.
            if (policy.HasOpportunity && !Allowed) ForfeitOpportunity();
        }

        private void Prepare(int number, bool alreadyCompleted)
        {
            long previousTicket = policy.CurrentTicket;
            bool waiting = policy.BeginStage(number,alreadyCompleted,Allowed && presenting == null);
            if (previousTicket != policy.CurrentTicket) DropPrepared();
            if (!waiting) return;
            if (initialized) { BeginLoad(); return; }
            if (initializationStarted) return;
            initializationStarted = true;
            try
            {
                MobileAds.Initialize(status => MobileAdsEventExecutor.ExecuteInUpdate(() =>
                {
                    if (this == null || instance != this) return;
                    initialized = status != null;
                    if (initialized) BeginLoad(); // only the current still-live stage may load
                    else
                    {
                        initializationStarted = false;
                        policy.TryBeginLoad(policy.CurrentTicket,false); // spend this candidate; retry only in a new one
                    }
                }));
            }
            catch (Exception error)
            {
                initializationStarted = false;
                policy.TryBeginLoad(policy.CurrentTicket,false);
                Debug.LogWarning("[Cube Shift] Optional ad initialization skipped: " + error.GetType().Name,this);
            }
        }

        private void BeginLoad()
        {
            long ticket = policy.CurrentTicket;
            if (!policy.TryBeginLoad(ticket,Allowed && presenting == null)) return;
            try
            {
                InterstitialAd.Load(androidInterstitialUnitId,new AdRequest(),(ad,error) =>
                    MobileAdsEventExecutor.ExecuteInUpdate(() =>
                    {
                        if (this == null || instance != this)
                        {
                            DestroyAd(ad);
                            return;
                        }
                        bool loaded = error == null && ad != null;
                        if (policy.FinishLoad(ticket,loaded,Allowed && presenting == null))
                        {
                            DropPrepared();
                            prepared = ad;
                        }
                        else DestroyAd(ad); // obsolete, failed or no longer eligible
                    }));
            }
            catch (Exception error)
            {
                policy.FinishLoad(ticket,false,false);
                Debug.LogWarning("[Cube Shift] Optional ad load skipped: " + error.GetType().Name,this);
            }
        }

        private void Clear(int number, bool alreadyCompleted)
        {
            bool ready = false, allowed = Allowed && presenting == null;
            if (allowed && ChapterBreakAdPolicy.Eligible(number,alreadyCompleted) && policy.IsReady(number) && prepared != null)
            {
                try { ready = prepared.CanShowAd(); }
                catch (Exception) { ready = false; }
            }
            bool matching = policy.Matches(number);
            bool show = policy.OnClear(number,alreadyCompleted,allowed,ready);
            if (!show)
            {
                // A stale clear from a different scene must not discard the current candidate.
                if (matching) DropPrepared();
                return;
            }

            // Ownership moves before calling SDK Show; callbacks/duplicate clears cannot reuse it.
            presenting = prepared;
            prepared = null;
            InterstitialAd ad = presenting;
            try
            {
                ad.OnAdFullScreenContentClosed += () => QueueRelease(ad);
                ad.OnAdFullScreenContentFailed += _ => QueueRelease(ad);
                ad.Show();
            }
            catch (Exception error)
            {
                ReleasePresentation();
                Debug.LogWarning("[Cube Shift] Optional ad playback skipped: " + error.GetType().Name,this);
            }
        }

        private void QueueRelease(InterstitialAd ad)
        {
            MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (this != null && presenting == ad) ReleasePresentation();
            });
        }

        private void ForfeitOpportunity()
        {
            policy.Forfeit();
            DropPrepared();
        }
        private void CancelOpportunity()
        {
            policy.Cancel();
            DropPrepared();
        }
        private void DropPrepared()
        {
            InterstitialAd ad = prepared;
            prepared = null;
            DestroyAd(ad);
        }
        private void ReleasePresentation()
        {
            InterstitialAd ad = presenting;
            presenting = null;
            DestroyAd(ad);
        }
        private static void DestroyAd(InterstitialAd ad)
        {
            if (ad == null) return;
            try { ad.Destroy(); }
            catch (Exception) { /* Optional ad cleanup must not block a campaign. */ }
        }
#endif
    }
}
