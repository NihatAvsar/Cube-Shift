using System;
using System.Collections.Generic;
using System.Linq;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

internal static partial class Program
{
    private static void SafeNeighbor()
    {
        var b=new Board();b.Add<NormalTile>(0,0);var gate=b.Add<DoorTile>(1,0);var bridge=b.Add<ToggleBridgeTile>(0,1);
        bridge.Configure("x",false);b.Add<NormalTile>(0,-1,2);b.Ready();
        string at=b.Snapshot();
        for(int i=0;i<100;i++)Check(!b.Player.HasWalkableNeighbor,"closed gate, inactive bridge, cliff and void are not safe first steps");
        Eq(b.Snapshot(),at,"neighbor query changed world");Eq(b.Player.UndoDepth,0,"neighbor check pushed undo");
        bridge.ActivateBridge();Check(b.Player.HasWalkableNeighbor,"active bridge missing");bridge.DeactivateBridge();
        gate.Open();Check(b.Player.HasWalkableNeighbor,"open gate missing");gate.Close();
        Check(!b.Player.HasWalkableNeighbor,"closed gate remained cached");
        var ice=new Board();ice.Add<NormalTile>(0,0);ice.Add<IceTile>(1,0);ice.Ready();Check(ice.Player.HasWalkableNeighbor,"query tried to solve forced chain");
        ice.Move(R);Eq(ice.Player.CurrentCell,Vector2Int.zero,"ice into void did not rewind");Check(ice.Player.HasWalkableNeighbor,"rewound position unusable");
        var trapped=new Board();trapped.Add<NormalTile>(0,0);trapped.Add<OneTimeTile>(1,0);trapped.Add<NormalTile>(2,0);trapped.Ready();
        trapped.Move(R);trapped.Move(R);Check(!trapped.Player.HasWalkableNeighbor&&trapped.Player.CanUndo,"isolated island not detected");
        trapped.Undo();Check(trapped.Player.HasWalkableNeighbor,"undo didn't escape island");
        trapped.Player.ResetForLevel(new Vector3(0,.5f,0));Check(trapped.Player.HasWalkableNeighbor&&trapped.Manager.MoveCount==0&&trapped.Manager.CompletedObjectives==LevelObjective.None,"reset didn't restore fresh board/progress");
    }

    private static void MeshAndInk()
    {
        var b=new Board(LevelObjective.YellowButton);var signs=new BoardSymbols();const float meshBound=.4f;
        var start=b.Add<NormalTile>(0,0);var key=b.Add<ButtonTile>(1,0);key.ConfigureRequiredFace(RequiredCubeFace.Yellow);
        var goal=b.Add<GoalTile>(2,0);var red=b.Add<BreakableTile>(3,0);var bridge=b.Add<ToggleBridgeTile>(4,0);bridge.Configure("V",true);
        var cells=new List<(TileBase,LevelTileType,RequiredCubeFace)>{
           (start,LevelTileType.Start,0),(key,LevelTileType.YellowButton,RequiredCubeFace.Yellow),(goal,LevelTileType.Goal,0),
           (red,LevelTileType.RedBreakable,0),(bridge,LevelTileType.ToggleBridge,0),
           (b.Add<IceTile>(5,0),LevelTileType.IceMiddle,0),(b.Add<IceTile>(6,0),LevelTileType.IceDownStart,0),
           (b.Add<JumpTile>(7,0),LevelTileType.GreenJumpUp,0),(b.Add<OneTimeTile>(8,0),LevelTileType.OneTime,0),
           (b.Add<PressurePlateTile>(9,0),LevelTileType.PressurePlate,RequiredCubeFace.Purple),
           (b.Add<DoorTile>(10,0),LevelTileType.YellowDoor,RequiredCubeFace.Red),(b.Add<TurntableTile>(11,0),LevelTileType.Turntable,0)};
        int id=Shader.PropertyToID("_BaseColor");var dark=new Color(.08f,.10f,.14f);var pale=new Color(.89f,.83f,.69f);
        foreach(var (tile,kind,face) in cells)
        {
            tile.GetComponent<Renderer>().sharedMaterial.SetColor(id,kind==LevelTileType.YellowButton?dark:pale);
            signs.MarkTile(tile.gameObject,new LevelTileEntry(tile.GridPosition,kind,requiredFace:face));
        }
        b.Ready();
        var cube=b.Player.transform;
        foreach(var pair in new[]{(Vector3.up,CubeFace.Blue),(Vector3.down,CubeFace.White),(Vector3.left,CubeFace.Red),
            (Vector3.right,CubeFace.Yellow),(Vector3.forward,CubeFace.Green),(Vector3.back,CubeFace.Purple)})
        {
            var panel=new GameObject("original "+pair.Item2,typeof(MeshRenderer));panel.transform.SetParent(cube,false);
            panel.transform.localPosition=pair.Item1*.506f;panel.GetComponent<Renderer>().sharedMaterial=new Material();
            panel.GetComponent<Renderer>().sharedMaterial.SetColor(id,pair.Item2==CubeFace.Purple?dark:pale);
        }
        signs.MarkCube(cube,b.Faces,b.Player.CubeSize);
        var marks=TestHost.Objects.Where(g=>g.name.EndsWith(" mark",StringComparison.Ordinal)).ToArray();
        Eq(marks.Select(g=>g.GetComponent<Renderer>().sharedMaterial).Distinct().Count(),1,"symbols instantiated per-tile materials");
        foreach(var group in marks.GroupBy(g=>g.name))Eq(group.Select(g=>g.GetComponent<MeshFilter>().sharedMesh).Distinct().Count(),1,"shape mesh not shared");
        var socket=bridge.transform.Children.Single(t=>t.name=="BridgeSocket mark");
        Vector3 socketScale=socket.lossyScale;
        bridge.DeactivateBridge();Check(Near(socket.lossyScale,socketScale)&&socket.gameObject.activeSelf,"retracted deck hid the bridge footprint");bridge.ActivateBridge();
        Check(marks.All(g=>g.GetComponent<Collider>()==null),"a symbol introduced a second gameplay collider");
        var meshes=marks.Select(g=>g.GetComponent<MeshFilter>().sharedMesh).Distinct().ToArray();Check(meshes.Length>=17,"missing special glyph");
        foreach(var mesh in meshes)
        {
            Check(mesh.triangles.Length>0&&mesh.triangles.Length%3==0,"missing useful triangles: "+mesh.name);
            foreach(var v in mesh.vertices)Check(Math.Abs(v.x)<=meshBound&&Math.Abs(v.z)<=meshBound&&v.y==0,"symbol overlaps another tile: "+mesh.name);
            for(int i=0;i<mesh.triangles.Length;i+=3)
            {
                Vector3 p=mesh.vertices[mesh.triangles[i]],q=mesh.vertices[mesh.triangles[i+1]],r=mesh.vertices[mesh.triangles[i+2]];
                Check(Vector3.Cross(q-p,r-p).y>0.000001f,"down-facing or zero-area triangle: "+mesh.name);
            }
        }
        for(int number=1;number<=6;number++)
        {
            var mesh=meshes.Single(m=>m.name=="Sign: Pip"+number);
            int stableCenters=mesh.vertices.GroupBy(v=>(MathF.Round(v.x,5),MathF.Round(v.z,5))).Count(g=>g.Count()>=8);
            Eq(stableCenters,number,"geometric pip count "+number);
        }
        var pips=cube.Children.Single(t=>t.gameObject.name.StartsWith("Face pips",StringComparison.Ordinal));
        Eq(pips.Children.Count,6,"pips attached to all physical sides");
        foreach(var t in pips.Children)
        {
            var n=t.rotation*Vector3.up;Check(Near(t.position-cube.position,n*.522f),"pip triangles face inward or clip into cube");
        }
        var keyMark=key.transform.Children.Single(t=>t.name=="Button mark").GetComponent<Renderer>();
        var tint=new MaterialPropertyBlock();
        float InkRed(Renderer r){r.GetPropertyBlock(tint);return tint.GetColor(id).r;}
        Check(InkRed(keyMark)>.95f,"dark surface should have pale glyph");
        var ready=goal.transform.Children.Single(t=>t.name=="Goal mark").gameObject;var locked=goal.transform.Children.Single(t=>t.name=="Locked mark").gameObject;
        Check(!ready.activeSelf&&locked.activeSelf,"missing-goal state has wrong world marker");
        float height=keyMark.transform.position.y-(key.transform.position.y+.1f);
        Check(height>.0005f&&height<.015f,"floor symbol z-fights or hovers above surface");
        b.Move(R);TestHost.Lifecycle(goal,"Update");Check(ready.activeSelf&&!locked.activeSelf,"completed requirements didn't unlock marker");
        Check(InkRed(keyMark)<.15f,"activation changed surface but did not recolor pale sign");
        b.Undo();TestHost.Lifecycle(goal,"Update");Check(InkRed(keyMark)>.95f,"undo lost authored glyph contrast");
        Check(!ready.activeSelf&&locked.activeSelf,"undo did not relock visual reading");
        red.RestoreTurnState(2);Check(red.GetComponentsInChildren<Renderer>(true).All(r=>!r.enabled),"glyph remained over a real hole");
        red.RestoreTurnState(0);Check(red.GetComponentsInChildren<Renderer>(true).All(r=>r.enabled),"restored red lost its mark");
        float L(Color c)=>.2126f*Mathf.GammaToLinearSpace(c.r)+.7152f*Mathf.GammaToLinearSpace(c.g)+.0722f*Mathf.GammaToLinearSpace(c.b);
        for(int r=0;r<=10;r++)for(int g=0;g<=10;g++)for(int bl=0;bl<=10;bl++)
        {
            var bg=new Color(r/10f,g/10f,bl/10f);float a=L(bg),z=L(TileSymbolInk.ForBackground(bg));
            Check((MathF.Max(a,z)+.05f)/(MathF.Min(a,z)+.05f)>3.6f,"nominal sign palette lacks contrast");
        }
        signs.Dispose();Check(!pips.gameObject.activeSelf,"rebuild retained old player pips");
    }
}
