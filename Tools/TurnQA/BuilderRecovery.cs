// Independent solver-identified losing branches: check recovery, never invent a future solution.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CubeShift.Core;
using CubeShift.LevelDesign;
using CubeShift.Player;
using UnityEngine;

internal static partial class Program
{
    private static bool BuilderRecovery(Board b,LevelBuilder builder,Dictionary<string,Oracle[]> paths,string stage,int number)
    {
        if(!paths.TryGetValue(stage,out var trap))return false;
        string Save()=>string.Join("/",ProgressManager.UnlockedLevel,ProgressManager.LastPlayedLevel,ProgressManager.IsCompleted(number),
            ProgressManager.GetStars(number),ProgressManager.GetBestMoves(number),ProgressManager.GetBestTime(number),
            CampaignPreferences.GetString(PersonalRouteTape.Prefix+number,"-"));
        string stored=Save();var timeline=new List<string>{b.Snapshot()};
        void Apply(Oracle row)
        {
            b.Move(Decode(row.Input));
            Golden(b,row with{Turn=timeline.Count},-1,stage+" losing-branch oracle");
            timeline.Add(b.Snapshot());Eq(Save(),stored,"unwon side branch changed save");
        }
        Golden(b,trap[0],-1,stage+" recovery origin");foreach(var q in trap.Skip(1))Apply(q);
        int count=b.Manager.MoveCount;b.Undo();
        Eq(b.Snapshot(),timeline[^2],stage+" Undo out of losing choice");Eq(Save(),stored,"Undo changed saved progress");
        b.Move(Decode(trap[^1].Input));Eq(b.Snapshot(),timeline[^1],stage+" re-enter losing branch");
        Eq(b.Manager.MoveCount,count,stage+" wrong count after re-entry");
        if(paths.TryGetValue(stage+"/loop",out var loop))
        {
            var approach=paths[stage+"/approach"];Golden(b,approach[0] with{Turn=count},-1,stage+" losing loop start");
            foreach(var q in approach.Skip(1))Apply(q);
            // Read the configured capacity; never shrink it to make this test easier.
            int cap=Math.Clamp((int)typeof(PlayerCubeController).GetField("undoLimit",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(b.Player),1,256);
            int target=timeline.Count+cap+3;
            while(timeline.Count<target)foreach(var q in loop.Skip(1))Apply(q);
            Eq(b.Player.UndoDepth,cap,stage+" long mutable-board history did not cap");
            foreach(var d in Dirs)if(b.Player.WouldFall(d))
                {b.Move(d);Eq(b.Snapshot(),timeline[^1],"failed probe at capacity");Eq(b.Player.UndoDepth,cap,"fall evicted old input");break;}
            for(int i=0;i<cap;i++)
            {
                b.Undo();Eq(b.Snapshot(),timeline[timeline.Count-2-i],stage+" wrapped memento");
                Eq(Save(),stored,"draining history changed saved progression");
            }
            Check(!b.Player.CanUndo&&!b.Player.UndoLastMove()&&b.Manager.MoveCount>0,"history crossed its retained boundary");
        }
        builder.RebuildLevel();Collect(b,builder);TestHost.Tick();
        Golden(b,trap[0],-1,stage+" fresh board after losing branch");Eq(b.Player.UndoDepth,0,stage+" fresh board retained stale history");
        Eq(Save(),stored,"board rebuild changed prior records");return true;
    }
}
