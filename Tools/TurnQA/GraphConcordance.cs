// Coverage driver, not a solver. It reads a streamed independent graph and supplies only
// legal public game inputs/undo. After a committed win it starts a fresh authored board.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using CubeShift.Core;
using CubeShift.Player;
using UnityEngine;

internal static partial class Program
{
    private sealed class Coverage
    {
        public long States,Terminals,Edges,Blocks,Recoveries,Moves,Wins,UndoChecks,TransportInputs,TransportUndos,FreshBoards,Checks;
        public int MaxPrefix;
        public void Add(Coverage s)
        {
            States+=s.States;Terminals+=s.Terminals;Edges+=s.Edges;Blocks+=s.Blocks;Recoveries+=s.Recoveries;Moves+=s.Moves;Wins+=s.Wins;
            UndoChecks+=s.UndoChecks;TransportInputs+=s.TransportInputs;TransportUndos+=s.TransportUndos;
            FreshBoards+=s.FreshBoards;Checks+=s.Checks;MaxPrefix=Math.Max(MaxPrefix,s.MaxPrefix);
        }
    }
    private static string Opt(string[] args,string key,string fallback=null)
    {
        int i=Array.IndexOf(args,key);
        if(i<0)return fallback;
        if(i+1>=args.Length)throw new ArgumentException("Missing option value: "+key);
        return args[i+1];
    }
    private static readonly Vector3[] InitialAxes={Vector3.down,Vector3.up,Vector3.left,Vector3.right,Vector3.forward,Vector3.back};
    private static readonly Vector3[] WorldAxes={Vector3.up,Vector3.down,Vector3.forward,Vector3.back,Vector3.left,Vector3.right};

    // This protocol excludes unbounded clock/history lineage from graph identity. We still
    // verify the exact input count and LastMoveDirection bought by this representative path.
    private static string GraphStamp(Board b)
    {
        var c=b.Player.CurrentTile;
        if(c==null)return "<missing floor>";
        return string.Concat(c.GridPosition.x.ToString(CultureInfo.InvariantCulture),",",c.GridPosition.y.ToString(CultureInfo.InvariantCulture),
            ",",c.HeightLevel.ToString(CultureInfo.InvariantCulture),":",b.FacesOfPlayer(),":",
            ((int)b.Manager.CompletedObjectives).ToString(CultureInfo.InvariantCulture),":",Stamp(b));
    }
    private static void GraphGeometry(Board b)
    {
        var tile=b.Player.CurrentTile;
        if(tile==null||!tile.ProvidesFloor)throw new InvalidOperationException("lost actual supporting cell");
        var p=tile.GridPosition;
        if(!Near(b.Player.transform.position,new Vector3(p.x,tile.HeightLevel+.5f,p.y)))throw new Exception("logical and physical position differ");
        var s=b.Faces.CaptureOrientation(); Span<CubeFace> faces=stackalloc CubeFace[]{s.Top,s.Bottom,s.Front,s.Back,s.Left,s.Right};
        var rotation=b.Player.transform.rotation;
        for(int i=0;i<6;i++)
            if(Vector3.Dot(rotation*InitialAxes[(int)faces[i]],WorldAxes[i])<.9999f)throw new Exception("logical and physical cube face differ");
    }
    private static int Lcp(string a,string b){int n=Math.Min(a.Length,b.Length),i=0;while(i<n&&a[i]==b[i])i++;return i;}
    private static bool DrainGraphTurn(Board b)
    {
        bool fell=false;int n=0;
        while(b.Player.IsResolvingTurn)
        {
            fell|=b.Player.IsFalling;
            if(++n>256)throw new TimeoutException("managed turn did not settle within its animation bound");
            TestHost.Tick();
        }
        return fell;
    }

    private static Coverage GraphStage(string root,string file,string name,Dictionary<CubeShift.LevelDesign.LevelTileType,string> prefabs)
    {
        var a=ReadAsset(Path.Combine(root,"Assets","Levels",name+".asset"));
        var stat=new Coverage();var terminalStamps=new HashSet<string>(StringComparer.Ordinal);
        Board board=null;string current="",prefix="",label="";int id=-1;
        void Assert(bool good,string cause){stat.Checks++;if(!good)throw new Exception(cause);}
        void At(string target)
        {
            int common=board==null?0:Lcp(current,target);
            if(board==null||board.Manager.IsLevelComplete||current.Length-common>board.Player.UndoDepth)
            {
                board=Build(a,prefabs,true);
                // Each ordinary roll still runs the production interpolation and landing; this
                // just advances the managed wall clock a quarter second on each scheduler tick.
                TestHost.FrameSeconds=.26f;current="";common=0;stat.FreshBoards++;
            }
            for(int k=current.Length;k>common;k--)
            {
                Assert(board.Player.UndoLastMove(),"legal transport undo unavailable");stat.TransportUndos++;
            }
            for(int k=common;k<target.Length;k++)
            {
                Assert(board.Player.TryMove(Decode(target[k])),"representative prefix input rejected");
                Assert(!DrainGraphTurn(board)&&!board.Manager.IsLevelComplete&&board.Manager.MoveCount==k+1,"representative prefix fell/won/miscounted");
                stat.TransportInputs++;
            }
            current=target;
        }
        void State(string expected,int moves,Vector2Int last)
        {
            string actual=GraphStamp(board);
            if(actual!=expected)throw new Exception($"state mismatch: got {actual}, expected {expected}");
            Assert(board.Manager.MoveCount==moves,"wrong move count");
            Assert(board.Player.LastMoveDirection==last,"wrong previous direction");
            GraphGeometry(board);
        }

        using var src=File.OpenRead(file);
        using Stream data=file.EndsWith(".gz",StringComparison.OrdinalIgnoreCase)?new GZipStream(src,CompressionMode.Decompress):src;
        using var reader=new StreamReader(data);
        string header=reader.ReadLine();
        if(header!="id\tprefix\tanchor\tU\tR\tD\tL")throw new FormatException("Unexpected graph header: "+header);
        string line;int? firstId=null;
        while((line=reader.ReadLine())!=null)
        {
            if(string.IsNullOrWhiteSpace(line))continue;
            string[] cols=line.Split('\t');
            try
            {
                Assert(cols.Length==7,"malformed seven-column graph row");
                id=I(cols[0]);firstId??=id;Assert(id==firstId.Value+stat.States,"skipped or duplicated vertex id");
                prefix=cols[1]=="-"?string.Empty:cols[1];stat.MaxPrefix=Math.Max(stat.MaxPrefix,prefix.Length);
                string anchor=cols[2];label="prefix";
                At(prefix);
                Vector2Int last=prefix.Length==0?Vector2Int.zero:Decode(prefix[^1]);
                State(anchor,prefix.Length,last);
                Assert(board.Player.CanReceiveInput,"anchor is not an interactive nonterminal state");
                string before=board.Snapshot();
                // Winning input commits progress and must not be rewound. Test those edges last.
                // A second winning edge reconstructs the same prefix from a real fresh spawn.
                for(int pass=0;pass<2;pass++)for(int ix=0;ix<4;ix++)
                {
                    string edge=cols[3+ix];int sep=edge.IndexOf('|');Assert(sep>=0,"edge has no action separator");
                    string action=edge[..sep];bool win=action=="WIN";if(win!=(pass==1))continue;
                    if(board==null)At(prefix);
                    Vector2Int dir=Decode("URDL"[ix]);label="URDL"[ix]+"/"+action;
                    string expected=edge[(sep+1)..];if(expected=="=")expected=anchor;
                    int depth=board.Player.UndoDepth,serial=board.Player.RewindSerial;
                    bool accepted=board.Player.TryMove(dir);
                    if(action=="BLOCK")
                    {
                        Assert(!accepted&&board.Player.CanReceiveInput,"BLOCK was accepted or locked input");
                        State(expected,prefix.Length,last);Assert(board.Player.UndoDepth==depth&&board.Player.RewindSerial==serial,"blocked input changed history or rewound");
                        Assert(board.Snapshot()==before,"blocked input changed mutable world");stat.Blocks++;
                    }
                    else
                    {
                        Assert(accepted&&!board.Player.CanReceiveInput,"expected accepted input was blocked or unlocked");
                        bool fell=DrainGraphTurn(board);
                        switch(action)
                        {
                            case "RECOVER":
                                Assert(fell&&board.Player.CanReceiveInput&&!board.Manager.IsLevelComplete,"recovery did not actually fall and return");
                                State(expected,prefix.Length,last);
                                Assert(board.Player.RewindSerial==unchecked(serial+1)&&board.Player.UndoDepth==depth&&board.Snapshot()==before,
                                    "fall discarded history, changed tile state, or didn't signal rewind");
                                stat.Recoveries++;break;
                            case "MOVE":
                                Assert(!fell&&board.Player.CanReceiveInput&&!board.Manager.IsLevelComplete,"nonterminal move unexpectedly won/failed");
                                State(expected,prefix.Length+1,dir);
                                Assert(board.Player.UndoLastMove(),"settled move not reversible");State(anchor,prefix.Length,last);
                                Assert(board.Snapshot()==before,"undo did not restore full source world (including colliders/renderers)");
                                Assert(board.Player.UndoDepth==Math.Min(depth,95),"unexpected bounded history after branch undo");
                                stat.Moves++;stat.UndoChecks++;break;
                            case "WIN":
                                Assert(!fell&&board.Manager.IsLevelComplete&&TestHost.ResultCount==1,"winning input not committed");
                                Assert(PersonalRouteNotebook.TryRead(board.Data,out var route)&&route.Count==prefix.Length+1,"winning prefix was not recorded");
                                for(int n=0;n<prefix.Length;n++)Assert(route.GetDirection(n+1)==prefix[n],"stored route did not follow the input prefix");
                                Assert(route.GetX(route.Count)==board.Player.CurrentCell.x&&route.GetZ(route.Count)==board.Player.CurrentCell.y&&
                                    route.GetBottom(route.Count)==(int)board.Player.BottomFace,"stored winning boundary differs from the board");
                                State(expected,prefix.Length+1,dir);
                                Assert(!board.Player.CanUndo&&!board.Player.UndoLastMove()&&!board.Player.TryMove(dir),"completed run accepted more input");
                                terminalStamps.Add(GraphStamp(board)+"|"+dir.x+","+dir.y);
                                board=null;current="";stat.Wins++;break;
                            default:throw new FormatException("Unrecognized graph action "+action);
                        }
                    }
                    stat.Edges++;
                }
                stat.States++;
            }
            catch(Exception ex)
            {
                throw new Exception($"Graph {name}, representative {id}, prefix '{prefix}', {label}: "+ex.Message,ex);
            }
        }
        stat.Terminals=terminalStamps.Count;
        Assert(stat.States>0&&stat.Edges==4*stat.States,"incomplete graph sweep");
        return stat;
    }

    private static int GraphMain(string[] args)
    {
        string root=FindRoot(args), from=Opt(args,"--graph");
        int low=I(Opt(args,"--from","1")),high=I(Opt(args,"--to","50"));
        if(low<1||high>CampaignRules.LevelCount||low>high)throw new ArgumentOutOfRangeException("stage range");
        string single=File.Exists(from)?Path.GetFullPath(from):null;string dir=single==null?Path.GetFullPath(from):Path.GetDirectoryName(single);
        if(single!=null)
        {
            string n=Path.GetFileName(single).Split('.')[0];int k=CampaignRules.SceneNumber(n);
            if(k==0)throw new FormatException("File must be named Level_XX.tsv or .tsv.gz");
            if(k<low||k>high)throw new ArgumentException("Single input outside requested stage range");
            low=high=k;
        }
        // Compare measured source/terminal/action counts with the independent export, not
        // just with the number of rows read. This rejects accidentally shortened fixtures.
        var manifests=new Dictionary<string,string[]>(StringComparer.Ordinal);
        foreach(string path in Directory.EnumerateFiles(dir,"graph-summary-*.tsv").OrderBy(x=>x,StringComparer.Ordinal))
            foreach(var record in File.ReadLines(path).Skip(1).Where(x=>!string.IsNullOrWhiteSpace(x)))
            {
                string[] cols=record.Split('\t');
                if(cols.Length<8)throw new FormatException("Incomplete graph manifest row: "+record);
                if(manifests.TryGetValue(cols[0],out var prior)&&!prior.Take(8).SequenceEqual(cols.Take(8)))
                    throw new FormatException("Conflicting graph manifests: "+cols[0]);
                manifests[cols[0]]=cols;
            }
        var prefabs=Prefabs(root);var all=new Coverage();var watch=Stopwatch.StartNew();
        for(int k=low;k<=high;k++)
        {
            string name=$"Level_{k:00}",p=single??Path.Combine(dir,name+".tsv.gz");
            if(single==null&&!File.Exists(p))p=Path.Combine(dir,name+".tsv");
            if(!File.Exists(p))throw new FileNotFoundException("Generate one complete graph per selected stage",p);
            var sw=Stopwatch.StartNew();var part=GraphStage(root,p,name,prefabs);all.Add(part);
            if(!manifests.TryGetValue(name,out var m))throw new FileNotFoundException("Missing independent count manifest for "+name);
            long[] counts={part.States,part.Terminals,part.Blocks,part.Recoveries,part.Moves,part.Wins,part.MaxPrefix};
            for(int i=0;i<counts.Length;i++)if(counts[i]!=long.Parse(m[i+1],CultureInfo.InvariantCulture))
                throw new InvalidOperationException($"{name} graph manifest disagreement, index {i+1}: actual {counts[i]}, expected {m[i+1]}");
            Console.WriteLine($"{name}: PASS {part.States:N0} nonterminal + {part.Terminals:N0} terminal states / {part.Edges:N0} directional edges; {part.Wins:N0} wins; {sw.Elapsed.TotalSeconds:0.00}s");
        }
        Console.WriteLine($"PASS stage {low:00}..{high:00}: {all.States:N0} distinct nonterminal representatives, {all.Edges:N0}/{all.States*4:N0} edges; {all.Blocks:N0} BLOCK, {all.Recoveries:N0} RECOVER, {all.Moves:N0} MOVE + Undo, {all.Wins:N0} committed WIN.");
        Console.WriteLine($"Distinct winning states: {all.Terminals:N0}; stage-by-stage state/action counts match the independent manifest.");
        Console.WriteLine($"Travel: {all.FreshBoards:N0} fresh boards, {all.TransportInputs:N0} legitimate prefix inputs, {all.TransportUndos:N0} prefix undos, max prefix {all.MaxPrefix}. Elapsed {watch.Elapsed.TotalSeconds:0.00}s. Managed actual-source harness; no Unity player, rendering or hardware claim.");
        return 0;
    }
}
