using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using CubeShift.UI;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CubeShift.EditorTools
{
    /// <summary>Real Unity import/serialized-wiring smoke check. Does not open or save scenes.</summary>
    public static class CampaignReleaseChecks
    {
        [MenuItem("Tools/Cube Shift/Campaign/Validate imported release")]
        public static void Check()
        {
            Assert(Application.unityVersion=="6000.4.9f1","Native release validation requires the repository-pinned Unity 6000.4.9f1, not "+Application.unityVersion);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert(scenes.Length == CampaignRules.LevelCount + 1 && scenes[0] == "Assets/Scenes/MainMenu.unity",
                "Expected one menu followed by exactly 50 campaign scenes.");
            const string rigPath = "Assets/Prefabs/CampaignRig.prefab";
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(rigPath);
            Assert(rig != null && rig.GetComponentInChildren<LevelBuilder>(true) != null &&
                rig.GetComponentInChildren<PlayerCubeController>(true) != null &&
                rig.GetComponentInChildren<LevelManager>(true) != null &&
                rig.GetComponentInChildren<Camera>(true) != null, "Rig is missing an essential reference.");
            InspectRig(rig);
            var titleSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var layouts = new HashSet<LevelData>();
            for (int n = 1; n <= CampaignRules.LevelCount; ++n)
            {
                string id = $"Level_{n:00}";
                string scene = $"Assets/Scenes/{id}.unity", path = $"Assets/Levels/{id}.asset";
                Assert(scenes[n] == scene && AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) != null,
                    $"{id}: missing or out-of-order release scene.");
                var data = AssetDatabase.LoadAssetAtPath<LevelData>(path);
                Assert(data != null && layouts.Add(data) && data.LevelName == id && data.ParMoves > 0 &&
                    !string.IsNullOrWhiteSpace(data.PlayerHint) && titleSet.Add(data.DisplayName),
                    $"{id}: missing data, par, hint or unique title.");
                Assert(CampaignAtlas.Level(n)==data,$"{id}: the visible menu resolves a different board.");
                var dependencies = AssetDatabase.GetDependencies(scene, false);
                Assert(dependencies.Contains(path) && dependencies.Contains(rigPath),
                    $"{id}: references a stale level asset or missing rig.");
                Assert(data.Tiles.Count(t => t.TileType == LevelTileType.Start) == 1 &&
                    data.Tiles.Count(t => t.TileType == LevelTileType.Goal) == 1 &&
                    data.Tiles.Select(t => t.Coordinate).Distinct().Count() == data.Tiles.Count,
                    $"{id}: duplicate coordinates or invalid start/goal count.");
            }
            CircuitFeedbackChecks.ValidateImported();
            var contact=Resources.Load<Material>("CubeShift/FloorContact");
            Assert(contact!=null && contact.shader!=null && contact.shader.name=="CubeShift/FloorContact" &&
                !ShaderUtil.ShaderHasError(contact.shader),"The clipped contact-shade material or URP shader failed import.");
            Debug.Log("[CUBE RELEASE] PASS: 50 imported boards and entry scenes; rig, pars, hints, starts/goals and direct dependencies verified.");
        }

        private static void InspectRig(GameObject rig)
        {
            var builder=rig.GetComponentInChildren<LevelBuilder>(true);
            var camera=rig.GetComponentsInChildren<Camera>(true);
            var ears=rig.GetComponentsInChildren<AudioListener>(true);
            var events=rig.GetComponentsInChildren<EventSystem>(true);
            Assert(rig.activeSelf && camera.Length==1 && camera[0].enabled && camera[0].orthographic &&
                ears.Length==1 && ears[0].enabled && events.Length==1 && events[0].enabled,"Rig needs one active orthographic view, listener and event system.");
            var play=camera[0];
            bool PathIsActive(Transform item)
            {
                while (item!=null) { if (!item.gameObject.activeSelf) return false; item=item.parent; }
                return true;
            }
            Assert(PathIsActive(play.transform) && play.CompareTag("MainCamera") && play.targetTexture==null &&
                play.targetDisplay==0 && play.rect==new Rect(0,0,1,1) && (play.cullingMask&9)==9 &&
                play.nearClipPlane>0 && play.farClipPlane>play.nearClipPlane &&
                ears[0].gameObject==play.gameObject && PathIsActive(events[0].transform),
                "The imported play camera, audio listener or EventSystem is disabled, hidden or drawing to another output.");
#if ENABLE_INPUT_SYSTEM
            var ui=events[0].GetComponent<InputSystemUIInputModule>();
            Assert(ui!=null && ui.enabled && ui.actionsAsset!=null && ui.point?.action!=null &&
                ui.move?.action!=null && ui.submit?.action!=null && ui.cancel?.action!=null &&
                ui.leftClick?.action!=null,"Imported Input System references do not bind pointer, navigation and confirmation.");
#endif
            var used=new HashSet<GameObject>{rig};
            foreach(var field in new[]{"normalTilePrefab","startTilePrefab","goalTilePrefab","redBreakableTilePrefab","breakableExitTilePrefab",
                "yellowButtonTilePrefab","yellowDoorTilePrefab","greenJumpTilePrefab","jumpLandingTilePrefab","iceSlide1Prefab",
                "iceSlide2Prefab","iceSlide3Prefab","iceLandingPrefab","pressurePlatePrefab","toggleBridgePrefab","oneTimeTilePrefab","turntablePrefab"})
            {
                using var entry=new SerializedObject(builder);
                var tile=entry.FindProperty(field)?.objectReferenceValue as GameObject;
                Assert(tile!=null && tile.activeSelf && tile.GetComponent<TileBase>()!=null &&
                    tile.GetComponent<BoxCollider>()!=null && tile.GetComponent<MeshFilter>()?.sharedMesh!=null,
                    $"Imported tile slot {field} has a broken root, collider, script or visual mesh.");
                used.Add(tile);
            }
            foreach(var prefab in used)foreach(var child in prefab.GetComponentsInChildren<Transform>(true))
                Assert(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject)==0,
                       $"{prefab.name}/{child.name} contains a missing script after native import.");
        }

        // Run only after validation: Unity -batchmode -nographics -projectPath ... -executeMethod
        // CubeShift.EditorTools.CampaignReleaseChecks.BuildLinux -quit. Builds/ is ignored by git.
        public static void BuildLinux() => BuildDesktop(BuildTarget.StandaloneLinux64,"Builds/Linux/CubeShift");
        public static void BuildWindows() => BuildDesktop(BuildTarget.StandaloneWindows64,"Builds/Windows/CubeShift.exe");
        private static void BuildDesktop(BuildTarget target,string path)
        {
            Check();
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                throw new InvalidOperationException($"The {target} build module is not available in this editor.");
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = path,
                target = target,
                options = BuildOptions.None
            };
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Assert(report.summary.result == BuildResult.Succeeded, $"Build result: {report.summary.result}; {report.summary.totalErrors} errors.");
            Debug.Log($"[CUBE RELEASE] {target} player ready: {report.summary.outputPath}, {report.summary.totalSize} bytes.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException("[CUBE RELEASE] " + message);
        }
    }
}
