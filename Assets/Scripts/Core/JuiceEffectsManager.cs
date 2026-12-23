using CubeShift.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace CubeShift.Core
{
    /// <summary>Four fixed emitters, constructed only when optional effects are enabled. No per-contact object allocation.</summary>
    [DefaultExecutionOrder(-500)]
    public sealed class JuiceEffectsManager : MonoBehaviour
    {
        public static JuiceEffectsManager Instance { get; private set; }

        internal bool GameplayHasDestroyedEmitter
        {
            get
            {
                for(int i=0;i<pool.Length;i++)
                    if(GameplayFeedback.DestroyedNativeObject(pool[i]))return true;
                return false;
            }
        }

        private static readonly Color CoolDust = new Color32(134, 190, 201, 144);
        private static readonly Color Ceramic = new Color32(248, 130, 98, 237);
        private static readonly Color SplitEdge = new Color32(255, 200, 134, 242);
        private static readonly Color Amber = new Color32(251, 189, 92, 247);
        private static readonly Color Aqua = new Color32(95, 217, 207, 237);
        private static readonly Color Pearl = new Color32(219, 235, 219, 245);
        private const float Tau = 6.2831853f;
        private readonly ParticleSystem[] pool = new ParticleSystem[4];
        private Material material;
        private bool creationAttempted;
        private Color chapterAccent = Aqua;
        private Color contactColor = CoolDust;
        private Vector3 lastContact;
        private bool hasContact;
        private uint seed = 0x527a411du;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance == null) new GameObject("Cube Shift · contact effects").AddComponent<JuiceEffectsManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void EnsureEmitters()
        {
            if (creationAttempted || PresentationSettings.ReducedEffects || !isActiveAndEnabled) return;
            creationAttempted = true;
            // The shader lives in Resources so its actual URP pass is present in mobile players.
            // If this renderer has no compatible pass, optional FX must not produce a pink fallback.
            Shader shader = Resources.Load<Shader>("CubeShiftEffects/SignalShard");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("Cube Shift: optional contact particles are unavailable on this renderer.", this);
                return;
            }
            material = new Material(shader) { name = "Cube Shift / signal shards (runtime)" };
            Gradient fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(.92f,0), new GradientAlphaKey(.83f,.27f), new GradientAlphaKey(0f,1) });
            AnimationCurve shrink = AnimationCurve.EaseInOut(0f,1f,1f,.28f);
            pool[0] = CreateLane("01 · contact", 18, .30f, false, fade, shrink);
            pool[1] = CreateLane("02 · ceramic", 28, .95f, false, fade, shrink);
            pool[2] = CreateLane("03 · latch", 24, .32f, false, fade, shrink);
            pool[3] = CreateLane("04 · resolve", 40, .66f, true, fade, shrink);
        }

        private ParticleSystem CreateLane(string label, int capacity, float gravity, bool unscaled, Gradient fade, AnimationCurve shrink)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var ps = child.AddComponent<ParticleSystem>();
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.useUnscaledTime = unscaled;
            main.startLifetime = .5f;
            main.startColor = Color.white;
            main.gravityModifier = gravity;
            main.maxParticles = capacity;
            var shape = ps.shape;
            shape.enabled = false;
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0;
            emission.rateOverDistance = 0;
            var gradient = ps.colorOverLifetime;
            gradient.enabled = true;
            gradient.color = new ParticleSystem.MinMaxGradient(fade);
            var sizing = ps.sizeOverLifetime;
            sizing.enabled = true;
            sizing.size = new ParticleSystem.MinMaxCurve(1f,shrink);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return ps;
        }

        private void OnEnable()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded += SceneLoaded;
            PresentationSettings.ReducedEffectsChanged += ReducedChanged;
            ReducedChanged(PresentationSettings.ReducedEffects);
            SetChapterInk(SceneManager.GetActiveScene());
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            PresentationSettings.ReducedEffectsChanged -= ReducedChanged;
            ParkEmitters();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (material != null) Destroy(material);
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) { hasContact = false; Clear(); SetChapterInk(scene); }
        }

        private void SetChapterInk(Scene scene)
        {
            if (!scene.IsValid()) return;
            int stage = CampaignRules.SceneNumber(scene.name);
            chapterAccent = CampaignTheme.AccentForChapter(CampaignTheme.ChapterOf(stage));
            contactColor = Color.Lerp(CoolDust, chapterAccent, .22f);
            contactColor.a = CoolDust.a;
        }

        private void ReducedChanged(bool reduced)
        {
            if (reduced) { ParkEmitters(); return; }
            EnsureEmitters();
            for (int i=0;i<pool.Length;i++) if (pool[i] != null && !pool[i].isPlaying) pool[i].Play(false);
        }

        private void ParkEmitters()
        {
            for (int i=0;i<pool.Length;i++) if (pool[i] != null)
                pool[i].Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        private void Clear()
        {
            for (int i=0;i<pool.Length;i++) if (pool[i] != null) pool[i].Clear(false);
        }

        public void SpawnLandingDust(Vector3 position)
        {
            lastContact = position; hasContact = true;
            if (PresentationSettings.ReducedEffects || pool[0] == null) return;
            Vector3 foot = position + Vector3.down * .465f;
            // Four tiny contact flecks, low and outward from the base. No central cloud over face markings.
            float phase = Next() * Tau;
            for (int i=0;i<4;i++)
            {
                Vector3 outwards = Horizontal(phase + i*Tau/4f);
                Emit(0, foot + outwards*.31f, outwards*(.40f+.32f*Next()) + Vector3.up*(.18f+Next()*.16f),
                    contactColor, .045f+Next()*.035f, .19f+Next()*.09f);
            }
        }

        // Keep the historical public combined effect API for existing inspector/tests;
        // gameplay uses the facade's independent sound and visual lanes.
        public void SpawnTileBreakParticles(Vector3 position) => GameplayFeedback.Fracture(position);

        internal void SpawnTileBreakVisualOnly(Vector3 position)
        {
            if (PresentationSettings.ReducedEffects || pool[1] == null) return;
            float phase = Next()*Tau;
            for (int i=0;i<12;i++)
            {
                Vector3 outwards = Horizontal(phase + (i+Next()*.5f)*Tau/12f);
                Emit(1, position + Vector3.up*.13f + outwards*(.15f+Next()*.20f),
                    outwards*(.55f+Next()*.85f) + Vector3.up*(.38f+Next()*1.1f),
                    i%4==0 ? SplitEdge : Ceramic, .053f+Next()*.072f, .29f+Next()*.20f);
            }
        }

        public void SpawnButtonPressParticles(Vector3 position, Color color) => GameplayFeedback.Switch(position,color);

        internal void SpawnButtonPressVisualOnly(Vector3 position, Color color)
        {
            if (PresentationSettings.ReducedEffects || pool[2] == null) return;
            color = Color.Lerp(color,Pearl,.24f);
            color.a = .95f;
            // A short circuit closing at four pairwise contacts, distinct in shape as well as hue.
            for (int i=0;i<8;i++)
            {
                Vector3 dir = Horizontal(i*Tau/8f);
                bool cardinal = (i&1)==0;
                Emit(2, position + Vector3.up*.16f + dir*.31f,
                    dir*(cardinal ? 1.04f : .48f) + Vector3.up*(cardinal ? .47f : .25f),
                    cardinal ? color : Pearl, cardinal ? .085f : .05f, cardinal ? .38f : .23f);
            }
        }

        public void SpawnVictoryConfetti()
        {
            if (PresentationSettings.ReducedEffects || pool[3] == null) return;
            Vector3 origin;
            if (hasContact) origin = lastContact - Vector3.up*.28f;
            else
            {
                Camera cam = Camera.main;
                if (cam == null) return;
                origin = cam.ViewportToWorldPoint(new Vector3(.5f,.5f,Mathf.Max(3f,cam.nearClipPlane+3f)));
            }
            // A compact two-tier orbital seal around the solved tile; text stays legible.
            for (int i=0;i<28;i++)
            {
                bool inner = i<12;
                int count = inner ? 12 : 16;
                float angle = (inner ? i : i-12+.5f) * Tau/count;
                Vector3 dir = Horizontal(angle);
                Emit(3, origin + dir*(inner ? .32f : .46f), dir*(inner ? .53f : .99f) +
                    Vector3.up*((inner ? 1.68f : 2.0f) + .24f*Next()),
                    i%5==0 ? Pearl : inner ? Amber : chapterAccent,
                    (inner ? .077f : .090f) + .035f*Next(), (inner ? .62f : .82f) + .12f*Next());
            }
        }

        private static Vector3 Horizontal(float angle) => new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
        private float Next()
        {
            unchecked { seed = seed*1664525u+1013904223u; }
            return (seed >> 8) * (1f/16777216f); // Private visual sequence; never touches gameplay random state.
        }
        private void Emit(int lane, Vector3 p, Vector3 velocity, Color color, float size, float life)
        {
            var particle = new ParticleSystem.EmitParams
            {
                position = p, velocity = velocity, startColor = color, startSize = size,
                startLifetime = life, rotation = 360f*Next(), angularVelocity = (Next()-.5f)*160f
            };
            pool[lane].Emit(particle,1);
        }
    }
}
