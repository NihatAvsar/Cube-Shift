using System;
using System.Collections.Generic;
using CubeShift.Audio;
using CubeShift.Core;
using CubeShift.Player;
using CubeShift.Tiles;
using CubeShift.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CubeShift.LevelDesign
{
    /// <summary>
    /// Read-only, scene-local signals from the actual switch wiring. The world
    /// marks are narrow floating lines without colliders or a solid deck. Every
    /// source/receiver edge owns a fixed pair of reusable LineRenderers.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CircuitFeedbackView : MonoBehaviour
    {
        private const float TravelSeconds = .64f;
        private const float MarkSeconds = 1.35f;
        private const float CueSeconds = 2.1f;
        private const int CurvePoints = 8;
        private const int CirclePoints = 12;
        private static readonly Color OpenInk = new Color32(141, 247, 223, 255);
        private static readonly Color ShutInk = new Color32(255, 191, 127, 255);
        private readonly Dictionary<TileBase, Edge[]> graph = new();
        private PlayerCubeController player;
        private LevelManager manager;
        private float spacing;
        private Material lineInk;
        private InterfaceViewport viewport;
        private RectTransform card;
        private Image rail;
        private TMP_Text heading, body;
        private TileBase source;
        private Edge[] displayed;
        private float began;
        private int rewind, move, openCount, closedCount;
        private RequiredCubeFace needed;
        private CubeFace actual;
        private bool rejected, reduced, lastPad, cueActive;

        private sealed class Edge
        {
            public TileBase Target;
            public LineRenderer Pulse, Mark;
        }

        public void Initialize(PlayerCubeController owner, LevelManager room, float tileSize)
        {
            player = owner;
            manager = room;
            spacing = Mathf.Max(.01f, tileSize);
            lineInk = Resources.Load<Material>("CubeShift/CircuitSignalInk");
            if (lineInk != null && (lineInk.shader == null || !lineInk.shader.isSupported)) lineInk = null;
        }

        // Receivers come from LevelCircuitBinder's original exact arrays. Do
        // not find similarly colored doors, names, tiles or nearby geometry.
        public void Bind<T>(TileBase origin, T[] receivers) where T : TileBase
        {
            if (!isActiveAndEnabled || origin == null || receivers == null || graph.ContainsKey(origin)) return;
            try { BindEdges(origin, receivers); }
            catch (Exception error) { DisablePresentation(error); }
        }

        private void BindEdges<T>(TileBase origin, T[] receivers) where T : TileBase
        {
            EnsureCard();
            var edges = new List<Edge>(receivers.Length);
            foreach (T receiver in receivers)
            {
                if (receiver == null || receiver.gameObject.scene != gameObject.scene) continue;
                var edge = new Edge { Target = receiver };
                if (lineInk != null)
                {
                    edge.Pulse = Line("Circuit travel", CurvePoints, .045f);
                    edge.Mark = Line("Circuit receiver", CirclePoints, .032f);
                }
                edges.Add(edge);
            }
            graph.Add(origin, edges.ToArray());
        }

        private LineRenderer Line(string id, int count, float width)
        {
            var child = new GameObject(id, typeof(LineRenderer));
            child.transform.SetParent(transform, false);
            var line = child.GetComponent<LineRenderer>();
            line.sharedMaterial = lineInk;
            line.useWorldSpace = true;
            line.positionCount = count;
            line.widthMultiplier = spacing * width;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.alignment = LineAlignment.View;
            line.enabled = false;
            return line;
        }

        private void EnsureCard()
        {
            if (card != null) return;
            // A passive safe-area notice, below the pause/menu overlays, with
            // no raycasting or interactive controls. Reuse one card all run.
            viewport = InterfaceViewport.Create(transform, "Circuit notice", 14, out Canvas canvas);
            canvas.GetComponent<GraphicRaycaster>().enabled = false;
            card = InterfaceKit.Box(viewport.transform, "Circuit feedback", 0, 0, 360, 52,
                new Color32(13, 25, 35, 248)).rectTransform;
            rail = InterfaceKit.Box(card, "Signal strip", 0, 0, 3, 42, OpenInk);
            heading = InterfaceKit.Label(card, "Signal type", "", 0, 13, 340, 19, 11,
                CampaignTheme.Secondary, true, TextAlignmentOptions.Center);
            body = InterfaceKit.Label(card, "Signal detail", "", 0, -10, 340, 24, 16,
                CampaignTheme.Paper, true, TextAlignmentOptions.Center, 12);
            body.richText = true;
            viewport.LayoutChanged += Layout;
            Layout();
            card.gameObject.SetActive(false);
        }

        private void Layout()
        {
            if (viewport == null || card == null) return;
            lastPad = InterfacePreferences.ShouldShowPad;
            float w = viewport.Compact ? 328f : 408f;
            float y = viewport.Compact ? (lastPad ? 156f : 63f) : 11f;
            InterfaceKit.Pin(card, new Vector2(.5f, 0f), new Vector2(.5f, 0f), 0f, y, w, 52f);
            InterfaceKit.Place(rail.rectTransform, -w * .5f + 4f, 0f, 3f, 44f);
            InterfaceKit.Place(heading.rectTransform, 0f, 13f, w - 18f, 18f);
            InterfaceKit.Place(body.rectTransform, 0f, -9f, w - 18f, 25f);
        }

        private bool CanPresent =>
            isActiveAndEnabled && player != null && player.isActiveAndEnabled && manager != null &&
            manager.isActiveAndEnabled && !player.IsFalling && !manager.IsTransitioning &&
            !manager.IsLevelComplete && Time.timeScale > 0f && !GameplayPauseMenu.IsPaused &&
            gameObject.scene == SceneManager.GetActiveScene();

        private static bool Visible(TileBase tile) =>
            tile != null && tile.isActiveAndEnabled;
        private static bool ReceiverOpen(TileBase tile) =>
            tile is DoorTile door ? door.IsOpen : tile is ToggleBridgeTile bridge && bridge.IsActive;

        private bool StartCue(TileBase origin, bool mismatch)
        {
            if (!CanPresent || !Visible(origin) || !graph.TryGetValue(origin, out Edge[] edges)) return false;
            Clear();
            source = origin;
            displayed = edges;
            rejected = mismatch;
            cueActive = true;
            rewind = player.RewindSerial;
            move = manager.MoveCount;
            began = Time.unscaledTime;
            reduced = PresentationSettings.ReducedEffects;
            card.gameObject.SetActive(true);
            return true;
        }

        /// Invoked after a successfully accepted contact updates its linked receivers.
        public void Activated(TileBase origin) => ShowAccepted(origin);

        private void ShowAccepted(TileBase origin)
        {
            if (!StartCue(origin, false)) return;
            foreach (Edge edge in displayed)
            {
                if (!Visible(edge.Target)) continue;
                bool open = ReceiverOpen(edge.Target);
                if (open) openCount++; else closedCount++;
                PrepareEdge(edge, open);
            }
            UpdateText();
        }

        /// Invoked only on an actual wrong-face landing. Never implies a receiver changed.
        public void Rejected(TileBase origin, RequiredCubeFace required, CubeFace landed) => ShowRejected(origin,required,landed);

        // A fake-null Unity handle is different from an ordinary missing CLR object.
        // The facade consults this on a standalone-player NullReferenceException only.
        internal bool GameplayNativeObjectLost
        {
            get
            {
                if(GameplayFeedback.DestroyedNativeObject(viewport) || GameplayFeedback.DestroyedNativeObject(card) ||
                   GameplayFeedback.DestroyedNativeObject(rail) || GameplayFeedback.DestroyedNativeObject(heading) ||
                   GameplayFeedback.DestroyedNativeObject(body) || GameplayFeedback.DestroyedNativeObject(player) ||
                   GameplayFeedback.DestroyedNativeObject(manager))return true;
                if(displayed!=null)
                    foreach(var edge in displayed)
                        if(edge!=null && (GameplayFeedback.DestroyedNativeObject(edge.Target) ||
                            GameplayFeedback.DestroyedNativeObject(edge.Pulse) || GameplayFeedback.DestroyedNativeObject(edge.Mark)))return true;
                return false;
            }
        }

        private void ShowRejected(TileBase origin, RequiredCubeFace required, CubeFace landed)
        {
            if (required.Matches(landed) || !StartCue(origin, true)) return;
            needed = required;
            actual = landed;
            UpdateText();
        }

        private void PrepareEdge(Edge edge, bool open)
        {
            if (edge.Pulse == null || edge.Mark == null) return;
            Color ink = open ? OpenInk : ShutInk;
            edge.Pulse.startColor = new Color(ink.r, ink.g, ink.b, 0f);
            edge.Pulse.endColor = ink;
            edge.Mark.startColor = edge.Mark.endColor = ink;
            Vector3 center = edge.Target.transform.position + Vector3.up * (.6f * spacing);
            float radius = .19f * spacing;
            // Hovering ring for raised/open; an X for lowered/closed. Both
            // are visibly detached from the floor and have no area or volume.
            edge.Mark.loop = open;
            edge.Mark.positionCount = open ? CirclePoints : 5;
            if (open)
            {
                for (int i = 0; i < CirclePoints; i++)
                {
                    float t = (2f * Mathf.PI * i) / CirclePoints;
                    edge.Mark.SetPosition(i, center + new Vector3(Mathf.Cos(t) * radius, 0f, Mathf.Sin(t) * radius));
                }
            }
            else
            {
                var a = new Vector3(radius, 0f, radius);
                var b = new Vector3(radius, 0f, -radius);
                edge.Mark.SetPosition(0, center - a);
                edge.Mark.SetPosition(1, center + a);
                edge.Mark.SetPosition(2, center);
                edge.Mark.SetPosition(3, center + b);
                edge.Mark.SetPosition(4, center - b);
            }
            edge.Mark.enabled = reduced;
            edge.Pulse.enabled = false; // Set valid geometry before its first visible frame.
        }

        private void UpdateText()
        {
            if (!cueActive || card == null) return;
            rail.color = rejected ? ShutInk : OpenInk;
            heading.text = rejected ? CampaignLocale.T("FACE MISMATCH", "YÜZ EŞLEŞMEDİ")
                : source is PressurePlateTile ? CampaignLocale.T("PLATE ACCEPTED", "PLAKA KABUL ETTİ")
                : CampaignLocale.T("SWITCH ACCEPTED", "DÜĞME KABUL ETTİ");
            body.text = rejected ? CircuitCueText.Rejection(needed, actual)
                : CircuitCueText.Receivers(source is PressurePlateTile, openCount, closedCount);
        }

        private void LateUpdate()
        {
            if (!cueActive) return;
            if (!CanPresent || !Visible(source) || rewind != player.RewindSerial ||
                manager.MoveCount < move || (rejected && manager.MoveCount != move))
            {
                Clear();
                return;
            }
            float elapsed = Time.unscaledTime - began;
            if (elapsed >= CueSeconds) { Clear(); return; }
            if (lastPad != InterfacePreferences.ShouldShowPad) Layout();
            if (rejected || displayed == null) return;

            foreach (Edge edge in displayed)
            {
                if (edge.Pulse == null || edge.Mark == null) continue;
                if (!Visible(edge.Target))
                {
                    edge.Mark.enabled = edge.Pulse.enabled = false;
                    continue;
                }
                edge.Mark.enabled = elapsed < MarkSeconds && (reduced || elapsed >= TravelSeconds * .8f);
                edge.Pulse.enabled = !reduced && elapsed < TravelSeconds;
                if (!edge.Pulse.enabled) continue;
                Vector3 from = source.transform.position + Vector3.up * (.63f * spacing);
                Vector3 to = edge.Target.transform.position + Vector3.up * (.63f * spacing);
                float lift = Mathf.Clamp(Vector3.Distance(from, to) * .13f, .25f * spacing, .82f * spacing);
                float end = Mathf.Clamp01(elapsed / TravelSeconds);
                float start = Mathf.Max(0f, end - .23f);
                for (int i = 0; i < CurvePoints; i++)
                {
                    float t = Mathf.Lerp(start, end, i / (float)(CurvePoints - 1));
                    edge.Pulse.SetPosition(i, Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * lift));
                }
            }
        }

        private void OnEnable()
        {
            CampaignLocale.Changed += LocaleChanged;
            PresentationSettings.ReducedEffectsChanged += ReducedChanged;
        }

        private void OnDisable()
        {
            CampaignLocale.Changed -= LocaleChanged;
            PresentationSettings.ReducedEffectsChanged -= ReducedChanged;
            Clear();
        }

        private void OnDestroy()
        {
            if (viewport != null) viewport.LayoutChanged -= Layout;
        }

        private void LocaleChanged() { if (!CanPresent) Clear(); else UpdateText(); }

        private void ReducedChanged(bool value)
        {
            reduced = value;
            if (!cueActive || displayed == null) return;
            if (!CanPresent) { Clear(); return; }
            // When reducing motion, stop every current pulse immediately;
            // do not resurrect it when motion is re-enabled mid-cue.
            if (value)
            {
                foreach (Edge edge in displayed)
                {
                    if (edge.Pulse != null) edge.Pulse.enabled = false;
                    if (!rejected && edge.Mark != null && Visible(edge.Target))
                        edge.Mark.enabled = Time.unscaledTime - began < MarkSeconds;
                }
            }
            else
            {
                // Do not restart a mid-flight signal when leaving reduced mode.
                Clear();
            }
        }

        // A presentation/resource fault must not propagate through the
        // controller's landing coroutine or stop a correct button/plate action.
        // Hide even partially constructed children, warn once, and keep the
        // actual board and linked tile callbacks intact.
        private void DisablePresentation(Exception error)
        {
            Debug.LogWarning("Circuit signal presentation disabled: " + error.Message, this);
            enabled = false;
            gameObject.SetActive(false);
        }

        private void OnApplicationFocus(bool focused) { if (!focused) Clear(); }
        private void OnApplicationPause(bool suspended) { if (suspended) Clear(); }

        private void Clear()
        {
            if (displayed != null)
                foreach (Edge edge in displayed)
                {
                    if (edge.Pulse != null) edge.Pulse.enabled = false;
                    if (edge.Mark != null) edge.Mark.enabled = false;
                }
            displayed = null;
            source = null;
            cueActive = false;
            openCount = closedCount = 0;
            if (card != null) card.gameObject.SetActive(false);
        }
    }
}
