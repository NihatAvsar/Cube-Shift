using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

internal static partial class Program
{
    private static readonly string[] Fields={null,"normalTilePrefab","startTilePrefab","goalTilePrefab","redBreakableTilePrefab",
        "breakableExitTilePrefab","yellowButtonTilePrefab","yellowDoorTilePrefab","greenJumpTilePrefab","jumpLandingTilePrefab",
        "iceSlide1Prefab","iceSlide2Prefab","iceLandingPrefab","pressurePlatePrefab","toggleBridgePrefab","oneTimeTilePrefab","turntablePrefab"};
    private static readonly Type[] Expected={null,typeof(NormalTile),typeof(NormalTile),typeof(GoalTile),typeof(BreakableTile),
        typeof(NormalTile),typeof(ButtonTile),typeof(DoorTile),typeof(JumpTile),typeof(NormalTile),typeof(IceTile),
        typeof(IceTile),typeof(NormalTile),typeof(PressurePlateTile),typeof(ToggleBridgeTile),typeof(OneTimeTile),typeof(TurntableTile)};
    private sealed class Assets
    {
        public int StartX,StartZ,Width,Height,Required,Par; public string Solution,Name;
        public List<LevelTileEntry> Entries=new();
    }
    private readonly record struct Oracle(int Turn, char Input, int X,int Z,string Faces,int Completed,string Dynamic);
    private readonly record struct Branch(string Level,int Anchor,string Action,string Case,Oracle After);
    private static string Scalar(string text,string field,string otherwise=null)
    {
        var match=Regex.Match(text,@"(?m)^ +"+Regex.Escape(field)+@":[ \t]*(.*?)[ \t]*\r?$");
        if(match.Success)return match.Groups[1].Value.Trim().Trim('"');
        if(otherwise!=null)return otherwise;
        throw new FormatException("Missing Unity scalar "+field);
    }
    private static int I(string text)=>int.Parse(text,CultureInfo.InvariantCulture);
    private static Vector2Int Point(string value)
    {
        var m=Regex.Match(value,@"^\{x: *(-?\d+), *y: *(-?\d+)\}$");
        if(!m.Success)throw new FormatException("Unsupported coordinate: "+value);
        return new Vector2Int(I(m.Groups[1].Value),I(m.Groups[2].Value));
    }
    private static Assets ReadAsset(string path)
    {
        string text=File.ReadAllText(path);var p=Point(Scalar(text,"startPosition"));
        var a=new Assets{Name=Scalar(text,"levelName"),Width=I(Scalar(text,"width")),Height=I(Scalar(text,"height")),StartX=p.x,StartZ=p.y,Required=I(Scalar(text,"requiredObjectives")),Par=I(Scalar(text,"parMoves")),Solution=Scalar(text,"verifiedSolution")};
        Eq(Scalar(text,"tileSize"),"1","current atlas cell size (extend loader before supporting other authored spacing)");
        var matches=Regex.Matches(text,@"(?m)^  - coordinate: *(\{[^\r\n]+\})\r?\n((?:    [^\r\n]*\r?\n)*)");
        foreach(Match m in matches)
        {
            Vector2Int c=Point(m.Groups[1].Value);string s=m.Groups[2].Value;int kind=I(Scalar(s,"tileType"));
            if(kind<0||kind>=Fields.Length)throw new FormatException("Unknown tile type "+kind);
            if(kind==0)continue;
            a.Entries.Add(new LevelTileEntry(c,(LevelTileType)kind,Scalar(s,"linkId",""),I(Scalar(s,"heightLevel","0")),
                (RequiredCubeFace)I(Scalar(s,"requiredFace","0")),(PlateActivationMode)I(Scalar(s,"plateActivationMode","0")),
                Scalar(s,"startsActive","1")=="1",Scalar(s,"singleUse","0")=="1"));
        }
        Check(a.Entries.Count>0,"asset reader returned zero cells");
        return a;
    }
    private static string GuidFromMeta(string txt)=>Regex.Match(txt,@"(?m)^guid: ([a-fA-F0-9]{32})\r?$").Groups[1].Value;
    private static Dictionary<LevelTileType,string> Prefabs(string root)
    {
        string rig=File.ReadAllText(Path.Combine(root,"Assets/Prefabs/CampaignRig.prefab"));
        var files=Directory.GetFiles(Path.Combine(root,"Assets/Prefabs/Tiles"),"*.prefab.meta")
            .ToDictionary(p=>GuidFromMeta(File.ReadAllText(p)),p=>File.ReadAllText(p[..^5]));
        var prefabByKind=new Dictionary<LevelTileType,string>();
        for(int i=1;i<Fields.Length;i++)
        {
            string slot=Scalar(rig,Fields[i]);var m=Regex.Match(slot,@"guid: ([a-fA-F0-9]{32})");
            Check(m.Success&&files.ContainsKey(m.Groups[1].Value),"rig prefab missing: "+Fields[i]);
            string prefab=files[m.Groups[1].Value];string script=Path.Combine(root,"Assets/Scripts/Tiles",Expected[i].Name+".cs.meta");
            Check(prefab.Contains("guid: "+GuidFromMeta(File.ReadAllText(script))+", type: 3}"),"rig slot has wrong script: "+Fields[i]);
            prefabByKind.Add((LevelTileType)i,prefab);
        }
        return prefabByKind;
    }

    private static void ConfigurePrefab(TileBase tile,string yaml)
    {
        void Bool(string name,bool fallback) => Set(tile,name,Scalar(yaml,name,fallback?"1":"0")=="1");
        Bool("walkable",true);
        switch(tile)
        {
            case ButtonTile: Bool("requireYellowBottomFace",false);Bool("triggerOnce",true);break;
            case JumpTile: Bool("requireGreenBottomFace",false);Set(tile,"jumpDistance",I(Scalar(yaml,"jumpDistance","2")));break;
            case BreakableTile: Bool("breakWhenRedFaceLands",true);Bool("requireRedBottomFace",false);break;
            case OneTimeTile: Bool("breakAfterLeaving",true);Bool("isBroken",false);Bool("hasBeenSteppedOn",false);break;
            case DoorTile: Bool("startsOpen",false);break;
            case ToggleBridgeTile: Bool("startsActive",true);break;
        }
    }

    private static void BindAuthoredData(LevelData data,Assets asset)
    {
        data.name=asset.Name;Set(data,"levelName",asset.Name);Set(data,"width",asset.Width);Set(data,"height",asset.Height);
        Set(data,"startPosition",new Vector2Int(asset.StartX,asset.StartZ));Set(data,"requiredObjectives",(LevelObjective)asset.Required);
        Set(data,"tiles",asset.Entries);Set(data,"parMoves",asset.Par);Set(data,"verifiedSolution",asset.Solution);
    }
    private static Board Build(Assets asset,Dictionary<LevelTileType,string> prefabs,bool reduced,bool preserveSave=false)
    {
        var b=new Board((LevelObjective)asset.Required,frame:reduced?.14f:1f/60f,preserveSave:preserveSave);
        BindAuthoredData(b.Data,asset); TestHost.SceneName=asset.Name;
        Set(b.Data,"parMoves",asset.Par);PresentationSettings.ReducedEffects=reduced;
        var circuits=new LevelCircuitBinder();
        foreach(LevelTileEntry e in asset.Entries)
        {
            T A<T>() where T:TileBase,new()=>b.Add<T>(e.Coordinate.x,e.Coordinate.y,e.HeightLevel,t=>ConfigurePrefab(t,prefabs[e.TileType]));
            TileBase tile=e.TileType switch
            {
                LevelTileType.Start or LevelTileType.Normal or LevelTileType.JumpLanding or LevelTileType.IceLanding or LevelTileType.BreakableExit=>A<NormalTile>(),
                LevelTileType.RedBreakable=>A<BreakableTile>(),LevelTileType.YellowButton=>A<ButtonTile>(),LevelTileType.YellowDoor=>A<DoorTile>(),
                LevelTileType.GreenJumpUp=>A<JumpTile>(),LevelTileType.IceDownStart or LevelTileType.IceMiddle=>A<IceTile>(),
                LevelTileType.PressurePlate=>A<PressurePlateTile>(),LevelTileType.ToggleBridge=>A<ToggleBridgeTile>(),
                LevelTileType.OneTime=>A<OneTimeTile>(),LevelTileType.Goal=>A<GoalTile>(),LevelTileType.Turntable=>A<TurntableTile>(),
                _=>throw new ArgumentException("Unhandled tile "+e.TileType)
            };
            circuits.Register(tile,e);
        }
        circuits.Connect(msg=>throw new Exception(msg));
        int h=asset.Entries.Single(e=>e.Coordinate==new Vector2Int(asset.StartX,asset.StartZ)).HeightLevel;
        b.Ready(asset.StartX,asset.StartZ,h);return b;
    }
    private static string Stamp(Board b)
    {
        var s=new StringBuilder();
        foreach(var tile in b.Tiles)
            switch(tile)
            {
                case ButtonTile t:s.Append(t.HasActivated?'1':'0');break;
                case DoorTile t:s.Append(t.IsOpen?'1':'0');break;
                case ToggleBridgeTile t:s.Append(t.IsActive?'1':'0');break;
                case PressurePlateTile t:s.Append(t.HasBeenUsed?'1':'0');break;
                case OneTimeTile t:s.Append(t.IsBroken?'3':t.HasBeenSteppedOn?'1':'0');break;
                case BreakableTile t:s.Append(!t.ProvidesFloor?'x':t.IsCracked?'a':'0');break;
            }
        return s.Length>0?s.ToString():"-";
    }
    private static void Golden(Board b,Oracle row,int final,string label)
    {
        Eq(b.Manager.MoveCount,row.Turn,label+" moves");Eq(b.FacesOfPlayer(),row.Faces,label+" faces");
        Eq((int)b.Manager.CompletedObjectives,row.Completed,label+" mask");Eq(Stamp(b),row.Dynamic,label+" dynamic state");
        Eq(b.Player.CurrentTile.GridPosition,new Vector2Int(row.X,row.Z),label+" floor");
        Check(Near(b.Player.transform.position,new Vector3(row.X,b.Player.CurrentTile.HeightLevel+.5f,row.Z)),label+" world pose");
        Eq(b.Manager.IsLevelComplete,final==row.Turn,label+" victory");PhysicalMatches(b.Faces,b.Player.transform.rotation);
    }
    private static Vector2Int Decode(char c)=> c switch{'R'=>R,'L'=>L,'U'=>U,'D'=>D,_=>throw new FormatException("Bad direction "+c)};
    private static string FindRoot(string[] args)
    {
        int flag=Array.IndexOf(args,"--root");if(flag>=0&&flag+1<args.Length)return Path.GetFullPath(args[flag+1]);
        foreach(string start in new[]{Directory.GetCurrentDirectory(),AppContext.BaseDirectory})
            for(var d=new DirectoryInfo(start);d!=null;d=d.Parent)
                if(File.Exists(Path.Combine(d.FullName,"Tools/CampaignQA/turns.tsv")))return d.FullName;
        throw new DirectoryNotFoundException("Pass --root <Cube Shift project> or --fixtures-only");
    }

    // Check alternatives at actual positions even when the golden route avoids those mistakes.
    // Intervene only in a way that can be rewound; never roll back a legitimate winning move.
    private static void Probe(Board b,Vector2Int witness,ref int falls,ref int blocks,ref int rejects,ref int locked)
    {
        string before=b.Snapshot();int depth=b.Player.UndoDepth;
        foreach(Vector2Int d in Dirs)
        {
            if(d==witness)continue;
            var target=b.Tiles.Find(t=>t.GridPosition==b.Player.CurrentCell+d);
            string check=null;
            if(target==null||!target.ProvidesFloor)
            {
                Check(b.Player.WouldFall(d)&&!b.Player.TrySafeMove(d),"safe input should refuse absent floor");
                b.Move(d);falls++;check="off-route fall";
            }
            else if(Math.Abs(target.HeightLevel-b.Player.CurrentTile.HeightLevel)>1||
                    target is DoorTile{IsOpen:false}||target is ToggleBridgeTile{IsActive:false})
            {
                Check(!b.Player.TryMove(d)&&!b.Player.WouldFall(d),"hard blocker misclassified");blocks++;check="off-route wall";
            }
            else if(target is GoalTile && !b.Manager.CanCompleteActiveLevel() &&
                (b.Player.CurrentTile is not OneTimeTile || (b.Manager.ActiveLevel.RequiredObjectives&~(b.Manager.CompletedObjectives|LevelObjective.OneTime))!=0))
            {
                b.Move(d);Check(!b.Manager.IsLevelComplete,"skipped requirement on direct off-route exit");b.Undo();locked++;check="premature exit";
            }
            else
            {
                var wrong=target switch
                {
                    ButtonTile q=> !q.HasActivated&&!q.RequiredFace.Matches(b.Faces.PreviewBottomFace(d)),
                    PressurePlateTile q=> !q.HasBeenUsed&&!q.RequiredFace.Matches(b.Faces.PreviewBottomFace(d)),
                    _=>false
                };
                if(wrong)
                {
                    var tile=(ReversibleTile)target;int state=tile.CaptureTurnState();b.Move(d);
                    Eq(tile.CaptureTurnState(),state,"wrong face accepted on an off-route switch");b.Undo();rejects++;check="face mismatch";
                }
            }
            if(check!=null){Eq(b.Snapshot(),before,check+" changed state");Eq(b.Player.UndoDepth,depth,check+" changed history");}
        }
    }

    private static void ReplayCampaign(string[] args)
    {
        string root=FindRoot(args);var prefabs=Prefabs(root);
        var levels=File.ReadLines(Path.Combine(root,"Tools/CampaignQA/turns.tsv")).Skip(1).Where(l=>l.Length>0)
            .Select(l=>l.Split('\t')).GroupBy(c=>c[0],StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
        Eq(levels.Length,CampaignRules.LevelCount,"golden route count");
        var branches=File.ReadLines(Path.Combine(root,"Tools/CampaignQA/probes.tsv")).Skip(1).Where(l=>l.Length>0)
            .Select(l=>l.Split('\t')).Select(c=>new Branch(c[0],I(c[1]),c[3],c[4],
                new Oracle(I(c[1])+(c[3]=="MOVE"?1:0),c[2][0],I(c[5]),I(c[6]),c[7],I(c[8]),c[9])))
            .ToLookup(p=>(p.Level,p.Anchor));
        var checkedBranches=new Dictionary<string,int>(StringComparer.Ordinal);
        int actualTurns=0,rewinds=0,probesFall=0,probesBlock=0,probesWrong=0,probesGoal=0,spins=0,startAssertions=assertions;
        foreach(var group in levels)
        {
            var asset=ReadAsset(Path.Combine(root,"Assets/Levels",group.Key+".asset"));
            if (group.Key=="Level_47" || group.Key=="Level_48")
            {
                bool a=group.Key=="Level_47";
                var trap=Build(asset,prefabs,false);
                foreach(char step in a?"DDR":"LLUUURR")trap.Move(Decode(step));
                Eq(trap.Player.CurrentCell,a?new Vector2Int(4,3):new Vector2Int(2,4),group.Key+" isolated-cell fixture");
                Eq(trap.Player.BottomFace,a?CubeFace.Yellow:CubeFace.Green,group.Key+" isolated orientation");
                Eq(trap.Manager.CompletedObjectives,LevelObjective.OneTime,group.Key+" isolated mask");
                Check(!trap.Player.HasWalkableNeighbor&&trap.Player.CanUndo,group.Key+" all immediate neighbors blocked");
                trap.Undo();Check(trap.Player.HasWalkableNeighbor,group.Key+" one undo restores a safe departure");
            }
            var rows=group.Select(c=>new Oracle(I(c[1]),c[2][0],I(c[3]),I(c[4]),c[5],I(c[6]),c[7])).ToArray();
            var savedRoute=asset.Solution.Split(',',StringSplitOptions.RemoveEmptyEntries)
                .Select(s=>s.Trim()).Where(s=>s.Length>0).Select(s=>char.ToUpperInvariant(s[0]));
            Eq(new string(savedRoute.ToArray()),new string(rows.Skip(1).Select(r=>r.Input).ToArray()),group.Key+" asset witness");
            Eq(rows.Length-1,asset.Par,group.Key+" certified par length");
            foreach(bool reduced in new[]{false,true})
            {
                var b=Build(asset,prefabs,reduced);
                Golden(b,rows[0],asset.Par,group.Key+": spawn");
                for(int t=1;t<rows.Length;t++)
                {
                    var d=Decode(rows[t].Input);string label=group.Key+" turn "+t;
                    if(!reduced)
                    {
                        Probe(b,d,ref probesFall,ref probesBlock,ref probesWrong,ref probesGoal);
                        foreach(var p in branches[(group.Key,t-1)])
                        {
                            string at=b.Snapshot();int depth=b.Player.UndoDepth;var input=Decode(p.After.Input);
                            switch(p.Action)
                            {
                                case "BLOCK": Check(!b.Player.TryMove(input),"oracle expected hard block: "+label+" "+p.Case);break;
                                case "RECOVER": case "MOVE": b.Move(input);break;
                                default:throw new FormatException("Unrecognized oracle action "+p.Action);
                            }
                            Golden(b,p.After,-1,label+" alternative "+p.Case);
                            if(p.Action=="MOVE") b.Undo();
                            Eq(b.Snapshot(),at,label+" off-route exact restore");
                            Eq(b.Player.UndoDepth,depth,label+" off-route history");
                            checkedBranches[p.Action]=checkedBranches.GetValueOrDefault(p.Action)+1;
                        }
                    }
                    string before=b.Snapshot();b.Move(d);actualTurns++;
                    Golden(b,rows[t],asset.Par,label);
                    if(b.Player.CurrentTile is TurntableTile)spins++;
                    if(t<asset.Par)
                    {
                        string after=b.Snapshot();b.Undo();rewinds++;Eq(b.Snapshot(),before,label+" full undo");
                        Golden(b,rows[t-1],asset.Par,label+" rewind oracle");b.Move(d);Eq(b.Snapshot(),after,label+" replay");
                    }
                }
                Eq(TestHost.ResultCount,1,group.Key+" exactly one victory result");
                Check(PersonalRouteNotebook.TryRead(b.Data,out var route),group.Key+" committed personal route missing");
                Eq(route.Count,asset.Par,group.Key+" saved the wrong branch after Undo/rollback");
                foreach(var q in rows)
                {
                    Eq(route.GetX(q.Turn),q.X,group.Key+" route card grid X");Eq(route.GetZ(q.Turn),q.Z,group.Key+" route card grid Z");
                    Eq(route.GetBottom(q.Turn),q.Faces[1]-'0',group.Key+" route card bottom face");
                    if(q.Turn==0)continue;
                    var previous=rows[q.Turn-1];Eq(route.GetDirection(q.Turn),q.Input,group.Key+" wrong human command");
                    Eq(route.GetDistance(q.Turn),Math.Abs(q.X-previous.X)+Math.Abs(q.Z-previous.Z),group.Key+" wrong physical span");
                }
                Check(!b.Player.UndoLastMove()&&!b.Player.TryMove(R),group.Key+" committed win remained interactive");
            }
        }
        Check(spins>0,"turntable is not exercised in campaign oracle");
        Console.WriteLine($"PASS: {levels.Length} serialized boards × 2 timing/effects modes; {actualTurns} golden inputs, {rewinds} additional undo/replays, {spins} actual golden turntable landings.");
        Console.WriteLine($"Off-route probes: {probesFall} fall/auto-restores, {probesBlock} hard blocks, {probesWrong} wrong-face switches, {probesGoal} locked exits; {assertions-startAssertions:N0} campaign assertions.");
        Console.WriteLine($"Independent solver branches: {checkedBranches.Values.Sum()} verified ({checkedBranches.GetValueOrDefault("BLOCK")} blocked, {checkedBranches.GetValueOrDefault("RECOVER")} fall recoveries, {checkedBranches.GetValueOrDefault("MOVE")} successful alternatives).");
    }
}
