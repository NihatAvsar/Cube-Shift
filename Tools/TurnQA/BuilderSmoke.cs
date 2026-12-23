// Separate from the direct actor graph: source-linked production LevelBuilder.Start,
// BindCampaignLevel, ClearLevel and RebuildLevel against the shipped serialized data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

internal static partial class Program
{
    private static LevelBuilder RigBuilder(Board b,BuilderAssets bindings)
    {
        bindings.InstallRigPlayer(b);
        var levelRoot=new GameObject("LevelRoot");var builder=levelRoot.AddComponent<LevelBuilder>();
        Set(builder,"playerTransform",b.Player.transform);Set(builder,"levelManager",b.Manager);
        foreach(var pair in bindings.PrefabSlots)Set(builder,Fields[(int)pair.Key],pair.Value);
        return builder;
    }
    private static Transform Collect(Board b,LevelBuilder builder)
    {
        var root=builder.transform.Find("GeneratedTiles");Check(root!=null&&root.gameObject.activeInHierarchy,"builder did not create a live board root");
        b.Tiles.Clear();b.Tiles.AddRange(root.gameObject.GetComponentsInChildren<TileBase>(true));
        foreach(var tile in b.Tiles){TestHost.Lifecycle(tile,"Start");if(tile is GoalTile)TestHost.Lifecycle(tile,"Update");}
        return root;
    }
    private static void BuilderAuthoringEdges(BuilderAssets source)
    {
        var b=new Board(frame:.12f);var builder=RigBuilder(b,source);
        var data=b.Data;Set(data,"levelName","Level_01");Set(data,"width",3);Set(data,"height",1);Set(data,"parMoves",2);
        Set(data,"tileSize",1.5f);Set(data,"startPosition",Vector2Int.zero);
        var start=new LevelTileEntry(Vector2Int.zero,LevelTileType.Start,heightLevel:1);
        var step=new LevelTileEntry(R,LevelTileType.Normal,heightLevel:2);
        var exit=new LevelTileEntry(new Vector2Int(2,0),LevelTileType.Goal,heightLevel:2);
        var entries=new List<LevelTileEntry>{start,step,exit};Set(data,"tiles",entries);
        Set(b.Player,"cubeSize",.8f);var origin=new Vector3(5.125f,2.25f,-3.75f);
        builder.transform.position=origin;builder.BindCampaignLevel(data);TestHost.Lifecycle(builder,"Start");
        var generated=Collect(b,builder);var spawn=origin+new Vector3(0,1.5f+.4f,0);
        Check(Near(b.Player.transform.position,spawn),"spawn height ignored the actual cube size on an offset/elevated board");
        b.Move(R);Check(Near(b.Player.transform.position,origin+new Vector3(1.5f,3f+.4f,0)),"nonunit-spacing elevation drift");
        b.Undo();Check(Near(b.Player.transform.position,spawn),"undo to custom spawn drifted");
        var bad=new LevelData();Set(bad,"tiles",new List<LevelTileEntry>{start,step,step,exit});builder.BindCampaignLevel(bad);
        var errors=Debug.CaptureErrors(builder.RebuildLevel);
        Check(errors.Length==1&&errors[0].Contains("Duplicate cell"),"invalid duplicate asset was not rejected");
        Set(bad,"tiles",null);errors=Debug.CaptureErrors(builder.RebuildLevel);
        Check(errors.Length==1&&errors[0].Contains("no tile list"),"missing serialized tile list was not rejected safely");
        Check(builder.transform.Find("GeneratedTiles")==generated&&generated.gameObject.activeInHierarchy&&
            b.Manager.ActiveLevel==data&&b.Player.CurrentTile.GridPosition==Vector2Int.zero,"validation destroyed the last valid board");
        builder.BindCampaignLevel(data);b.Move(R);b.Move(R);Check(b.Manager.IsLevelComplete,"custom offset/scaled board cannot finish");
    }
    private static int BuilderSmoke(string[] args)
    {
        string root=FindRoot(args);var source=new BuilderAssets(root);
        string rigGuid=GuidFromMeta(File.ReadAllText(Path.Combine(root,"Assets/Prefabs/CampaignRig.prefab.meta")));
        string entryGuid=GuidFromMeta(File.ReadAllText(Path.Combine(root,"Assets/Scripts/LevelDesign/CampaignSceneEntry.cs.meta")));
        var golden=File.ReadLines(Path.Combine(root,"Tools/CampaignQA/turns.tsv")).Skip(1).Where(l=>l.Length>0)
            .Select(l=>l.Split('\t')).GroupBy(cols=>cols[0]).OrderBy(g=>g.Key).ToArray();
        var recovery=File.ReadLines(Path.Combine(root,"Tools/CampaignQA/recovery.tsv")).Skip(1).Where(l=>l.Length>0)
            .Select(l=>l.Split('\t')).GroupBy(c=>c[0]).ToDictionary(g=>g.Key,g=>g.Select(c=>
                new Oracle(I(c[1]),c[2][0],I(c[3]),I(c[4]),c[5],I(c[6]),c[7])).ToArray());
        int cells=0,inputs=0,supports=0,markers=0,traps=0,assertBefore=assertions;
        foreach(var stage in golden)
        {
            string path=Path.Combine(root,"Assets/Levels",stage.Key+".asset");
            var a=ReadAsset(path);var dataMeta=GuidFromMeta(File.ReadAllText(path+".meta"));
            var shell=ObjectsOf(File.ReadAllText(Path.Combine(root,"Assets/Scenes",stage.Key+".unity")));
            var entry=shell.Single(d=>d.Kind==114&&YGuid(d.Get("m_Script"))==entryGuid);
            Eq(YGuid(entry.Get("level")),dataMeta,"wrong scene→authored level");Eq(YGuid(entry.Get("gameplayRig")),rigGuid,"wrong scene→rig");
            var b=new Board((LevelObjective)a.Required,frame:.12f);TestHost.SceneName=a.Name;BindAuthoredData(b.Data,a);
            var builder=RigBuilder(b,source);var beforeWorld=b.Player.transform.position;
            builder.BindCampaignLevel(b.Data);
            Check(builder.transform.Find("GeneratedTiles")==null&&Near(beforeWorld,b.Player.transform.position),"bind built a board or moved actor before Start");
            int number=CampaignRules.SceneNumber(a.Name);bool managerFirst=(number&1)==0;
            if(managerFirst)TestHost.Lifecycle(b.Manager,"Start");
            TestHost.Lifecycle(builder,"Start");var generated=Collect(b,builder);
            if(!managerFirst)TestHost.Lifecycle(b.Manager,"Start");
            Eq(ProgressManager.LastPlayedLevel,number,"scoring and board startup order changed active stage");
            Eq(b.Tiles.Count,a.Entries.Count,"authored non-void tile count");cells+=b.Tiles.Count;
            UnityEngine.Mesh ceramic=null;
            for(int i=0;i<a.Entries.Count;i++)
            {
                var e=a.Entries[i];var t=b.Tiles[i];string tag=stage.Key+"/"+e.Coordinate;
                Eq(t.GetType(),Expected[(int)e.TileType],tag+" wrong instantiated type");Eq(t.GridPosition,e.Coordinate,tag+" coordinate");
                Eq(t.HeightLevel,e.HeightLevel,tag+" height");Check(Near(t.transform.position,new Vector3(e.Coordinate.x,e.HeightLevel-.1f,e.Coordinate.y)),tag+" world center");
                var original=source.PrefabSlots[e.TileType];var box=t.GetComponent<BoxCollider>();var authored=original.GetComponent<BoxCollider>();
                Check(box!=null&&box.enabled&&Near(box.size,authored.size)&&Near(box.center,authored.center)&&
                    Near(t.transform.lossyScale,original.transform.lossyScale),tag+" source sensor geometry changed on spawn");
                if(t is ToggleBridgeTile bridge)
                {
                    Eq(bridge.IsActive,e.StartsActive,tag+" wrong bridge seed");Check(bridge.SymbolParent!=t.transform,tag+" deck still scales the sensor");
                    Check(!box.transform.IsChildOf(bridge.SymbolParent),tag+" sensor nested under moving deck");
                }
                if(t is DoorTile)
                {
                    var gate=t.transform.Find("DoorVisual");Check(gate!=null&&gate.lossyScale.y>.4f&&gate.lossyScale.y<1f,tag+" legacy occluding door visual survived");
                }
                var baseTransform=t is ToggleBridgeTile bt ? bt.SymbolParent : t.transform;
                var finish=baseTransform.GetComponent<MeshFilter>()?.sharedMesh;
                Check(finish!=null && finish.name=="Atlas / chamfered ceramic floor" && finish.triangles.Length==44*3,
                    tag+" production cube tile did not get the shared chamfer finish");
                if(ceramic==null)ceramic=finish;else Check(ReferenceEquals(ceramic,finish),tag+" tile unexpectedly owns a unique mesh");
                bool pipLocked=e.RequiredFace!=RequiredCubeFace.Any&&(t is ButtonTile||t is PressurePlateTile||t is DoorTile);
                var ink=t.GetComponentsInChildren<MeshRenderer>(true).Where(x=>x.name.EndsWith(" mark",StringComparison.Ordinal)).ToArray();
                Eq(ink.Count(m=>m.name.StartsWith("Pip",StringComparison.Ordinal)),pipLocked?1:0,tag+" missing or spurious face hint");
                if(pipLocked)Check(ink.Any(m=>m.name=="Pip"+(int)e.RequiredFace+" mark"),tag+" wrong face glyph");
                if(t is GoalTile)
                {
                    var open=ink.Single(m=>m.name=="Goal mark");var locked=ink.Single(m=>m.name=="Locked mark");
                    Eq(open.gameObject.activeSelf,a.Required==0,tag+" wrong initial exit sign");Eq(locked.gameObject.activeSelf,a.Required!=0,tag+" wrong initial lock sign");
                }
                markers+=ink.Length;
            }
            var supportsLive=generated.Children.Where(x=>x.name.StartsWith("HeightSupport_",StringComparison.Ordinal)).ToArray();
            foreach(var post in supportsLive)Check(post.gameObject.GetComponent<Collider>() is {enabled:false},"decorative height column can block motion before frame destruction");
            Eq(supportsLive.Length,a.Entries.Count(e=>e.HeightLevel>0 && e.TileType!=LevelTileType.RedBreakable&&
                e.TileType!=LevelTileType.OneTime&&e.TileType!=LevelTileType.ToggleBridge),"height support registration");
            supports+=supportsLive.Length;
            var rows=stage.Select(c=>new Oracle(I(c[1]),c[2][0],I(c[3]),I(c[4]),c[5],I(c[6]),c[7])).ToArray();
            Golden(b,rows[0],a.Par,stage.Key+" source-built spawn");
            var markRoot=b.Player.transform.Children.Single(t=>t.name.StartsWith("Face pips",StringComparison.Ordinal)&&t.gameObject.activeSelf);
            Eq(markRoot.Children.Count,6,"one symbol mesh per actor face");
            // Interrupt an actual pending movement and rebuild twice before deferred destruction.
            Check(b.Player.TryMove(Decode(rows[1].Input))&&b.Player.IsResolvingTurn,"expected in-flight rebuild boundary");
            builder.RebuildLevel();var mid=builder.transform.Find("GeneratedTiles");
            builder.RebuildLevel();var live=Collect(b,builder);
            Check(!ReferenceEquals(live,mid)&&!ReferenceEquals(generated,live),"old root reused unexpectedly");
            Check(generated.gameObject.name=="RetiringTiles"&&mid.gameObject.name=="RetiringTiles"&&
                !generated.gameObject.activeInHierarchy&&!mid.gameObject.activeInHierarchy&&!markRoot.gameObject.activeInHierarchy,
                "retired colliders/face marks active before next native frame");
            Check(!generated.gameObject.destroyed&&!mid.gameObject.destroyed,"test host did not preserve deferred destruction boundary");
            Eq(UnityEngine.Object.FindObjectsByType<TileBase>(FindObjectsInactive.Exclude).Length,a.Entries.Count,"stale playable tiles after two rebuilds");
            TestHost.Tick();Check(generated.gameObject.destroyed&&mid.gameObject.destroyed&&markRoot.gameObject.destroyed,"retired generated work leaked after frame");
            for(int frame=0;frame<12;frame++)TestHost.Tick();
            Golden(b,rows[0],a.Par,stage.Key+" rebuilt spawn");Eq(b.Player.UndoDepth,0,"old in-flight move reappeared after rebuild");
            if(BuilderRecovery(b,builder,recovery,stage.Key,number))traps++;
            foreach(var q in rows.Skip(1)){b.Move(Decode(q.Input));Golden(b,q,a.Par,stage.Key+" builder turn "+q.Turn);inputs++;}
            Check(PersonalRouteNotebook.TryRead(b.Data,out var route)&&route.Count==a.Par,"builder-generated win didn't record earned route");
        }
        BuilderAuthoringEdges(source);Check(golden.Length==50,"missing authored shell");
        Eq(traps,recovery.Keys.Count(key=>!key.Contains('/')),"not all independent losing-branch fixtures exercised");
        Console.WriteLine($"PASS: actual LevelBuilder.Start, 50 scene→rig→data bindings, {cells:N0} authored cells, {markers:N0} instantiated floor signs, {supports:N0} decorative height supports; 100 immediate replacement rebuilds (50 during real rolls), {inputs} certified inputs and 50 saved wins. Non-unit cube/spacing/height and nondestructive invalid data verified. {assertions-assertBefore:N0} source-builder assertions. Managed hierarchy, not a native import.");
        Console.WriteLine($"Recovery: {traps} independently certified losing branches replayed, undone, re-entered and rebuilt without unintended progression; actual configured history exhausted on the authored stable loop, followed by a real winning solution.");
        return 0;
    }
}
