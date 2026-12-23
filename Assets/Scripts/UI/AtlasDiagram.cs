using System.Collections.Generic;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;
using UnityEngine.UI;

namespace CubeShift.UI
{
    /// <summary>Printed circuit artwork and route thumbnails rendered as one UGUI mesh, with no textures or network resources.</summary>
    public sealed class AtlasDiagram : MaskableGraphic
    {
        public enum View { PaperGrid, Seal, Route }
        private View view;
        private LevelData level;
        private Color accent;
        private Vector2Int? player, prior;
        private bool savedRoute;
        private int variant;
        private HashSet<Vector2Int> missing,blocked;
        public static AtlasDiagram Create(Transform p, View mode, float x, float y, float w, float h, int chapter, LevelData data = null)
        {
            var r = InterfaceKit.Place(InterfaceKit.Node(p, mode.ToString()), x, y, w, h);
            var graphic = r.gameObject.AddComponent<AtlasDiagram>();
            graphic.Set(mode, chapter, data);
            return graphic;
        }
        public void Set(View mode, int chapter, LevelData data, Vector2Int? playerPosition = null)
        {
            view = mode; variant = Mathf.Clamp(chapter, 0, 4); level = data;
            missing?.Clear();blocked?.Clear();
            accent = CampaignTheme.AccentForChapter(chapter); player = playerPosition;
            prior=null;savedRoute=false;
            raycastTarget = false; SetVerticesDirty();
        }

        /// <summary>A read-only authored map, marking two settled boundaries from a player's own saved finish.</summary>
        public void SetSavedBoundaries(int chapter,LevelData data,Vector2Int position,Vector2Int? previous)
        {
            Set(View.Route,chapter,data,position);prior=previous;savedRoute=true;SetVerticesDirty();
        }

        /// <summary>Only the paused route notebook receives a live snapshot. The main atlas remains an authored blueprint.</summary>
        public void CaptureFloorState(PlayerCubeController subject)
        {
            if(subject==null || level==null || view!=View.Route || savedRoute)return;
            missing??=new HashSet<Vector2Int>();blocked??=new HashSet<Vector2Int>();
            missing.Clear();blocked.Clear();
            foreach(var tile in FindObjectsByType<TileBase>(FindObjectsInactive.Exclude))
            {
                if(tile.gameObject.scene!=subject.gameObject.scene)continue;
                if(!tile.ProvidesFloor)missing.Add(tile.GridPosition);
                else if((tile is DoorTile door && !door.IsOpen) || (tile is ToggleBridgeTile bridge && !bridge.IsActive))
                    blocked.Add(tile.GridPosition);
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            if (r.width < 2 || r.height < 2) return;
            if (view == View.PaperGrid) DrawField(vh, r);
            else if (view == View.Seal) DrawSeal(vh, r);
            else DrawRoute(vh, r);
        }
        private static void Polygon(VertexHelper v, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int i = v.currentVertCount;
            v.AddVert(a, color, Vector2.zero); v.AddVert(b, color, Vector2.zero);
            v.AddVert(c, color, Vector2.zero); v.AddVert(d, color, Vector2.zero);
            v.AddTriangle(i, i + 1, i + 2); v.AddTriangle(i, i + 2, i + 3);
        }
        private static void Box(VertexHelper v, Vector2 p, float w, float h, Color c)
        {
            Vector2 a = p - new Vector2(w, h) * .5f;
            Polygon(v, a, a + Vector2.up*h, a + new Vector2(w,h), a + Vector2.right*w, c);
        }
        private static void Stroke(VertexHelper v, Vector2 a, Vector2 b, float weight, Color c)
        {
            Vector2 t = b - a;
            if (t.sqrMagnitude < .00001f) return;
            Vector2 n = new Vector2(-t.y, t.x).normalized * weight * .5f;
            Polygon(v, a+n, b+n, b-n, a-n, c);
        }
        private static void Diamond(VertexHelper v, Vector2 at, float rad, Color c)
        {
            Polygon(v, at + Vector2.up*rad, at + Vector2.right*rad, at + Vector2.down*rad, at + Vector2.left*rad, c);
        }
        private void DrawField(VertexHelper v, Rect r)
        {
            float step = Mathf.Max(28, Mathf.Max(r.width, r.height) / 54f);
            Color faint = Color.Lerp(CampaignTheme.Night, accent, .085f);
            for (float x = r.center.x % step + r.xMin; x < r.xMax; x += step)
                Stroke(v, new Vector2(x,r.yMin), new Vector2(x,r.yMax), .7f, faint);
            for (float y = r.center.y % step + r.yMin; y < r.yMax; y += step)
                Stroke(v, new Vector2(r.xMin,y), new Vector2(r.xMax,y), .7f, faint);
        }
        private void DrawSeal(VertexHelper v, Rect r)
        {
            Vector2 center = r.center;
            float s = Mathf.Min(r.width, r.height) * .49f;
            if (s <= 1f) return;
            Vector2 P(float x, float y) => center + new Vector2(x,y)*s;
            Color quiet = Color.Lerp(CampaignTheme.Panel, accent, .28f);
            Color top = Color.Lerp(accent, Color.white, .14f);
            Color left = Color.Lerp(CampaignTheme.Inset, accent, .47f);
            Color right = Color.Lerp(CampaignTheme.Inset, accent, .23f);
            // Registration ticks, three folded faces and chapter-specific notches.
            for (int i = -2; i <= 2; i++)
            {
                float t = i * .29f;
                Stroke(v,P(-.96f,t),P(-.89f,t),s*.013f,quiet);
                Stroke(v,P(.89f,t),P(.96f,t),s*.013f,quiet);
            }
            Polygon(v,P(0,.91f),P(.68f,.50f),P(0,.09f),P(-.68f,.50f),top);
            Polygon(v,P(-.68f,.45f),P(-.025f,.06f),P(-.025f,-.72f),P(-.68f,-.33f),left);
            Polygon(v,P(.025f,.06f),P(.68f,.45f),P(.68f,-.33f),P(.025f,-.72f),right);
            for (int i=0; i<=variant; i++)
            {
                float t = i*.10f;
                Stroke(v,P(-.49f+t,.43f+t*.6f),P(-.29f+t,.31f+t*.6f),s*.025f,CampaignTheme.Ink);
            }
            Stroke(v,P(.15f,-.39f),P(.50f,-.18f),s*.018f,accent);
            Stroke(v,P(.15f,-.48f),P(.37f,-.35f),s*.018f,accent);
            Stroke(v,P(-.68f,-.51f),P(0,-.92f),s*.016f,quiet);
            Stroke(v,P(0,-.92f),P(.68f,-.51f),s*.016f,quiet);
        }

        private void DrawRoute(VertexHelper v, Rect r)
        {
            if (level == null || level.Tiles == null || level.Tiles.Count == 0) { DrawSeal(v,r); return; }
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var e in level.Tiles)
            {
                if (e == null || e.TileType == LevelTileType.Empty) continue;
                minX = Mathf.Min(minX, e.Coordinate.x); maxX = Mathf.Max(maxX, e.Coordinate.x);
                minY = Mathf.Min(minY, e.Coordinate.y); maxY = Mathf.Max(maxY, e.Coordinate.y);
            }
            if (minX > maxX) return;
            float step = Mathf.Min((r.width-8f)/(maxX-minX+1), (r.height-8f)/(maxY-minY+1));
            if (step <= 0) return;
            Vector2 middle = new Vector2((minX+maxX)*.5f,(minY+maxY)*.5f);
            Vector2 Cell(Vector2Int pos) => r.center + ((Vector2)pos-middle)*step;
            foreach (var e in level.Tiles)
            {
                if (e == null || e.TileType == LevelTileType.Empty) continue;
                Vector2 at = Cell(e.Coordinate);
                bool baseTile = e.TileType == LevelTileType.Start || e.TileType == LevelTileType.Normal;
                Color ink = baseTile ? Color.Lerp(CampaignTheme.Stroke, CampaignTheme.Secondary, .35f+Mathf.Min(.28f,.07f*e.HeightLevel))
                    : Color.Lerp(CampaignTheme.Stroke, accent, .72f);
                if(missing!=null && missing.Contains(e.Coordinate))
                {
                    float d=step*.25f;
                    Stroke(v,at+new Vector2(-d,-d),at+new Vector2(d,d),step*.11f,CampaignTheme.Secondary);
                    Stroke(v,at+new Vector2(-d,d),at+new Vector2(d,-d),step*.11f,CampaignTheme.Secondary);
                    continue;
                }
                if(blocked!=null && blocked.Contains(e.Coordinate))
                {
                    for(int bar=-1;bar<=1;bar++) Box(v,at+Vector2.right*(bar*step*.25f),step*.12f,step*.75f,accent);
                    continue;
                }
                Box(v,at,step*.86f,step*.86f,ink);
                switch (e.TileType)
                {
                    case LevelTileType.Start:
                        Box(v,at,step*.77f,step*.77f,CampaignTheme.Paper);
                        Box(v,at,step*.45f,step*.45f,CampaignTheme.Inset);
                        break;
                    case LevelTileType.Goal:
                        Box(v,at,step*.98f,step*.98f,CampaignTheme.Inset);
                        Diamond(v,at,step*.59f,accent); Diamond(v,at,step*.25f,CampaignTheme.Ink); break;
                    case LevelTileType.GreenJumpUp:
                        Stroke(v,at+new Vector2(-.27f,-.10f)*step,at+new Vector2(0,.15f)*step,step*.13f,CampaignTheme.Ink);
                        Stroke(v,at+new Vector2(0,.15f)*step,at+new Vector2(.27f,-.10f)*step,step*.13f,CampaignTheme.Ink);break;
                    case LevelTileType.IceDownStart:
                    case LevelTileType.IceMiddle:
                        for(int k=-1;k<=1;k+=2) Stroke(v,at+new Vector2(-.24f,k*.13f-.08f)*step,at+new Vector2(.24f,k*.13f+.08f)*step,step*.1f,CampaignTheme.Ink);
                        break;
                    case LevelTileType.Turntable:
                        // Same clockwise hook as on the authored board, distinct from the switch diamond.
                        Stroke(v,at+new Vector2(-.24f,-.12f)*step,at+new Vector2(-.24f,.19f)*step,step*.12f,CampaignTheme.Ink);
                        Stroke(v,at+new Vector2(-.24f,.19f)*step,at+new Vector2(.19f,.19f)*step,step*.12f,CampaignTheme.Ink);
                        Stroke(v,at+new Vector2(.19f,.19f)*step,at+new Vector2(.19f,-.13f)*step,step*.12f,CampaignTheme.Ink);
                        Diamond(v,at+new Vector2(.19f,-.2f)*step,step*.1f,CampaignTheme.Ink);break;
                    case LevelTileType.PressurePlate:
                    case LevelTileType.YellowButton:
                        Diamond(v,at,step*.29f,CampaignTheme.Ink); break;
                    case LevelTileType.YellowDoor:
                    case LevelTileType.ToggleBridge:
                        Box(v,at,step*.63f,step*.15f,CampaignTheme.Ink); break;
                    case LevelTileType.OneTime:
                    case LevelTileType.RedBreakable:
                        Stroke(v,at+new Vector2(-.22f,-.2f)*step,at+new Vector2(.22f,.2f)*step,step*.12f,CampaignTheme.Ink);break;
                }
            }
            if(savedRoute && prior.HasValue && player.HasValue && prior.Value!=player.Value)
            {
                Vector2 a=Cell(prior.Value), b=Cell(player.Value), delta=b-a;
                // Dotted link represents the two *settled* positions, not simulated historical obstacle state.
                float dist=delta.magnitude;Vector2 unit=delta.normalized;
                float offset=step*.43f;
                for(float t=offset;t<dist-offset;t+=step*.24f)
                    Stroke(v,a+unit*t,a+unit*Mathf.Min(t+step*.115f,dist-offset),Mathf.Max(.6f,step*.075f),CampaignTheme.Paper);
                float ring=step*.81f;
                Box(v,a,ring,ring,CampaignTheme.Ink);Box(v,a,ring*.80f,ring*.80f,CampaignTheme.Paper);
                Box(v,a,ring*.54f,ring*.54f,CampaignTheme.Inset);
            }
            if (player.HasValue)
            {
                Vector2 at = Cell(player.Value);
                Box(v,at,step*.83f,step*.83f,CampaignTheme.Ink);
                Box(v,at,step*.47f,step*.47f,CampaignTheme.Paper);
            }
        }
    }
}
