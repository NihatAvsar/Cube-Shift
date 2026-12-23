// Real player-owned route readback. Never seeds a score, installs a trace,
// writes a PlayerPrefs key, teleports a cube or calls a goal itself.
using System;
using System.Collections.Generic;
using System.Linq;
using CubeShift.Core;
using CubeShift.LevelDesign;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CubeShift.EditorTools
{
    public static partial class CampaignQAReplay
    {
        private enum PersonalPass { Fresh, FirstLong, NeedOptimal, Optimal, NeedSlower, Slower, Done }
        private static PersonalPass personalPass;
        private static List<Expected> extraPath;
        private static int extraCursor, personalStages, personalMoves, personalRolls;

        // Return only a detached readback. The Oracle is independently generated;
        // it checks what the game stored, it is never passed into its progress API.
        private static PersonalRouteRecord AssertStored(LevelData source, List<Expected> path)
        {
            Check(PersonalRouteNotebook.TryRead(source, out var record) && record != null,
                source.LevelName + ": earned personal route missing");
            Check(record.Count == path.Count-1, source.LevelName + ": saved route count");
            for (int i=0;i<path.Count;i++)
            {
                Expected e=path[i];
                int dx=i==0?0:e.x-path[i-1].x, dz=i==0?0:e.z-path[i-1].z;
                int span=Math.Abs(dx)+Math.Abs(dz);
                if (i>0) Check(span>0 && Vector(e.input)*span==new Vector2Int(dx,dz),
                    source.LevelName+": independent step not a straight physical span at "+i);
                Check(record.GetX(i)==e.x && record.GetZ(i)==e.z && record.GetDirection(i)==e.input &&
                    record.GetBottom(i)==e.faces[1]-'0' && record.GetDistance(i)==span,
                    $"{source.LevelName} saved boundary {i}: got {record.GetDirection(i)} to ({record.GetX(i)},{record.GetZ(i)}), bottom {record.GetBottom(i)}, distance {record.GetDistance(i)}; expected {e.input} to ({e.x},{e.z}), bottom {e.faces[1]}, distance {span}");
            }
            return record;
        }

        private static void CheckNoPersonal()
        {
            Check(!PersonalRouteNotebook.TryRead(data,out var unseen) && unseen==null,
                data.LevelName+": fresh or unfinished stage exposed a player route");
        }

        private static void CheckPendingPersonal()
        {
            if (manager.IsLevelComplete) return;
            if (level==1 && (personalPass==PersonalPass.NeedOptimal||personalPass==PersonalPass.Optimal))
                AssertStored(data,extraPath);
            else if (level==1 && (personalPass==PersonalPass.NeedSlower||personalPass==PersonalPass.Slower))
                AssertStored(data,expected);
            else CheckNoPersonal();
        }

        private static Expected CopyExpected(Expected e,char dir,int turn) => new Expected {
            turn=turn,input=dir,x=e.x,z=e.z,completed=e.completed,faces=e.faces,dynamic=e.dynamic };

        // This deliberately earns a legitimate ribbon with MORE than par on its
        // very first clear. Returning the designer's solution for any cleared
        // stage would pass a naive replay test but fails this readback.
        private static List<Expected> LongerOpening()
        {
            Check(expected.Count>=3 && expected[1].completed==0 && expected[1].dynamic==expected[0].dynamic,
                "stage 1 detour requires a reversible opening on ordinary floor");
            char first=expected[1].input;
            char back=first switch { 'U'=>'D','D'=>'U','R'=>'L','L'=>'R',_=>throw new FormatException() };
            var path=new List<Expected>{CopyExpected(expected[0],'-',0),CopyExpected(expected[1],first,1),
                CopyExpected(expected[0],back,2)};
            for(int i=1;i<expected.Count;i++) path.Add(CopyExpected(expected[i],expected[i].input,i+2));
            return path;
        }

        private static bool BeginPersonalPass()
        {
            if(level!=1) return false;
            if(personalPass==PersonalPass.NeedOptimal)
            {
                AssertStored(data,extraPath);
                personalPass=PersonalPass.Optimal;
                return false;
            }
            if(personalPass!=PersonalPass.Fresh && personalPass!=PersonalPass.NeedSlower) return false;
            if(personalPass==PersonalPass.Fresh)
            {
                CheckNoPersonal(); extraPath=LongerOpening(); personalPass=PersonalPass.FirstLong;
            }
            else
            {
                AssertStored(data,expected);
                if (!SessionState.GetBool(Key+"skipAtlas",false))
                {
                    var before=new Snapshot(); var prev=new SaveRecord();
                    CampaignMenuQA.VerifyPersonalRouteNotebook();
                    before.AssertRestored("read-only real best route viewer"); prev.AssertUnchanged();
                    AssertStored(data,expected);
                }
                personalPass=PersonalPass.Slower;
            }
            diagnosticCase=personalPass==PersonalPass.FirstLong?"personally earned noncanonical first clear":"longer clear must preserve S ribbon";
            extraCursor=0; Enter(Phase.PersonalSend); return true;
        }

        private static void RunPersonalSend()
        {
            Check(extraCursor+1<extraPath.Count,"overran personal-route exercise");
            Send(extraPath[extraCursor+1],Phase.PersonalSettled);
        }

        private static void FinishPersonalStep()
        {
            extraCursor++;
            Expected e=extraPath[extraCursor];
            AssertBoard(e);
            Check(player.LastMoveDirection==Vector(e.input),"wrong live direction during personal replay");
            if(extraCursor+1<extraPath.Count)
            {
                Check(!manager.IsLevelComplete,"personal route completed prematurely");
                Enter(Phase.PersonalSend); return;
            }
            Check(manager.IsLevelComplete && !player.CanUndo && !player.CanReceiveInput,
                "personal-route test needs a real, locked victory");
            bool first=personalPass==PersonalPass.FirstLong;
            Check(first||personalPass==PersonalPass.Slower,"unexpected personal trial");
            int grade=CampaignRules.Grade(extraCursor,data.ParMoves);
            var result=Object.FindAnyObjectByType<CampaignResultView>();
            var label=result!=null ? result.GetComponentsInChildren<TMP_Text>().SingleOrDefault(t=>t.name=="Grade") : null;
            Check(grade<3 && label!=null && label.text==(grade==2?"A":"B"),"real slower scorecard is missing or claims S");
            Check(ProgressManager.IsCompleted(1) && ProgressManager.UnlockedLevel==2 &&
                ProgressManager.LastPlayedLevel==2 && ProgressManager.GetStars(1)==(first?grade:3) &&
                ProgressManager.GetBestMoves(1)==(first?extraCursor:data.ParMoves),"longer clear changed the wrong scoring record");
            AssertStored(data,first?extraPath:expected);
            if(first)
            {
                personalPass=PersonalPass.NeedOptimal;
                Check(ClickButton("Retry",true),"first real scorecard Retry missing"); PrepareStage();
            }
            else
            {
                personalPass=PersonalPass.Done; AdvanceFromActualScorecard();
            }
        }

        private static void CheckCanonicalPersonalAndCopies()
        {
            var earned=AssertStored(data,expected);
            personalStages++;personalMoves+=earned.Count;
            for(int i=1;i<=earned.Count;i++) personalRolls+=earned.GetDistance(i);

            var scratch=Object.Instantiate(data);
            scratch.hideFlags=HideFlags.HideAndDontSave;
            try
            {
                // The real stored path is not removed simply because a different
                // version of this stage was inspected. No asset edits, prefs writes,
                // gameplay state mutation or artificial completions.
                var serialized=new SerializedObject(scratch);
                var hint=serialized.FindProperty("playerHintTr");
                Check(hint!=null,"missing localized LevelData hint");
                hint.stringValue+=" (QA translation only)";serialized.ApplyModifiedPropertiesWithoutUndo();
                AssertStored(scratch,expected);
                var entries=serialized.FindProperty("tiles");
                Check(entries!=null&&entries.arraySize>0,"missing serialized tiles");
                var height=entries.GetArrayElementAtIndex(0).FindPropertyRelative("heightLevel");
                Check(height!=null,"missing floor height"); height.intValue++;serialized.ApplyModifiedPropertiesWithoutUndo();
                Check(!PersonalRouteNotebook.TryRead(scratch,out var stale)&&stale==null,
                    "altered floor with the same stage ID exposed a stale personal route");
            }
            finally { Object.DestroyImmediate(scratch); }
            AssertStored(data,expected);

            // Damaged copies of an actually earned, already read record: pass
            // them ONLY to the public decoder, never to the preferences store.
            var duplicate=new PersonalRouteTape();duplicate.Reset(earned.GetX(0),earned.GetZ(0));
            for(int i=1;i<=earned.Count;i++)
            {
                var dir=Vector(earned.GetDirection(i));
                duplicate.Append(dir.x,dir.y,earned.GetX(i-1),earned.GetZ(i-1),
                    earned.GetX(i),earned.GetZ(i),earned.GetBottom(i));
            }
            ulong layout=PersonalRouteNotebook.LayoutTag(data);
            Check(duplicate.TryEncode(layout,out string text) && PersonalRouteRecord.TryDecode(text,layout,earned.Count,
                earned.GetX(0),earned.GetZ(0),out var clean) && clean.Count==earned.Count,"detached route copy did not decode");
            string damaged=text.Substring(0,text.Length-1)+"!";
            Check(!PersonalRouteRecord.TryDecode(text.Substring(0,text.Length-1),layout,earned.Count,
                earned.GetX(0),earned.GetZ(0),out _) && !PersonalRouteRecord.TryDecode(damaged,layout,earned.Count,
                earned.GetX(0),earned.GetZ(0),out _),"damaged personal route accepted by the ordinary decoder");
        }
        // Counts are derived from the independent file for the chosen range,
        // not from the number of scenes the runner happened to visit.
        private static string PersonalCoverageError()
        {
            int first=SessionState.GetInt(Key+"from",1);
            int desiredStages=last-first+1,moves=0,rolls=0;
            for(int n=first;n<=last;n++)
            {
                var name="Level_"+n.ToString("00",System.Globalization.CultureInfo.InvariantCulture);
                if(oracle==null||!oracle.TryGetValue(name,out var path)||path.Count<2)
                    return "missing independent route for completed range: "+name;
                moves+=path.Count-1;
                for(int i=1;i<path.Count;i++)
                    rolls+=Math.Abs(path[i].x-path[i-1].x)+Math.Abs(path[i].z-path[i-1].z);
            }
            if(levelsPassed!=desiredStages||personalStages!=desiredStages||personalMoves!=moves||personalRolls!=rolls)
                return $"incomplete qualified range: expected {desiredStages} stages, {moves} saved commands, {rolls} physical cells; got {levelsPassed}/{personalStages}/{personalMoves}/{personalRolls}";
            if(first==1&&personalPass!=PersonalPass.Done) return "missing first/shorter/worse personal route sequence";
            return null;
        }

    }
}
