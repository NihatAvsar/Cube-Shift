using System;
using CubeShift.Core;
using CubeShift.LevelDesign;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CubeShift.EditorTools
{
    /// <summary>Native import and optional read-only live scene checks. No save/turn mutations.</summary>
    public static class CircuitFeedbackChecks
    {
        [MenuItem("Tools/Cube Shift/QA/Validate circuit signal material")]
        public static void ValidateImported()
        {
            var ink = Resources.Load<Material>("CubeShift/CircuitSignalInk");
            Require(ink != null && ink.shader != null && ink.shader.name == "CubeShift/CircuitSignalInk",
                "Shared circuit ink did not resolve to its intended shader.");
            Require(!ShaderUtil.ShaderHasError(ink.shader),
                "Circuit signal shader failed import. Inspect the platform shader messages.");
            Debug.Log("[Circuit QA] Shared material and URP shader imported without reported shader errors.");
        }

        /// <summary>Optional real Play Mode inspection in any circuit-bearing campaign stage.
        /// May be invoked with an active cue; the check neither moves the cube nor modifies preferences.</summary>
        [MenuItem("Tools/Cube Shift/QA/Inspect live circuit pool")]
        public static void InspectLive()
        {
            Require(Application.isPlaying, "Inspect a settled campaign scene in Play Mode.");
            ValidateImported();
            var manager = LevelManager.Instance;
            Require(manager != null && manager.ActiveLevel != null, "No live campaign board.");
            var level = manager.ActiveLevel;
            int edges = 0;
            foreach (LevelTileEntry source in level.Tiles)
            {
                bool isButton = source.TileType == LevelTileType.YellowButton;
                if (!isButton && source.TileType != LevelTileType.PressurePlate) continue;
                foreach (LevelTileEntry target in level.Tiles)
                {
                    if (!string.IsNullOrWhiteSpace(source.LinkId) && source.LinkId == target.LinkId &&
                        target.TileType == (isButton ? LevelTileType.YellowDoor : LevelTileType.ToggleBridge))
                        edges++;
                }
            }
            var view = UnityEngine.Object.FindAnyObjectByType<CircuitFeedbackView>();
            Require(view != null, "Scene-local circuit view is missing.");
            var lines = view.GetComponentsInChildren<LineRenderer>(true);
            var shared = Resources.Load<Material>("CubeShift/CircuitSignalInk");
            int expectedLines = shared.shader.isSupported ? edges * 2 : 0;
            Require(lines.Length == expectedLines, $"Expected {expectedLines} pooled travel/marker lines, saw {lines.Length}.");
            foreach (var line in lines)
            {
                Require(line.sharedMaterial == shared && line.useWorldSpace && line.widthMultiplier > 0f,
                    "Circuit renderer is not a thin world-space line with shared ink.");
            }
            Require(view.GetComponentsInChildren<Collider>(true).Length == 0,
                "Circuit presentation owns a collider; never expose it as playable geometry.");
            if (edges > 0)
            {
                var casters = view.GetComponentsInChildren<GraphicRaycaster>(true);
                Require(casters.Length == 1 && !casters[0].enabled, "Circuit card can intercept input.");
                foreach (var text in view.GetComponentsInChildren<TMP_Text>(true))
                    Require(!text.raycastTarget, "Circuit label can intercept input.");
            }
            Debug.Log($"[Circuit QA] {level.LevelName}: {edges} authored circuit edges, {lines.Length} reusable lines, no colliders or click interception.");
        }

        private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    }
}
