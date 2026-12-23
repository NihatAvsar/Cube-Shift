// Runs the actual controller, progress owner and route persistence. Only the native prefs store is in memory.
using System;
using System.IO;
using System.Collections.Generic;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using CubeShift.Tiles;
using UnityEngine;

internal static partial class Program
{
    // Deliberately not a shipped mechanic: proves a future bent forced chain cannot
    // silently be drawn as a straight line. It still moves normally and can be undone.
    private sealed class TestBend : TileBase
    {
        protected override void HandlePlayerLanded(PlayerCubeController p){p.TryForcedMove(Vector2Int.up);}
    }
    private static void RouteDurability(string[] args)
    {
        string root=FindRoot(args);
        var a=ReadAsset(Path.Combine(root,"Assets/Levels/Level_01.asset"));var prefabs=Prefabs(root);
        Board Begin(bool carry)=>Build(a,prefabs,true,carry);
        void Run(Board b,string inputs){foreach(char c in inputs)b.Move(Decode(c));}
        string Read(Board b)
        {
            Check(PersonalRouteNotebook.TryRead(b.Data,out var record),"earned record missing");
            var dirs=new char[record.Count];for(int i=0;i<dirs.Length;i++)dirs[i]=record.GetDirection(i+1);
            return new string(dirs);
        }
        var first=Begin(false);Check(!PersonalRouteNotebook.TryRead(first.Data,out _),"unearned trace at spawn");
        Run(first,"RLRRUU");Eq(Read(first),"RLRRUU","first actual six-turn path");
        var equal=Begin(true);Run(equal,"RRLRUU");Eq(Read(equal),"RLRRUU","same length displaced first earned route");
        var worse=Begin(true);Run(worse,"RLRLRRUU");Eq(Read(worse),"RLRRUU","slower route displaced better path");
        var best=Begin(true);Run(best,"RRUU");Eq(Read(best),"RRUU","shorter earned route not retained");
        Eq(ProgressManager.GetBestMoves(1),4,"saved progress diverged from saved route");
        var unfinished=Begin(true);Run(unfinished,"RUL");Check(!unfinished.Manager.IsLevelComplete,"unfinished branch unexpectedly won");
        Eq(Read(unfinished),"RRUU","restart/incomplete/fall changed earned route");
        var large=Begin(false);
        for(int i=0;i<516;i++)large.Move((i&1)==0?R:L);Run(large,"RRUU");
        Check(large.Manager.IsLevelComplete&&ProgressManager.GetBestMoves(1)==520,"over-cap real finish lost score");
        Check(!PersonalRouteNotebook.TryRead(large.Data,out _),"above-cap trace was silently truncated into a false solution");
        var capped=Begin(true);for(int i=0;i<516;i++)capped.Move((i&1)==0?R:L);
        for(int i=0;i<10;i++)capped.Undo();Run(capped,"RRUU");
        string saved=Read(capped);
        Eq(saved.Length,510,"Undo back within tape limit failed");Eq(saved[^4..],"RRUU","late branch after tape limit was lost");
        for(int i=0;i<506;i++)Eq(saved[i],i%2==0?'R':'L',"preserved packed history prefix");

        Board Curved(bool winFirst)
        {
            var b=new Board(frame:.2f);var cells=new List<LevelTileEntry>();
            void Cell<T>(int x,int y,LevelTileType kind)where T:TileBase,new()
            {b.Add<T>(x,y);cells.Add(new LevelTileEntry(new Vector2Int(x,y),kind));}
            Cell<NormalTile>(0,0,LevelTileType.Start);Cell<TestBend>(1,0,LevelTileType.Normal);
            if(winFirst)Cell<GoalTile>(1,1,LevelTileType.Goal);else Cell<NormalTile>(1,1,LevelTileType.Normal);
            Cell<NormalTile>(0,1,LevelTileType.Normal);Cell<GoalTile>(0,2,LevelTileType.Goal);
            Set(b.Data,"levelName","Level_01");Set(b.Data,"parMoves",winFirst?1:2);Set(b.Data,"tiles",cells);
            b.Ready();return b;
        }
        var unsupported=Curved(true);unsupported.Move(R);
        Check(unsupported.Manager.IsLevelComplete&&ProgressManager.GetBestMoves(1)==1,"unsupported display shape broke real gameplay");
        Check(!PersonalRouteNotebook.TryRead(unsupported.Data,out _),"bent chain was recorded as straight");
        var branch=Curved(false);branch.Move(R);Eq(branch.Player.CurrentCell,new Vector2Int(1,1),"test bend didn't turn");
        branch.Undo();Run(branch,"UU");Eq(Read(branch),"UU","undoing an unsupported turn did not recover the tape");
    }
}
