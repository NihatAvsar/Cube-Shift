using System.Collections.Generic;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.Rendering;

namespace CubeShift.LevelDesign
{
    /// <summary>
    /// Original, collider-free floor signage. Shapes remain readable with muted audio and in
    /// grayscale. All copies of a glyph on this board share one mesh and one ink material.
    /// </summary>
    internal sealed class BoardSymbols
    {
        private enum Symbol { Start, Goal, Locked, Crack, Button, Door, Jump, Ice, Plate, Bridge, BridgeSocket, Once, Turntable, Pip1, Pip2, Pip3, Pip4, Pip5, Pip6 }
        private readonly Dictionary<Symbol, Mesh> meshes = new();
        private readonly MaterialPropertyBlock paint = new MaterialPropertyBlock();
        private Material inkMaterial;
        private GameObject playerMarks;
        private Mesh tileFinish;

        private void FinishFloor(GameObject tile)
        {
            // Doors keep their authored moving wall; bridges swap only the actual deck. A
            // mesh supplied by an artist is never replaced. We do not touch a mesh collider.
            var bridge=tile.GetComponent<ToggleBridgeTile>();
            var root = bridge!=null ? bridge.SymbolParent : tile.transform;
            var surface=root!=null ? root.GetComponent<MeshFilter>() : null;
            if(surface==null || surface.sharedMesh==null || surface.sharedMesh.name!="Cube")return;
            if(tileFinish==null)
            {
                var faces=FloorSilhouette.Build();
                var verts=new List<Vector3>(faces.Count*3);var idx=new List<int>(faces.Count*3);
                var uvs=new List<Vector2>(faces.Count*3);
                void V(System.Numerics.Vector3 v,System.Numerics.Vector3 normal)
                {
                    idx.Add(verts.Count);verts.Add(new Vector3(v.X,v.Y,v.Z));
                    uvs.Add(normal.Y>=normal.X && normal.Y>=normal.Z ? new Vector2(v.X+.5f,v.Z+.5f)
                        : normal.X>=normal.Z ? new Vector2(v.Z+.5f,v.Y+.5f) : new Vector2(v.X+.5f,v.Y+.5f));
                }
                foreach(var face in faces)
                {
                    var n=System.Numerics.Vector3.Abs(System.Numerics.Vector3.Cross(face.B-face.A,face.C-face.A));
                    V(face.A,n);V(face.B,n);V(face.C,n);
                }
                tileFinish=new Mesh{name="Atlas / chamfered ceramic floor",hideFlags=HideFlags.DontSave};
                tileFinish.SetVertices(verts);tileFinish.SetUVs(0,uvs);tileFinish.SetTriangles(idx,0);tileFinish.RecalculateNormals();tileFinish.RecalculateTangents();tileFinish.RecalculateBounds();
            }
            surface.sharedMesh=tileFinish;
        }

        public void MarkTile(GameObject tile, LevelTileEntry entry)
        {
            FinishFloor(tile);
            Symbol? shape = entry.TileType switch
            {
                LevelTileType.Start => Symbol.Start, LevelTileType.Goal => Symbol.Goal,
                LevelTileType.RedBreakable => Symbol.Crack, LevelTileType.YellowButton => Symbol.Button,
                LevelTileType.YellowDoor => Symbol.Door, LevelTileType.GreenJumpUp => Symbol.Jump,
                LevelTileType.IceDownStart => Symbol.Ice, LevelTileType.IceMiddle => Symbol.Ice,
                LevelTileType.PressurePlate => Symbol.Plate, LevelTileType.ToggleBridge => Symbol.Bridge,
                LevelTileType.OneTime => Symbol.Once, LevelTileType.Turntable => Symbol.Turntable, _ => null
            };
            if (!shape.HasValue) return;
            Renderer source = tile.GetComponent<Renderer>();
            if (source == null) source = tile.GetComponentInChildren<Renderer>(true);
            if (source == null || !EnsureMaterial(source.sharedMaterial)) return;
            var bridge = tile.GetComponent<ToggleBridgeTile>();
            Transform parent = bridge != null ? bridge.SymbolParent : tile.transform;
            bool faceLock = (shape == Symbol.Button || shape == Symbol.Plate || shape == Symbol.Door) &&
                entry.RequiredFace != RequiredCubeFace.Any;
            Color foreground = TileSymbolInk.ForRenderer(source, paint, faceLock
                ? DefaultFaceColor((CubeFace)((int)entry.RequiredFace - 1)) : new Color(.4f, .4f, .4f));
            GameObject mark = Place(shape.Value, parent, new Vector3(0f, 0.522f, faceLock ? 0.115f : 0f),
                Quaternion.identity, faceLock ? 0.64f : 1f, foreground);
            if (bridge != null)
            {
                // Keep the four corners legible even when an inactive deck is retracted;
                // otherwise a blocked bridge can look identical to an unmarked hole.
                Place(Symbol.BridgeSocket, tile.transform, new Vector3(0f, .526f, 0f),
                    Quaternion.identity, 1f, new Color32(188, 224, 232, 255));
            }
            if (shape == Symbol.Goal)
            {
                GameObject lockMark = Place(Symbol.Locked, parent, new Vector3(0f, 0.525f, 0f),
                    Quaternion.identity, 1f, foreground);
                tile.GetComponent<GoalTile>()?.BindRuntimeMarkers(mark, lockMark);
            }
            GameObject pipMark = faceLock ? Place(Pips((CubeFace)((int)entry.RequiredFace - 1)), parent,
                new Vector3(0f, 0.524f, -0.21f), Quaternion.identity, 0.54f, foreground) : null;
            tile.GetComponent<ReversibleTile>()?.BindSymbols(mark.GetComponent<Renderer>(),
                pipMark != null ? pipMark.GetComponent<Renderer>() : null, foreground);
        }

        public void MarkCube(Transform cube, CubeFaceTracker faces, float size)
        {
            if (cube == null || faces == null) return;
            if (inkMaterial == null)
            {
                Renderer source = cube.GetComponentInChildren<Renderer>(true);
                if (source == null || !EnsureMaterial(source.sharedMaterial)) return;
            }
            Renderer[] panels = cube.GetComponentsInChildren<Renderer>(true);
            playerMarks = new GameObject("Face pips (1–6)");
            playerMarks.transform.SetParent(cube, false);
            // Front is +Z: it becomes the bottom after an Up roll.
            Face(Vector3.up, faces.CurrentTopFace, size, cube, panels);
            Face(Vector3.down, faces.CurrentBottomFace, size, cube, panels);
            Face(Vector3.forward, faces.CurrentFrontFace, size, cube, panels);
            Face(Vector3.back, faces.CurrentBackFace, size, cube, panels);
            Face(Vector3.left, faces.CurrentLeftFace, size, cube, panels);
            Face(Vector3.right, faces.CurrentRightFace, size, cube, panels);
        }

        private void Face(Vector3 normal, CubeFace face, float size, Transform cube, Renderer[] panels)
        {
            Renderer facePanel = null;
            float best = size * .25f;
            Vector3 worldNormal = cube.rotation * normal;
            foreach (Renderer panel in panels)
            {
                float projection = Vector3.Dot(worldNormal, panel.transform.position - cube.position);
                if (projection > best) { best = projection; facePanel = panel; }
            }
            Place(Pips(face), playerMarks.transform, normal * (size * 0.522f),
                Quaternion.FromToRotation(Vector3.up, normal), size, TileSymbolInk.ForRenderer(facePanel, paint, DefaultFaceColor(face)));
        }

        private static Symbol Pips(CubeFace face) => (Symbol)((int)Symbol.Pip1 + (int)face);
        internal static Color FaceTint(RequiredCubeFace face)
        {
            return face switch
            {
                RequiredCubeFace.White => Color.white,
                RequiredCubeFace.Blue => new Color(0.1f, 0.35f, 1f),
                RequiredCubeFace.Red => new Color(1f, 0.12f, 0.1f),
                RequiredCubeFace.Yellow => new Color(1f, 0.82f, 0.08f),
                RequiredCubeFace.Green => new Color(0.16f, 0.82f, 0.28f),
                RequiredCubeFace.Purple => new Color(0.55f, 0.2f, 0.95f),
                _ => Color.white
            };
        }

        private static Color DefaultFaceColor(CubeFace face) => face switch
        {
            CubeFace.Blue => new Color(.20f,.55f,1f), CubeFace.Purple => new Color(.66f,.35f,1f),
            CubeFace.Red => new Color(1f,.22f,.18f), CubeFace.Green => new Color(.20f,.95f,.35f),
            CubeFace.Yellow => new Color(1f,.86f,.18f), _ => Color.white
        };

        private bool EnsureMaterial(Material example)
        {
            if (inkMaterial != null) return true;
            if (example == null) return false;
            inkMaterial = new Material(example) { name = "Board symbol ink", hideFlags = HideFlags.DontSave };
            if (inkMaterial.HasProperty("_Metallic")) inkMaterial.SetFloat("_Metallic", 0f);
            if (inkMaterial.HasProperty("_Smoothness")) inkMaterial.SetFloat("_Smoothness", 0.15f);
            return true;
        }

        private GameObject Place(Symbol shape, Transform parent, Vector3 position, Quaternion rotation, float scale, Color color)
        {
            if (!meshes.TryGetValue(shape, out Mesh mesh)) { mesh = BuildMesh(shape); meshes.Add(shape, mesh); }
            var mark = new GameObject(shape.ToString() + " mark", typeof(MeshFilter), typeof(MeshRenderer));
            var tr = mark.transform;
            tr.SetParent(parent, false);
            tr.localPosition = position;
            tr.localRotation = rotation;
            tr.localScale = Vector3.one * scale;
            mark.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = mark.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = inkMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            TileSymbolInk.Paint(renderer, paint, color);
            return mark;
        }

        public void Dispose()
        {
            if (playerMarks != null) { playerMarks.SetActive(false); Object.Destroy(playerMarks); }
            foreach (Mesh mesh in meshes.Values) if (mesh != null) Object.Destroy(mesh);
            if (inkMaterial != null) Object.Destroy(inkMaterial);
            if (tileFinish!=null) Object.Destroy(tileFinish);
            meshes.Clear();
        }

        private static Mesh BuildMesh(Symbol shape)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            void Tri(Vector2 a, Vector2 b, Vector2 c)
            {
                int n = vertices.Count;
                vertices.Add(new Vector3(a.x, 0f, a.y)); vertices.Add(new Vector3(b.x, 0f, b.y)); vertices.Add(new Vector3(c.x, 0f, c.y));
                indices.Add(n);
                bool ccw = (b.x - a.x) * (c.y - a.y) > (b.y - a.y) * (c.x - a.x);
                indices.Add(n + (ccw ? 2 : 1)); indices.Add(n + (ccw ? 1 : 2));
            }
            void Stroke(float x1, float y1, float x2, float y2, float width = 0.052f)
            {
                var a = new Vector2(x1,y1); var b = new Vector2(x2,y2);
                Vector2 delta = (b-a).normalized;
                var n = new Vector2(-delta.y,delta.x) * (width * .5f);
                Tri(a-n,a+n,b+n); Tri(a-n,b+n,b-n);
            }
            void Ring(float x, float y, float r, int sides = 16, float width = .045f, float offset = 0f)
            {
                for(int i=0;i<sides;i++)
                {
                    float a=offset+i*2f*Mathf.PI/sides, b=offset+(i+1)*2f*Mathf.PI/sides;
                    Stroke(x+Mathf.Cos(a)*r,y+Mathf.Sin(a)*r,x+Mathf.Cos(b)*r,y+Mathf.Sin(b)*r,width);
                }
            }
            void Dot(float x,float y,float r)
            {
                var c = new Vector2(x,y);
                const int n=12;
                for(int i=0;i<n;i++) {
                    float a=i*2f*Mathf.PI/n,b=(i+1)*2f*Mathf.PI/n;
                    Tri(c,c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r,c+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*r);
                }
            }
            switch(shape)
            {
                case Symbol.Start:
                    Ring(0f,0f,.27f,4,.046f,Mathf.PI*.25f); Dot(0f,0f,.058f); break;
                case Symbol.Goal:
                    Ring(0f,0f,.34f,4,.067f); Ring(0f,0f,.19f,4,.040f); Dot(0f,0f,.048f); break;
                case Symbol.Locked:
                    Stroke(-.20f,-.22f,.20f,-.22f); Stroke(-.20f,.035f,.20f,.035f);
                    Stroke(-.20f,-.22f,-.20f,.035f); Stroke(.20f,-.22f,.20f,.035f);
                    Stroke(-.115f,.035f,-.115f,.19f); Stroke(-.115f,.19f,0f,.245f); Stroke(0f,.245f,.115f,.19f);
                    Stroke(.115f,.19f,.115f,.035f); Dot(0f,-.085f,.039f); break;
                case Symbol.Crack:
                    Stroke(-.20f,.31f,.04f,.12f,.074f); Stroke(.04f,.12f,-.08f,-.03f,.074f);
                    Stroke(-.08f,-.03f,.23f,-.28f,.074f); Stroke(-.07f,-.03f,-.28f,-.15f,.044f); break;
                case Symbol.Button:
                    Ring(0f,0f,.30f,4,.067f,Mathf.PI*.25f); Ring(0f,0f,.13f,4,.062f,Mathf.PI*.25f); break;
                case Symbol.Door:
                    Stroke(-.20f,-.25f,-.20f,.24f); Stroke(.20f,-.25f,.20f,.24f); Stroke(-.20f,.24f,.20f,.24f); break;
                case Symbol.Jump:
                    foreach(float offset in new[]{-.09f,.13f}) { Stroke(-.25f,offset-.10f,0f,offset+.10f,.075f); Stroke(0f,offset+.10f,.25f,offset-.10f,.075f); } break;
                case Symbol.Ice:
                    foreach(float a in new[]{0f,Mathf.PI/3f,-Mathf.PI/3f})
                        Stroke(-Mathf.Cos(a)*.29f,-Mathf.Sin(a)*.29f,Mathf.Cos(a)*.29f,Mathf.Sin(a)*.29f,.056f);
                    Ring(0f,0f,.12f,6,.043f); break;
                case Symbol.Plate:
                    Ring(0f,0f,.245f,16,.062f); Dot(0f,0f,.067f); break;
                case Symbol.Bridge:
                    Stroke(-.27f,-.24f,-.27f,.24f,.046f); Stroke(.27f,-.24f,.27f,.24f,.046f);
                    foreach(float y in new[]{-.15f,0f,.15f}) Stroke(-.27f,y,.27f,y,.053f); break;
                case Symbol.BridgeSocket:
                    foreach (float sx in new[]{-1f,1f}) foreach (float sz in new[]{-1f,1f})
                    {
                        Stroke(sx*.23f,sz*.35f,sx*.35f,sz*.35f,.034f);
                        Stroke(sx*.35f,sz*.35f,sx*.35f,sz*.23f,.034f);
                    }
                    break;
                case Symbol.Once:
                    Stroke(-.23f,.25f,.23f,.25f); Stroke(-.23f,-.24f,.23f,-.24f);
                    Stroke(-.18f,.23f,.16f,-.19f); Stroke(.18f,.23f,-.16f,-.19f); break;
                case Symbol.Turntable:
                    // Viewed from above (+Z toward the top of the board), the arrow is clockwise.
                    const int steps = 18;
                    for (int i = 0; i < steps; i++)
                    {
                        float a = (145f - 260f * i / steps) * Mathf.Deg2Rad;
                        float b = (145f - 260f * (i + 1) / steps) * Mathf.Deg2Rad;
                        Stroke(.245f * Mathf.Cos(a), .245f * Mathf.Sin(a), .245f * Mathf.Cos(b), .245f * Mathf.Sin(b), .061f);
                    }
                    float angle = -115f * Mathf.Deg2Rad;
                    var tip = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * .245f;
                    var tangent = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
                    var lateral = new Vector2(-tangent.y, tangent.x) * .085f;
                    Tri(tip + tangent * .095f, tip - tangent * .045f + lateral, tip - tangent * .045f - lateral);
                    Dot(0f, 0f, .043f);
                    break;
                default:
                    int number=(int)shape-(int)Symbol.Pip1+1; const float d=.192f, r=.068f;
                    if((number&1)!=0) Dot(0f,0f,r);
                    if(number>=2){Dot(-d,d,r);Dot(d,-d,r);}
                    if(number>=4){Dot(-d,-d,r);Dot(d,d,r);}
                    if(number==6){Dot(-d,0f,r);Dot(d,0f,r);}
                    break;
            }
            var mesh = new Mesh { name = "Sign: " + shape, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
