// Test the *interiors* of real production turns, not just the settled graph.
// No tile state is injected. Every interrupted move is launched from a legally reached
// certified prefix; the restore being tested comes solely from the actor's real lifecycle.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CubeShift.Core;
using CubeShift.Tiles;
using UnityEngine;

internal static partial class Program
{
    private readonly record struct Window(char Direction,bool Recovers,int Frames);
    private static int CountUntilSettled(Board b,Vector2Int d,string label)
    {
        Check(b.Player.TryMove(d),label+" voluntary seed rejected");int ticks=0;
        while(b.Player.IsResolvingTurn){if(++ticks>520)throw new Exception("unfinished seed "+label);TestHost.Tick();}
        return ticks;
    }

    private static int InFlightCampaign(string[] args)
    {
        string root=FindRoot(args);var prefabs=Prefabs(root);
        var routes=File.ReadLines(Path.Combine(root,"Tools/CampaignQA/turns.tsv")).Skip(1)
            .Where(s=>s.Length>0).Select(s=>s.Split('\t')).GroupBy(s=>s[0]).OrderBy(g=>g.Key).ToArray();
        var alternatives=File.ReadLines(Path.Combine(root,"Tools/CampaignQA/probes.tsv")).Skip(1)
            .Where(s=>s.Length>0).Select(s=>s.Split('\t')).Where(c=>c[3]=="RECOVER")
            .ToLookup(c=>(c[0],I(c[1])),c=>c[2][0]);
        int beforeAssertions=assertions,cuts=0,commands=0,failedCommands=0,falls=0,forces=0,yaws=0,receipts=0;
        foreach(var route in routes)
        {
            var rows=route.Where(c=>I(c[1])>0).Select(c=>new Oracle(I(c[1]),c[2][0],I(c[3]),I(c[4]),c[5],I(c[6]),c[7])).ToArray();
            var asset=ReadAsset(Path.Combine(root,"Assets/Levels",route.Key+".asset"));
            var windows=new List<Window>[rows.Length];var guide=Build(asset,prefabs,false);
            // Measure the true number of yielded production frames on a normal independent
            // run first. A winning command is never forcibly reopened or mutated afterward.
            for(int i=0;i<rows.Length;i++)
            {
                var row=rows[i];windows[i]=new List<Window>();string prior=guide.Snapshot();
                foreach(char d in alternatives[(route.Key,i)])
                {
                    int ticks=CountUntilSettled(guide,Decode(d),route.Key+" natural fall");
                    Eq(guide.Snapshot(),prior,"independent fall seed is not reversible");
                    windows[i].Add(new Window(d,true,ticks));failedCommands++;
                }
                int frames=CountUntilSettled(guide,Decode(row.Input),route.Key+" natural winning prefix");
                Golden(guide,row,rows.Length,route.Key+" independent timing seed");windows[i].Add(new Window(row.Input,false,frames));commands++;
            }
            var b=Build(asset,prefabs,false);int stage=b.Manager.LevelNumber;
            for(int i=0;i<rows.Length;i++)
            {
                var row=rows[i];string original=b.Snapshot();var at=b.Player.transform.position;var rot=b.Player.transform.rotation;
                var from=b.Player.CurrentTile;int depth=b.Player.UndoDepth;
                foreach(var edge in windows[i])
                {
                    var d=Decode(edge.Direction);
                    for(int cut=0;cut<edge.Frames;cut++)
                    {
                        int previousSerial=b.Player.RewindSerial;
                        Check(b.Player.TryMove(d),"interruption seed rejected");for(int frame=0;frame<cut;frame++)TestHost.Tick();
                        if(!b.Player.IsResolvingTurn||b.Manager.IsLevelComplete)
                            throw new Exception($"{route.Key} turn {i+1} {edge.Direction} settled before precommit frame {cut}/{edge.Frames}");
                        bool inFall=b.Player.IsFalling;if(inFall)falls++;
                        else if(b.Player.CurrentTile is TurntableTile && b.Player.CurrentTile!=from)yaws++;
                        else if((b.Player.CurrentTile==null||b.Player.CurrentTile is IceTile or JumpTile)&&b.Player.CurrentTile!=from)forces++;
                        int interruption=cuts++%3;string active=b.Snapshot();var pauseAt=b.Player.transform.position;
                        var up=b.Player.transform.rotation*Vector3.up;var front=b.Player.transform.rotation*Vector3.forward;
                        float clock=b.Manager.ElapsedSeconds;
                        void Freeze(bool stop)
                        {
                            if(interruption==0){if(stop)b.Player.CancelBufferedInput();Time.timeScale=stop?0:1;return;}
                            string hook=interruption==1?"OnApplicationFocus":"OnApplicationPause";
                            AppEvent(b.Player,hook,interruption==1?!stop:stop);AppEvent(b.Manager,hook,interruption==1?!stop:stop);
                        }
                        Freeze(true);TestHost.Tick();TestHost.Tick();
                        Eq(b.Snapshot(),active,"motion advanced during interruption");
                        Check(Near(pauseAt,b.Player.transform.position)&&Near(up,b.Player.transform.rotation*Vector3.up)&&
                            Near(front,b.Player.transform.rotation*Vector3.forward),"visual transform advanced during interruption");
                        Check(Math.Abs(b.Manager.ElapsedSeconds-clock)<.001f&&b.Player.IsResolvingTurn&&
                            !b.Manager.IsLevelComplete,"clock or result advanced during interruption");
                        Freeze(false);b.Player.gameObject.SetActive(false);TestHost.Lifecycle(b.Player,"OnDisable");
                        TestHost.Tick();b.Player.gameObject.SetActive(true);TestHost.Lifecycle(b.Player,"OnEnable");
                        Check(b.Player.CanReceiveInput&&!b.Player.IsResolvingTurn&&!b.Player.IsFalling&&
                            b.Player.CurrentTile==from&&b.Player.UndoDepth==depth&&b.Player.RewindSerial==previousSerial+1,
                            $"{route.Key} turn {row.Turn} frame {cut} did not restore the original transaction");
                        Eq(b.Snapshot(),original,"restored logical and mutable state");
                        Check(Near(at,b.Player.transform.position)&&Near(rot*Vector3.up,b.Player.transform.rotation*Vector3.up)&&
                            Near(rot*Vector3.forward,b.Player.transform.rotation*Vector3.forward),"restored visual pose");
                        Check(!ProgressManager.IsCompleted(stage)&&ProgressManager.GetBestMoves(stage)==0&&
                            !PersonalRouteNotebook.TryRead(b.Data,out _),"interruption published an unearned result");
                    }
                }
                CountUntilSettled(b,Decode(row.Input),route.Key+" post-interruption replay");
                Golden(b,row,rows.Length,route.Key+" post-interruption reachable state");
            }
            Check(PersonalRouteNotebook.TryRead(b.Data,out var kept)&&kept.Count==rows.Length&&
                string.Concat(Enumerable.Range(1,kept.Count).Select(n=>kept.GetDirection(n)))==new string(rows.Select(r=>r.Input).ToArray()),
                route.Key+" canceled partial movements polluted the final awarded route");
            receipts++;
        }
        Eq(receipts,CampaignRules.LevelCount,"missing interruption stages");
        Check(falls>0&&forces>0&&yaws>0,"test did not observe all intermediate mechanics");
        Console.WriteLine($"PASS: {cuts:N0} pre-commit 60 Hz sample boundaries across {commands:N0} certified commands and {failedCommands} off-route falls on {receipts} stages. Each paused without advancing pose/domain/time, then survived actual-source actor deactivation/reactivation and replayed to an earned final route.");
        Console.WriteLine($"Observed interiors: {falls:N0} falling, {forces:N0} automatic-roll/airborne, {yaws:N0} turntable samples; {assertions-beforeAssertions:N0} assertions. Managed lifecycle clock; not a native/mobile timing claim.");
        return 0;
    }
}
