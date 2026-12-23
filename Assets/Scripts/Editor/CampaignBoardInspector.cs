using CubeShift.Core;
using CubeShift.LevelDesign;
using UnityEditor;
using UnityEngine;

namespace CubeShift.EditorTools
{
    /// <summary>Read-only views of the authored data. Previewing never bakes stale tiles into a scene.</summary>
    [CustomEditor(typeof(CampaignSceneEntry))]
    public sealed class CampaignEntryInspector : Editor
    {
        private BoardInspectorContents view = new BoardInspectorContents();
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            CampaignSceneEntry entry = (CampaignSceneEntry)target;
            if (entry.Data == null) { EditorGUILayout.HelpBox("Assign its matching LevelData asset.",MessageType.Warning); return; }
            view.Draw(entry.Data);
            if (GUILayout.Button("Select source level asset")) Selection.activeObject=entry.Data;
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        private static void DrawLayout(CampaignSceneEntry entry,GizmoType mode)
        {
            if (Application.isPlaying || !entry || !entry.Data) return;
            var data = entry.Data;
            Color saved=Gizmos.color;
            foreach (var tile in data.Tiles)
            {
                if (tile==null || tile.TileType==LevelTileType.Empty) continue;
                float u=data.TileSize;
                Vector3 pos=new Vector3(tile.Coordinate.x*u,tile.HeightLevel*u-.1f,tile.Coordinate.y*u);
                Gizmos.color=BoardInspectorContents.Tint(tile);
                Gizmos.DrawCube(pos,new Vector3(.9f*u,.16f,.9f*u));
                if ((mode & GizmoType.Selected)!=0 && tile.TileType!=LevelTileType.Normal)
                    Handles.Label(pos+Vector3.up*.16f,BoardInspectorContents.Glyph(tile));
            }
            Gizmos.color=saved;
        }
    }

    [CustomEditor(typeof(LevelData))]
    public sealed class CampaignAssetInspector : Editor
    {
        private BoardInspectorContents view = new BoardInspectorContents();
        private bool raw;
        public override void OnInspectorGUI()
        {
            var data=(LevelData)target;
            view.Draw(data);
            raw=EditorGUILayout.Foldout(raw,"Raw serialized fields",true);
            if (raw)
            {
                EditorGUILayout.HelpBox("Shipped assets are generated from Tools/Content/campaign.txt. Update the source and regenerate the certificate when changing puzzle logic.",MessageType.Info);
                DrawDefaultInspector();
            }
        }
    }

    internal sealed class BoardInspectorContents
    {
        private LevelTileEntry focus;
        private GUIStyle badge;
        internal void Draw(LevelData data)
        {
            EditorGUILayout.Space();
            int number=CampaignRules.SceneNumber(data.LevelName);
            EditorGUILayout.LabelField($"{data.LevelName}   /   {data.DisplayName}",EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Grid: {data.Width} × {data.Height}    •    Par: {data.ParMoves} manual rolls",EditorStyles.miniLabel);
            EditorGUILayout.HelpBox(data.PlayerHint,MessageType.None);
            float h=Mathf.Clamp(EditorGUIUtility.currentViewWidth*.69f,130f,340f);
            Rect plot=GUILayoutUtility.GetRect(112f,h,GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(plot,new Color(.07f,.10f,.13f));
            int columns=Mathf.Max(1,data.Width),rows=Mathf.Max(1,data.Height);
            float step=Mathf.Min((plot.width-14)/columns,(plot.height-14)/rows);
            float x=plot.center.x-columns*step/2, y=plot.center.y-rows*step/2;
            if (badge==null) badge=new GUIStyle(EditorStyles.miniBoldLabel){alignment=TextAnchor.MiddleCenter};
            badge.fontSize=Mathf.Clamp(Mathf.RoundToInt(step*.43f),8,22);
            badge.normal.textColor=new Color(.03f,.06f,.1f);
            foreach(var t in data.Tiles)
            {
                if (t==null || t.TileType==LevelTileType.Empty) continue;
                Rect r=new Rect(x+t.Coordinate.x*step+1,y+(rows-1-t.Coordinate.y)*step+1,Mathf.Max(1,step-2),Mathf.Max(1,step-2));
                EditorGUI.DrawRect(r,Tint(t));
                if (step>11) GUI.Label(r,new GUIContent(Glyph(t),Describe(t)),badge);
                if (Event.current.type==EventType.MouseDown && r.Contains(Event.current.mousePosition))
                {
                    focus=t; Event.current.Use(); GUI.changed=true;
                }
            }
            EditorGUILayout.HelpBox(focus==null?"North is at the top. Click a tile to inspect its height, face and circuit.":Describe(focus),MessageType.None);
            using(new EditorGUI.DisabledScope(number<1 || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Play this stage · isolated progress")) CubeShiftPlayFromLevelOne.PlayPractice(number);
            }
            if (GUILayout.Button("Frame board in Scene view") && SceneView.lastActiveSceneView!=null)
            {
                float u=data.TileSize;
                var bounds=new Bounds(new Vector3((columns-1)*u*.5f,0,(rows-1)*u*.5f),
                    new Vector3((columns+1)*u,3*u,(rows+1)*u));
                SceneView.lastActiveSceneView.Frame(bounds,false);
            }
        }

        private static string Describe(LevelTileEntry t)
        {
            string link=string.IsNullOrWhiteSpace(t.LinkId)?"":"  •  circuit: "+t.LinkId;
            string face=t.RequiredFace==RequiredCubeFace.Any?"":"  •  face: "+t.RequiredFace;
            return $"{t.Coordinate.x},{t.Coordinate.y}  •  {t.TileType}  •  height {t.HeightLevel}{face}{link}";
        }

        internal static string Glyph(LevelTileEntry t)
        {
            switch(t.TileType)
            {
                case LevelTileType.Start:return "S"; case LevelTileType.Goal:return "G";
                case LevelTileType.RedBreakable:return "X";case LevelTileType.BreakableExit:return ":";
                case LevelTileType.YellowButton:return "+";case LevelTileType.YellowDoor:return "|";
                case LevelTileType.GreenJumpUp:return "^";case LevelTileType.JumpLanding:return "_";
                case LevelTileType.IceDownStart:case LevelTileType.IceMiddle:return "=";
                case LevelTileType.IceLanding:return ":";case LevelTileType.PressurePlate:return "P";
                case LevelTileType.ToggleBridge:return "B";case LevelTileType.OneTime:return "1";
                case LevelTileType.Turntable:return "R";default:return "";
            }
        }

        internal static Color Tint(LevelTileEntry t)
        {
            switch(t.TileType)
            {
                case LevelTileType.Start:return new Color32(102,224,211,255);
                case LevelTileType.Goal:return new Color32(255,237,149,255);
                case LevelTileType.Turntable:return new Color32(241,160,102,255);
                case LevelTileType.YellowButton:case LevelTileType.YellowDoor:return new Color32(232,197,119,255);
                case LevelTileType.IceDownStart:case LevelTileType.IceMiddle:case LevelTileType.IceLanding:return new Color32(119,201,245,255);
                case LevelTileType.GreenJumpUp:case LevelTileType.JumpLanding:return new Color32(119,209,151,255);
                case LevelTileType.PressurePlate:case LevelTileType.ToggleBridge:return new Color32(193,173,245,255);
                case LevelTileType.OneTime:case LevelTileType.RedBreakable:return new Color32(235,140,145,255);
                default:return new Color32(135,155,171,255);
            }
        }
    }
}
