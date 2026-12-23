using System.Collections.Generic;
using CubeShift.LevelDesign;
using CubeShift.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubeShift.Core
{
    /// <summary>Builds a lightweight circuit-board edge treatment once, below the walkable
    /// surface. It has no colliders, changes no puzzle state and never updates per frame.</summary>
    public sealed class CampaignEnvironment : MonoBehaviour
    {
        [SerializeField] private Material trimMaterial;
        private readonly List<Mesh> ownedMeshes = new(2);
        private static readonly Vector2Int[] Neighbors = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        public void Present(LevelData level)
        {
            if (!level || trimMaterial == null) return;
            int stage = CampaignRules.SceneNumber(level.LevelName);
            int chapter = CampaignTheme.ChapterOf(stage);
            var look = AtlasLightPass.For(stage);
            Color accent = CampaignTheme.AccentForChapter(chapter);
            Color night = new Color32(look.Red, look.Green, look.Blue, 255);
            Camera camera = GetComponentInChildren<Camera>(true);
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = night;
            }
            // Ambient lighting is scene-scoped; don't recolor the puzzle's face semantics.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = look.Late ? new Color(.50f, .53f, .57f) : new Color(.48f, .51f, .56f);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(.23f,.25f,.3f),accent,.04f);
            RenderSettings.ambientGroundColor = new Color(.14f,.15f,.18f);

            var cells = new Dictionary<Vector2Int,LevelTileEntry>(level.Tiles.Count);
            int minX=int.MaxValue,maxX=int.MinValue,minZ=int.MaxValue,maxZ=int.MinValue;
            foreach (var tile in level.Tiles)
            {
                if(tile==null || tile.TileType==LevelTileType.Empty) continue;
                cells[tile.Coordinate] = tile;
                minX=Mathf.Min(minX,tile.Coordinate.x);maxX=Mathf.Max(maxX,tile.Coordinate.x);
                minZ=Mathf.Min(minZ,tile.Coordinate.y);maxZ=Mathf.Max(maxZ,tile.Coordinate.y);
            }
            if(cells.Count==0)return;
            var edges = new Quads(); var ticks = new Quads();
            float size = level.TileSize;
            foreach (var tile in level.Tiles)
            {
                // Never leave a false ledge visible after a bridge, fuse, door or red
                // tile disappears. Decoration does not mark holes as playable floor.
                if (tile==null||!Stable(tile.TileType)) continue;
                foreach (var offset in Neighbors)
                {
                    if (cells.TryGetValue(tile.Coordinate + offset, out var other) &&
                        Stable(other.TileType) && other.HeightLevel >= tile.HeightLevel) continue;
                    Vector3 outward = new Vector3(offset.x, 0, offset.y);
                    Vector3 middle = new Vector3(tile.Coordinate.x*size,tile.HeightLevel*size,tile.Coordinate.y*size);
                    Vector3 side = middle + outward*(.465f*size) - Vector3.up*.235f;
                    edges.Vertical(side, outward, size*.9f, .11f);
                    Vector3 outer = side + outward*(.006f*size) + Vector3.up*.016f;
                    Vector3 along = Vector3.Cross(Vector3.up,outward);
                    float wide = (.13f + .025f*chapter)*size;
                    ticks.Vertical(outer - along*(.29f*size),outward,wide,.023f);
                    if (chapter>=2) ticks.Vertical(outer + along*(.25f*size),outward,wide*.45f,.023f);
                }
            }
            var set=ChapterDiorama.Build(chapter,minX*size,maxX*size,minZ*size,maxZ*size,size);
            edges.Faces(set.Structure);ticks.Faces(set.Accent);
            Emit("Atlas relief and insulating edges", edges, Color.Lerp(night, new Color(.24f,.27f,.30f), .48f));
            Emit("Atlas relief accents and printed ticks", ticks, Color.Lerp(night, accent, look.Late ? .56f : .52f));
        }

        private static bool Stable(LevelTileType type) => type != LevelTileType.Empty && type != LevelTileType.RedBreakable &&
            type != LevelTileType.OneTime && type != LevelTileType.ToggleBridge && type != LevelTileType.YellowDoor;

        private void Emit(string label, Quads data, Color color)
        {
            if (data.Vertices.Count == 0) return;
            Mesh mesh = new Mesh { name = label };
            if (data.Vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(data.Vertices); mesh.SetNormals(data.Normals); mesh.SetTriangles(data.Indices,0);
            mesh.RecalculateBounds();
            // The finish never changes: release its CPU copy instead of pinning vertices.
            mesh.UploadMeshData(true);
            ownedMeshes.Add(mesh);
            GameObject piece = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            piece.transform.SetParent(transform,false);
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.GetComponent<MeshRenderer>(); renderer.sharedMaterial=trimMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            var block = new MaterialPropertyBlock(); block.SetColor("_BaseColor",color); block.SetColor("_Color",color);
            renderer.SetPropertyBlock(block);
        }

        private void OnDestroy() { foreach (var mesh in ownedMeshes) if (mesh) Destroy(mesh); }

        private sealed class Quads
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<int> Indices = new();
            public void Faces(List<ChapterDiorama.Face> faces)
            {
                Vector3 ToUnity(System.Numerics.Vector3 p)=>new(p.X,p.Y,p.Z);
                foreach (var f in faces)
                {
                    int i=Vertices.Count;var n=ToUnity(f.N);
                    Vertices.Add(ToUnity(f.A));Vertices.Add(ToUnity(f.B));Vertices.Add(ToUnity(f.C));
                    Normals.Add(n);Normals.Add(n);Normals.Add(n);
                    Indices.Add(i);Indices.Add(i+1);Indices.Add(i+2);
                }
            }
            public void Vertical(Vector3 center, Vector3 outward, float width, float height)
            {
                int i=Vertices.Count;
                Vector3 x=Vector3.Cross(Vector3.up,outward)*(width*.5f), y=Vector3.up*(height*.5f);
                Vertices.Add(center-x-y); Vertices.Add(center+x-y); Vertices.Add(center+x+y); Vertices.Add(center-x+y);
                Normals.Add(outward); Normals.Add(outward); Normals.Add(outward); Normals.Add(outward);
                Indices.Add(i); Indices.Add(i+1); Indices.Add(i+2); Indices.Add(i); Indices.Add(i+2); Indices.Add(i+3);
            }
        }
    }
}
