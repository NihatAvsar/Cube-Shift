using System.Collections.Generic;
using CubeShift.Core;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

namespace CubeShift.LevelDesign
{
    /// <summary>Builds a LevelData asset below a dedicated generated root.</summary>
    public sealed class LevelBuilder : MonoBehaviour
    {
        [Header("Level")]
        [SerializeField] private LevelData levelData;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private LevelManager levelManager;

        [Header("Tile Prefabs")]
        [SerializeField] private GameObject normalTilePrefab;
        [SerializeField] private GameObject startTilePrefab;
        [SerializeField] private GameObject goalTilePrefab;
        [SerializeField] private GameObject redBreakableTilePrefab;
        [SerializeField] private GameObject breakableExitTilePrefab;
        [SerializeField] private GameObject yellowButtonTilePrefab;
        [SerializeField] private GameObject yellowDoorTilePrefab;
        [SerializeField] private GameObject greenJumpTilePrefab;
        [SerializeField] private GameObject jumpLandingTilePrefab;
        [SerializeField] private GameObject iceSlide1Prefab;
        [SerializeField] private GameObject iceSlide2Prefab;
        [SerializeField] private GameObject iceSlide3Prefab;
        [SerializeField] private GameObject iceLandingPrefab;
        [SerializeField] private GameObject pressurePlatePrefab;
        [SerializeField] private GameObject toggleBridgePrefab;
        [SerializeField] private GameObject oneTimeTilePrefab;
        [SerializeField] private GameObject turntablePrefab;

        private const string GeneratedRootName = "GeneratedTiles";
        private BoardSymbols symbols;
        private MaterialPropertyBlock faceTint;

        public LevelData LevelData => levelData;
        // The scene entry calls this after instantiating its shared rig but before Start.
        public void BindCampaignLevel(LevelData data) { levelData = data; }

        private void Start()
        {
            if (levelData != null) BuildLevel();
        }

        private void OnDestroy() { symbols?.Dispose(); }

        [ContextMenu("Build Level")]
        public void BuildLevel()
        {
            if (!ValidateReferences())
            {
                return;
            }

            ClearLevel();
            if (levelManager == null) levelManager = LevelManager.Instance != null ? LevelManager.Instance : FindAnyObjectByType<LevelManager>();
            Transform generatedRoot = new GameObject(GeneratedRootName).transform;
            generatedRoot.SetParent(transform, false);
            var tileIndex = new List<TileBase>(levelData.Tiles.Count);
            if (Application.isPlaying) symbols = new BoardSymbols();

            var circuits = new LevelCircuitBinder();

            foreach (LevelTileEntry entry in levelData.Tiles)
            {
                if (entry.TileType == LevelTileType.Empty) continue;
                GameObject prefab = GetPrefab(entry.TileType);
                if (prefab == null)
                {
                    Debug.LogError($"No prefab assigned for {entry.TileType}.", this);
                    continue;
                }

                Vector3 position = transform.position + new Vector3(
                    entry.Coordinate.x * levelData.TileSize,
                    entry.HeightLevel * levelData.TileSize - 0.1f,
                    entry.Coordinate.y * levelData.TileSize);
                GameObject tile = Instantiate(prefab, position, Quaternion.identity, generatedRoot);
                tile.name = BuildTileName(entry);
                Vector3 size = tile.transform.localScale;
                tile.transform.localScale = new Vector3(size.x * levelData.TileSize, size.y, size.z * levelData.TileSize);
                TileBase component = tile.GetComponent<TileBase>();
                component.ConfigureGrid(entry.Coordinate, entry.HeightLevel);
                tileIndex.Add(component);
                CreateHeightSupport(tile, entry);

                circuits.Register(component, entry);
                if (component is ButtonTile || component is PressurePlateTile || component is DoorTile)
                    ApplyRequiredFaceTint(tile, entry.RequiredFace);
                symbols?.MarkTile(tile, entry);
            }

            PlayerCubeController controller = playerTransform.GetComponent<PlayerCubeController>();
            CircuitFeedbackView feedback = null;
            if (Application.isPlaying && controller != null && levelManager != null)
            {
                var signals = new GameObject("Circuit feedback");
                signals.transform.SetParent(generatedRoot, false);
                feedback = signals.AddComponent<CircuitFeedbackView>();
                feedback.Initialize(controller, levelManager, levelData.TileSize);
            }
            circuits.Connect(message => Debug.LogError(message, this), feedback);

            if (levelManager != null)
            {
                levelManager.ConfigureLevel(levelData);
            }
            if (controller != null) controller.BindBoard(tileIndex, levelData.TileSize, transform.position);
            ResetPlayer();
            if (controller != null)
            {
                symbols?.MarkCube(playerTransform, controller.FaceTracker, controller.CubeSize);
                CampaignContactShade.Bind(generatedRoot,controller,tileIndex,levelData.TileSize,transform.position);
            }
        }

        private void CreateHeightSupport(GameObject tile, LevelTileEntry entry)
        {
            if (entry.HeightLevel <= 0 || tile == null || entry.TileType == LevelTileType.RedBreakable ||
                entry.TileType == LevelTileType.OneTime || entry.TileType == LevelTileType.ToggleBridge)
            {
                return;
            }

            Renderer tileRenderer = tile.GetComponentInChildren<Renderer>();
            GameObject support = GameObject.CreatePrimitive(PrimitiveType.Cube);
            support.name = $"HeightSupport_h{entry.HeightLevel}";
            support.transform.SetParent(tile.transform.parent, false);
            support.transform.position = transform.position + new Vector3(
                entry.Coordinate.x * levelData.TileSize,
                entry.HeightLevel * levelData.TileSize * 0.5f - 0.2f,
                entry.Coordinate.y * levelData.TileSize);
            support.transform.localScale = new Vector3(
                levelData.TileSize * 0.9f,
                entry.HeightLevel * levelData.TileSize,
                levelData.TileSize * 0.9f);

            Collider supportCollider = support.GetComponent<Collider>();
            if (supportCollider != null)
            {
                supportCollider.enabled = false;
                DestroyImmediateSafe(supportCollider);
            }

            Renderer supportRenderer = support.GetComponent<Renderer>();
            if (supportRenderer != null && tileRenderer != null)
            {
                supportRenderer.sharedMaterial = tileRenderer.sharedMaterial;
            }
        }

        private static void DestroyImmediateSafe(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }

        [ContextMenu("Clear Level")]
        public void ClearLevel()
        {
            if (Application.isPlaying && playerTransform != null)
                playerTransform.GetComponent<PlayerCubeController>()?.SuspendBoard();
            symbols?.Dispose();
            symbols = null;
            Transform existing = transform.Find(GeneratedRootName);
            if (existing == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                // Destroy is deferred. Never query or render stale colliders/meshes during a rebuild.
                existing.name = "RetiringTiles";
                existing.gameObject.SetActive(false);
                Destroy(existing.gameObject);
            }
            else
            {
                DestroyImmediate(existing.gameObject);
            }
        }

        [ContextMenu("Rebuild Level")]
        public void RebuildLevel()
        {
            BuildLevel();
        }

        private void ResetPlayer()
        {
            if (playerTransform == null)
            {
                return;
            }

            PlayerCubeController controller = playerTransform.GetComponent<PlayerCubeController>();
            float halfCube = controller != null ? controller.CubeSize * .5f : .5f;
            Vector3 spawn = transform.position + new Vector3(
                levelData.StartPosition.x * levelData.TileSize,
                GetStartHeight() * levelData.TileSize + halfCube,
                levelData.StartPosition.y * levelData.TileSize);
            if (controller != null)
            {
                controller.ResetForLevel(spawn);
            }
            else
            {
                playerTransform.SetPositionAndRotation(spawn, Quaternion.identity);
            }
        }

        private int GetStartHeight()
        {
            foreach (LevelTileEntry entry in levelData.Tiles)
            {
                if (entry.Coordinate == levelData.StartPosition)
                {
                    return entry.HeightLevel;
                }
            }

            return 0;
        }

        private bool ValidateReferences()
        {
            if (levelData == null)
            {
                Debug.LogError("LevelBuilder requires LevelData.", this);
                return false;
            }

            if (playerTransform == null)
            {
                Debug.LogError("LevelBuilder requires a Player Transform.", this);
                return false;
            }
            if (levelData.Tiles == null)
            {
                Debug.LogError($"{levelData.name} has no tile list.", this);
                return false;
            }
            var occupied = new HashSet<Vector2Int>();
            var knownPrefabs = new HashSet<LevelTileType>();
            bool anyGoal = false;
            foreach (LevelTileEntry cell in levelData.Tiles)
            {
                if (cell == null) { Debug.LogError($"Null cell in {levelData.name}.", this); return false; }
                if (cell.TileType == LevelTileType.Empty) continue;
                if (!occupied.Add(cell.Coordinate))
                {
                    Debug.LogError($"Duplicate cell {cell.Coordinate} in {levelData.name}.", this);
                    return false;
                }
                if (knownPrefabs.Add(cell.TileType))
                {
                    GameObject prefab = GetPrefab(cell.TileType);
                    if (prefab == null || prefab.GetComponent<TileBase>() == null)
                    {
                        Debug.LogError($"Missing usable prefab for {cell.TileType} in {levelData.name}.", this);
                        return false;
                    }
                }
                anyGoal |= cell.TileType == LevelTileType.Goal;
            }
            if (!anyGoal || !occupied.Contains(levelData.StartPosition))
            {
                Debug.LogError($"{levelData.name} needs a floor under its start and at least one goal.", this);
                return false;
            }
            return true;
        }

        private GameObject GetPrefab(LevelTileType type)
        {
            GameObject prefab = type switch
            {
                LevelTileType.Normal => normalTilePrefab,
                LevelTileType.Start => startTilePrefab,
                LevelTileType.Goal => goalTilePrefab,
                LevelTileType.RedBreakable => redBreakableTilePrefab,
                LevelTileType.BreakableExit => breakableExitTilePrefab,
                LevelTileType.YellowButton => yellowButtonTilePrefab,
                LevelTileType.YellowDoor => yellowDoorTilePrefab,
                LevelTileType.GreenJumpUp => greenJumpTilePrefab,
                LevelTileType.JumpLanding => jumpLandingTilePrefab,
                LevelTileType.IceDownStart => iceSlide1Prefab,
                LevelTileType.IceMiddle => iceSlide2Prefab != null ? iceSlide2Prefab : iceSlide3Prefab,
                LevelTileType.IceLanding => iceLandingPrefab,
                LevelTileType.PressurePlate => pressurePlatePrefab,
                LevelTileType.ToggleBridge => toggleBridgePrefab,
                LevelTileType.OneTime => oneTimeTilePrefab,
                LevelTileType.Turntable => turntablePrefab,
                _ => null
            };

#if UNITY_EDITOR
            if (prefab == null)
            {
                prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(GetDefaultPrefabPath(type));
            }
#endif

            return prefab;
        }

#if UNITY_EDITOR
        private static string GetDefaultPrefabPath(LevelTileType type)
        {
            return type switch
            {
                LevelTileType.PressurePlate => "Assets/Prefabs/Tiles/PressurePlateTile.prefab",
                LevelTileType.ToggleBridge => "Assets/Prefabs/Tiles/ToggleBridgeTile.prefab",
                LevelTileType.OneTime => "Assets/Prefabs/Tiles/OneTimeTile.prefab",
                LevelTileType.Turntable => "Assets/Prefabs/Tiles/TurntableTile.prefab",
                _ => string.Empty
            };
        }
#endif

        private void ApplyRequiredFaceTint(GameObject tile, RequiredCubeFace requiredFace)
        {
            if (tile == null || requiredFace == RequiredCubeFace.Any)
            {
                return;
            }

            Color color = BoardSymbols.FaceTint(requiredFace);
            Renderer[] renderers = tile.GetComponentsInChildren<Renderer>();
            foreach (Renderer tileRenderer in renderers)
            {
                if (tileRenderer == null)
                {
                    continue;
                }

#if UNITY_EDITOR
                Material material = !Application.isPlaying ? UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(FaceMaterialPath(requiredFace)) : null;
                if (material != null)
                {
                    tileRenderer.sharedMaterial = material;
                    continue;
                }
#endif
                faceTint ??= new MaterialPropertyBlock();
                tileRenderer.GetPropertyBlock(faceTint);
                faceTint.SetColor("_BaseColor", color);
                faceTint.SetColor("_Color", color);
                tileRenderer.SetPropertyBlock(faceTint);
            }
        }

        private static string FaceMaterialPath(RequiredCubeFace face)
        {
            return face switch
            {
                RequiredCubeFace.White => "Assets/Materials/Player/Face_White.mat",
                RequiredCubeFace.Blue => "Assets/Materials/Player/Face_Blue.mat",
                RequiredCubeFace.Red => "Assets/Materials/Player/Face_Red.mat",
                RequiredCubeFace.Yellow => "Assets/Materials/Player/Face_Yellow.mat",
                RequiredCubeFace.Green => "Assets/Materials/Player/Face_Green.mat",
                RequiredCubeFace.Purple => "Assets/Materials/Player/Face_Purple.mat",
                _ => string.Empty
            };
        }

        private static string BuildTileName(LevelTileEntry entry)
        {
            string link = string.IsNullOrWhiteSpace(entry.LinkId) ? "" : $"_{entry.LinkId}";
            return $"Tile_{entry.TileType}{link}_{entry.Coordinate.x}_{entry.Coordinate.y}_h{entry.HeightLevel}";
        }

    }
}
