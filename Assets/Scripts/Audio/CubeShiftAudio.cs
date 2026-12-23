using CubeShift.Core;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace CubeShift.Audio
{
    /// <summary>
    /// Persistent 2D audio. Three synchronized stems share one DSP transport across retries/scenes.
    /// Short tactile cues play from a bounded, priority-aware pool; nothing is synthesized on a roll.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class CubeShiftAudio : MonoBehaviour
    {
        private const string BankPath = "CubeShiftSound/contact-atlas";
        private const string MusicVolumeKey = "CubeShift.Audio.MusicVolume";
        private const string SfxVolumeKey = "CubeShift.Audio.SfxVolume";
        private const string MutedKey = "CubeShift.Audio.Muted";
        private static CubeShiftAudio instance;

        [Header("Mixer (optional; exposed parameter is used only on a matching routed group)")]
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private AudioMixerGroup musicMixerGroup;
        [SerializeField] private AudioMixerGroup sfxMixerGroup;
        [SerializeField] private string musicVolumeParameter = "MusicVolume";
        [SerializeField] private string sfxVolumeParameter = "SFXVolume";

        [Header("Optional replacement music (default is the original adaptive score)")]
        [SerializeField] private AudioClip mainMenuMusic;
        [SerializeField] private AudioClip levelSelectMusic;
        [SerializeField] private AudioClip gameplayMusic;
        [SerializeField, Min(.05f)] private float crossfadeSeconds = AudioValues.FadeDefault;

        [Header("Optional replacement cues")]
        [SerializeField] private AudioClip uiClickClip;
        [SerializeField] private AudioClip uiBackClip;
        [SerializeField] private AudioClip uiSelectClip;
        [SerializeField] private AudioClip fallClip;
        [Header("Defaults")]
        [SerializeField, Range(0,1)] private float defaultMusicVolume = AudioValues.MusicDefault;
        [SerializeField, Range(0,1)] private float defaultSfxVolume = AudioValues.SfxDefault;

        private readonly AudioClip[] clips = new AudioClip[(int)SoundId.Count];
        private readonly AudioSource[] stems = new AudioSource[ClockworkBank.StemCount];
        private readonly float[] stemGains = new float[ClockworkBank.StemCount];
        private readonly AudioSource[] decks = new AudioSource[3]; // Only allocated for authored replacements.
        private readonly int[] stateDeck = { -1,-1,-1 };
        private readonly float[] deckGains = new float[3];
        private readonly float[] renderedStems = { -1f,-1f,-1f };
        private readonly float[] renderedDecks = { -1f,-1f,-1f };
        private readonly AudioSource[] voices = new AudioSource[ScoreMix.VoiceCount];
        private readonly float[] voiceGains = new float[ScoreMix.VoiceCount];
        private readonly float[] voiceShares = new float[ScoreMix.VoiceCount];
        private readonly float[] renderedVoices = { -1f,-1f,-1f };
        private int activeVoices;
        private bool lastMusicSilent, lastSfxSilent;
        private readonly int[] priorities = new int[ScoreMix.VoiceCount];
        private readonly double[] startedAt = new double[ScoreMix.VoiceCount];
        private readonly double[] nextCueTime = new double[(int)SoundId.Count];
        private AudioListener fallbackListener;
        private ClockworkBank bank;
        private ClockworkBank.Decoder decoder;
        private float[] scorePcm;
        private int writingStem, sampleOffset, nextRoll, chapter;
        private Scene lastScene;
        private bool hasScene;
        private bool scoreReady, prefsDirty, started, musicViaMixer, sfxViaMixer, muted;
        private bool transportRunning;
        private volatile bool rebuildDevice;
        private ScoreArc scoreArc;
        private double transportStart;
        private float musicVolume, sfxVolume, duck = 1f;
        private double saveAfter, duckUntil, nextUiTime;
        private MusicState state;

        public static CubeShiftAudio Instance { get { EnsureExists(); return instance; } }
        public float MusicVolume => musicVolume;
        public float SfxVolume => sfxVolume;
        public bool Muted => muted;
        public MusicState CurrentMusicState => state;
        public bool ScoreReady => scoreReady;

        // Only the three SFX handles matter to a gameplay cue. Missing/unsupported clip
        // assets are already handled by Cue; disabled or destroyed native sources are
        // detectable before the optional feedback call enters Unity's audio API.
        internal bool GameplayCueReady
        {
            get
            {
                if(!isActiveAndEnabled)return false;
                if(muted || sfxVolume<=0f)return true;
                for(int i=0;i<voices.Length;i++)if(voices[i]==null)return false;
                return true;
            }
        }

        // Wait until objects with authored inspector clips have had Awake; callers can still bootstrap
        // immediately via Instance from an earlier scene Awake.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureExists()
        {
            if (instance != null) return;
            CubeShiftAudio authored = FindAnyObjectByType<CubeShiftAudio>();
            if (authored != null) { instance = authored; return; }
            new GameObject("CubeShiftAudio").AddComponent<CubeShiftAudio>();
        }

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            musicVolume = AudioValues.ReadVolume(CampaignPreferences.GetFloat(MusicVolumeKey, defaultMusicVolume),
                defaultMusicVolume, AudioValues.MusicDefault);
            sfxVolume = AudioValues.ReadVolume(CampaignPreferences.GetFloat(SfxVolumeKey, defaultSfxVolume),
                defaultSfxVolume, AudioValues.SfxDefault);
            muted = AudioValues.ReadToggle(CampaignPreferences.GetInt(MutedKey, 0));
            for (int i=0; i<stems.Length; i++)
            {
                stems[i] = Source(true);
                stems[i].panStereo = ScoreMix.Pan(i);
            }
            for (int i=0; i<voices.Length; i++) voices[i] = Source(false);
            ConfigureDeck(0, mainMenuMusic);
            ConfigureDeck(1, levelSelectMusic != null ? levelSelectMusic : mainMenuMusic);
            ConfigureDeck(2, gameplayMusic);
            PrepareBank();
        }

        private AudioSource Source(bool music)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.loop = music;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            source.priority = music ? 64 : 32;
            source.outputAudioMixerGroup = music ? musicMixerGroup : sfxMixerGroup;
            return source;
        }

        private void ConfigureDeck(int key, AudioClip overrideClip)
        {
            if (overrideClip == null) return;
            for (int i=0; i<key; i++)
                if (stateDeck[i] >= 0 && decks[stateDeck[i]].clip == overrideClip)
                { stateDeck[key] = stateDeck[i]; return; }
            stateDeck[key] = key;
            decks[key] = Source(true);
            decks[key].clip = overrideClip;
        }

        private void PrepareBank()
        {
            TextAsset asset = Resources.Load<TextAsset>(BankPath);
            bool valid = asset != null && ClockworkBank.TryOpen(asset.bytes, out bank);
            if (asset != null) Resources.UnloadAsset(asset); // The checked copy now belongs to the decoder.
            if (!valid)
            {
                Debug.LogWarning("Cube Shift: Contact Atlas sound bank is missing or invalid. Authored clips remain available.", this);
                return;
            }
            bool haveStems = true, missingCue = false;
            for (int i=0; i<clips.Length; i++)
            {
                SoundId id = (SoundId)i;
                int length = bank.SampleCount(id);
                clips[i] = AudioClip.Create("Contact Atlas · " + id, length, 1, ClockworkBank.Rate, false);
                if (clips[i] == null)
                {
                    if (i < stems.Length) haveStems = false;
                    else missingCue = true;
                    continue;
                }
                if (i < stems.Length) { stems[i].clip = clips[i]; continue; }
                ClockworkBank.Decoder read = bank.Open(id);
                float[] pcm = new float[length]; // Startup only. At most 1.48 s, freed after upload.
                read.Read(pcm);
                if (!clips[i].SetData(pcm, 0))
                {
                    missingCue = true;
                    Destroy(clips[i]); clips[i] = null;
                }
            }
            if (missingCue) Debug.LogWarning("Cube Shift: this audio device could not upload one or more contact cues.", this);
            if (!haveStems)
            {
                ReleaseDecoder();
                Debug.LogWarning("Cube Shift: this audio device could not allocate the complete score.", this);
                return;
            }
            scorePcm = new float[ClockworkBank.StemSamples]; // One shared 1.76 MiB staging buffer, released after warmup.
            decoder = bank.Open(SoundId.Room);
        }

        // Finite startup job: keep long score decoding off the first scene frame, without invoking any
        // Unity object APIs on a background/audio thread. At 24 kHz each 4,800-sample block is complete.
        private void PrepareSomeScore()
        {
            if (bank == null) return;
            double deadline = Time.realtimeSinceStartupAsDouble + .0015;
            int blocks = 0;
            do
            {
                int count = decoder.Read(scorePcm, sampleOffset, ClockworkBank.ChunkSamples);
                sampleOffset += count;
                // Full-track SetData is also valid on Web audio backends that ignore partial-upload offsets.
                if (count != ClockworkBank.ChunkSamples ||
                    (sampleOffset == ClockworkBank.StemSamples && !clips[writingStem].SetData(scorePcm, 0)))
                {
                    ReleaseDecoder();
                    Debug.LogWarning("Cube Shift: score upload was interrupted. Contact cues remain available.", this);
                    return;
                }
                if (sampleOffset == ClockworkBank.StemSamples)
                {
                    sampleOffset = 0;
                    if (++writingStem == stems.Length)
                    {
                        ReleaseDecoder();
                        scoreReady = true;
                        StartTransport();
                        return;
                    }
                    decoder = bank.Open((SoundId)writingStem);
                }
            }
            while (++blocks < 16 && Time.realtimeSinceStartupAsDouble < deadline);
        }

        private void ReleaseDecoder() { decoder = default; bank = null; scorePcm = null; }

        private void StartTransport()
        {
            if (!scoreReady || transportRunning) return;
            double now=AudioSettings.dspTime;
            if (double.IsNaN(now) || double.IsInfinity(now)) return;
            transportStart = now + .10;
            scoreArc.Schedule(transportStart);
            for (int i=0; i<stems.Length; i++)
            {
                stems[i].Stop();
                stems[i].timeSamples = scoreArc.LoopFrame;
                stems[i].PlayScheduled(transportStart);
            }
            transportRunning = true;
        }

        private void OnEnable()
        {
            if (instance != this) return;
            SceneManager.sceneLoaded += OnScene;
            AudioSettings.OnAudioConfigurationChanged += OnDeviceChanged;
            if (started) { Activate(SceneManager.GetActiveScene()); StartTransport(); }
        }

        private void Start()
        {
            if (instance != this) return;
            started = true;
            Activate(SceneManager.GetActiveScene());
            RefreshRouting();
            UpdateMix(1f, true);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnScene;
            AudioSettings.OnAudioConfigurationChanged -= OnDeviceChanged;
            if (instance != this) return;
            StopSources(stems); StopSources(voices); StopSources(decks);
            transportRunning = false;
            if (fallbackListener != null) fallbackListener.enabled = false;
            hasScene = false;
            FlushSettings();
        }

        private static void StopSources(AudioSource[] sources)
        {
            for (int i=0; i<sources.Length; i++) if (sources[i] != null) sources[i].Stop();
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            DisposeGenerated();
        }

        private void OnDeviceChanged(bool deviceWasChanged)
        {
            // The OS may invalidate script-created PCM (e.g. a new HDMI/USB output). Coalesce callbacks
            // and rebuild on the next main-thread tick, even when a previous warmup had not finished.
            rebuildDevice = true;
        }

        private void DisposeGenerated()
        {
            ReleaseDecoder();
            for (int i=0; i<clips.Length; i++)
            {
                if (clips[i] != null) Destroy(clips[i]);
                clips[i] = null;
            }
        }

        private void RestoreDevice()
        {
            rebuildDevice = false;
            transportRunning = false; scoreReady = false;
            StopSources(stems); StopSources(voices); StopSources(decks);
            for (int i=0; i<stems.Length; i++) stems[i].clip = null;
            for (int i=0; i<voices.Length; i++) voices[i].clip = null;
            DisposeGenerated();
            writingStem = sampleOffset = activeVoices = 0;
            for (int i=0; i<3; i++) { renderedStems[i] = renderedVoices[i] = renderedDecks[i] = -1f; }
            lastMusicSilent = !(muted || musicVolume <= 0f);
            lastSfxSilent = !(muted || sfxVolume <= 0f);
            PrepareBank();
            RefreshRouting();
        }

        private void OnScene(Scene scene, LoadSceneMode mode)
        {
            // An additive utility/camera scene need not change the musical state of the active level.
            if (mode == LoadSceneMode.Single || scene == SceneManager.GetActiveScene()) Activate(scene);
        }

        private void Activate(Scene scene)
        {
            if (!scene.IsValid() || (hasScene && scene == lastScene)) return;
            lastScene = scene; hasScene = true;
            int stage = CampaignRules.SceneNumber(scene.name);
            chapter = Mathf.Clamp((stage-1) / CampaignRules.ChapterSize,0,4);
            EnsureAudibleListener();
            PlayMusicState(scene.name.StartsWith("Level_", System.StringComparison.Ordinal)
                || scene.name.StartsWith("CubeShift_", System.StringComparison.Ordinal)
                ? MusicState.Gameplay : MusicState.MainMenu);
        }

        /// <summary>Let browsing a chapter hint at its instrumentation without restarting or unmuting.</summary>
        public void PreviewChapter(int zeroBased) { chapter = Mathf.Clamp(zeroBased,0,4); }

        public void PlayMusicState(MusicState value, bool instant = false)
        {
            if ((uint)value > (uint)MusicState.Gameplay) return;
            state = value;
            scoreArc.SetSceneState(state,chapter);
            // Re-selecting an existing room never restarts its music (even during a previous fade).
            if (instant) UpdateMix(1f, true);
        }

        private void Update()
        {
            if (rebuildDevice) RestoreDevice();
            PrepareSomeScore();
            if (scoreReady && !transportRunning) StartTransport();
            if (transportRunning) scoreArc.Observe(AudioSettings.dspTime);
            // Same interpolation coefficient on ALL lanes: every in-between mix is a convex blend.
            float t = AudioValues.FadeWeight(Time.unscaledDeltaTime,crossfadeSeconds);
            UpdateMix(t, false);
            if (activeVoices != 0) UpdateVoiceLevels(PlayingMask(), -1, false);
            if (prefsDirty && Time.unscaledTimeAsDouble >= saveAfter) FlushSettings();
        }

        private void UpdateMix(float t, bool instant)
        {
            LevelManager level = state == MusicState.Gameplay ? LevelManager.Instance : null;
            int required = level != null && level.ActiveLevel != null ? (int)level.ActiveLevel.RequiredObjectives : 0;
            ScoreMix mix = ScoreMix.For(state, required, level != null ? (int)level.CompletedObjectives : 0,
                level != null ? level.MoveCount : 0, Time.timeScale <= 0f, level != null && level.IsLevelComplete, chapter, scoreArc.Section);
            float targetDuck = Time.unscaledTimeAsDouble < duckUntil ? .52f : 1f;
            if (instant) duck = targetDuck;
            else duck = Mathf.MoveTowards(AudioValues.Level(duck,1f), targetDuck, AudioValues.Delta(Time.unscaledDeltaTime) *
                (targetDuck < duck ? 8f : .95f));
            float bus = (musicViaMixer ? 1f : musicVolume) * ScoreMix.MusicGain * duck;
            bool silence = muted || musicVolume <= 0f;
            int replacement = stateDeck[(int)state];
            mix.Advance(stemGains,deckGains,replacement,t);
            float transportFade = transportRunning
                ? AudioValues.Level((float)((AudioSettings.dspTime - transportStart) / .18)) : 0f;
            for (int i=0; i<stems.Length; i++)
            {
                if (stems[i] == null) continue;
                WriteVolume(stems[i], stemGains[i] * bus * transportFade, ref renderedStems[i]);
                if (lastMusicSilent != silence) stems[i].mute = silence;
            }
            for (int i=0; i<decks.Length; i++)
            {
                AudioSource source = decks[i];
                if (source == null) continue;
                float target = i == replacement ? 1f : 0f;
                WriteVolume(source, deckGains[i] * bus, ref renderedDecks[i]);
                if (lastMusicSilent != silence) source.mute = silence;
                if (target > 0f && !source.isPlaying) source.Play();
                else if (target == 0f && deckGains[i] < .0003f && source.isPlaying) source.Stop();
            }
            lastMusicSilent = silence;
        }

        private static void WriteVolume(AudioSource source, float value, ref float rendered)
        {
            value=AudioValues.Level(value);
            if (!AudioValues.Finite(rendered) || Mathf.Abs(value-rendered) > .000025f || (value == 0f && rendered != 0f))
            { source.volume = value; rendered = value; }
        }

        public void SetMusicVolume(float value)
        {
            value = AudioValues.Level(value,AudioValues.Level(musicVolume,AudioValues.MusicDefault));
            if (Mathf.Approximately(musicVolume, value)) return;
            musicVolume = value; ChangedSettings();
        }

        public void SetSfxVolume(float value)
        {
            value = AudioValues.Level(value,AudioValues.Level(sfxVolume,AudioValues.SfxDefault));
            if (Mathf.Approximately(sfxVolume, value)) return;
            sfxVolume = value; ChangedSettings();
        }

        public void SetMuted(bool value)
        {
            if (muted == value) return;
            muted = value; ChangedSettings();
        }
        public void ToggleMute() => SetMuted(!muted);

        private void ChangedSettings()
        {
            CampaignPreferences.SetFloat(MusicVolumeKey, musicVolume);
            CampaignPreferences.SetFloat(SfxVolumeKey, sfxVolume);
            CampaignPreferences.SetInt(MutedKey, muted ? 1 : 0);
            prefsDirty = true;
            saveAfter = Time.unscaledTimeAsDouble + .45; // Avoid a synchronous disk save on every slider pixel.
            RefreshRouting();
            UpdateMix(0f, false); // Apply mute/volume to BOTH sides of an ongoing fade immediately.
        }

        private void FlushSettings() { if (prefsDirty) { CampaignPreferences.Save(); prefsDirty = false; } }
        private void OnApplicationPause(bool paused) { if (paused) FlushSettings(); }
        private void OnApplicationQuit() => FlushSettings();

        private void RefreshRouting()
        {
            // Exposed mixer and per-source fallback are alternatives, never two multipliers for the slider.
            musicViaMixer = SetExposed(musicMixerGroup, musicVolumeParameter, musicVolume);
            sfxViaMixer = SetExposed(sfxMixerGroup, sfxVolumeParameter, sfxVolume);
            UpdateVoiceLevels(PlayingMask(), -1, true);
        }

        private int PlayingMask()
        {
            int mask = 0;
            for (int i=0; i<voices.Length; i++) if (voices[i] != null && voices[i].isPlaying) mask |= 1 << i;
            return mask;
        }

        private void UpdateVoiceLevels(int mask, int startingSeat, bool instant)
        {
            activeVoices = mask;
            float scale = VoicePolicy.Scale(mask, priorities);
            bool silence = muted || sfxVolume <= 0f;
            float bus = ScoreMix.SfxBusGain * (sfxViaMixer ? 1f : sfxVolume);
            for (int i=0; i<voices.Length; i++)
            {
                if (voices[i] == null) continue;
                float target = (mask & (1 << i)) != 0 ? VoicePolicy.Weight(priorities[i]) * scale : 0f;
                // New contacts get their attack; when a peer ends, let the remaining tail rise slowly
                // instead of pumping. A voice is always at or below its fair share of the bus.
                float current=AudioValues.Level(voiceShares[i]);
                voiceShares[i] = instant || i == startingSeat || target <= current ? target
                    : Mathf.MoveTowards(current, target, AudioValues.Delta(Time.unscaledDeltaTime)*5f);
                WriteVolume(voices[i], bus * voiceShares[i] * voiceGains[i], ref renderedVoices[i]);
                if (lastSfxSilent != silence) voices[i].mute = silence;
            }
            lastSfxSilent = silence;
        }

        private bool SetExposed(AudioMixerGroup group, string parameter, float volume)
        {
            if (!started || audioMixer == null || group == null || group.audioMixer != audioMixer ||
                string.IsNullOrWhiteSpace(parameter)) return false;
            return audioMixer.SetFloat(parameter, 20f * Mathf.Log10(Mathf.Max(.0001f, volume)));
        }

        public void PlayUIClick() => Cue(SoundId.Click, 2, .075, uiClickClip, true);
        public void PlayUIBack() => Cue(SoundId.Back, 2, .075, uiBackClip, true);
        public void PlayUISelect() => Cue(SoundId.Select, 2, .11, uiSelectClip, true);
        public void PlayFall() { Duck(.5); Cue(SoundId.Fall, 3, .24, fallClip); }
        public void PlayWin() { Duck(.80); Cue(SoundId.Win, 4, .46); }
        public void PlayIce() => Cue(SoundId.Ice, 1, .24);
        public void PlayJump() => Cue(SoundId.Jump, 2, .16);
        public void PlayFracture() => Cue(SoundId.Fracture, 2, .09);
        public void PlaySwitch() => Cue(SoundId.Switch, 2, .08);
        public void PlayReject() => Cue(SoundId.Reject, 1, .28);
        public void PlayUndo() => Cue(SoundId.Undo, 2, .13);
        public void PlayTurntable() => Cue(SoundId.Turntable, 2, .12);
        public void PlayRoll()
        {
            SoundId id = (SoundId)((int)SoundId.RollA + nextRoll);
            nextRoll = (nextRoll + 1) % 3;
            Cue(id, 0, .05);
        }
        private void Duck(double seconds)
        {
            // Silent SFX shouldn't change the mix for a player who turned off contact sounds.
            if (!muted && sfxVolume > 0f) duckUntil = System.Math.Max(duckUntil, Time.unscaledTimeAsDouble + seconds);
        }

        private void Cue(SoundId id, int priority, double cooldown, AudioClip authored = null, bool ui = false)
        {
            if (muted || sfxVolume <= 0f) return;
            double now = Time.unscaledTimeAsDouble;
            int k = (int)id;
            if (now < nextCueTime[k] || (ui && now < nextUiTime)) return;
            AudioClip clip = authored != null ? authored : clips[k];
            if (!PlayPooled(clip, 1f, priority, now)) return;
            nextCueTime[k] = now + cooldown;
            if (ui) nextUiTime = now + .065;
        }

        public void PlaySfx(AudioClip clip, float volumeScale = 1f)
        {
            if (!muted && sfxVolume > 0f) PlayPooled(clip, AudioValues.Level(volumeScale), 2, Time.unscaledTimeAsDouble);
        }

        private bool PlayPooled(AudioClip clip, float gain, int priority, double now)
        {
            if (clip == null || gain <= 0f) return false;
            int playing = PlayingMask();
            // Important events may replace an older/lower-priority click. Rolls never interrupt a win.
            int seat = VoicePolicy.Choose(playing, priority, priorities, startedAt);
            if (seat < 0) return false;
            AudioSource source = voices[seat];
            source.Stop();
            source.clip = clip;
            priorities[seat] = priority; startedAt[seat] = now; voiceGains[seat] = gain;
            UpdateVoiceLevels(playing | (1 << seat), seat, false);
            source.Play();
            return true;
        }

        private void EnsureAudibleListener()
        {
            // Scene boundary only, never on a contact/click. All shipping scenes already have a listener.
            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            bool hasSceneListener = false;
            for (int i=0; i<listeners.Length; i++)
                if (listeners[i] != fallbackListener && listeners[i].isActiveAndEnabled)
                { hasSceneListener = true; break; }
            if (!hasSceneListener && fallbackListener == null) fallbackListener = gameObject.AddComponent<AudioListener>();
            if (fallbackListener != null) fallbackListener.enabled = !hasSceneListener;
        }
    }
}
