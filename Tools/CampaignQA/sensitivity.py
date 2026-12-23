#!/usr/bin/env python3
"""Does the independent graph reject deliberately wrong *production C#* rules?

Builds a private temporary copy of TurnQA and only the production files it
references. Never edits shipping code/assets or their build outputs. A compile
failure, missing input, unrelated exception, timeout, or surviving wrong rule is
a gate FAILURE. Only an identified gameplay witness from an unchanged oracle
counts as detection. One compiler (and one graph process) at a time.
"""
from __future__ import annotations
import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET
from dataclasses import dataclass

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent


@dataclass(frozen=True)
class Mutant:
    key: str
    stage: int
    file: str
    before: str
    after: str
    meaning: str


PLAYER="Player/PlayerCubeController.cs"
MANAGER="Core/LevelManager.cs"
CASES=(
    Mutant("objective-mask",9,MANAGER,"(completedObjectives & activeLevel.RequiredObjectives) == activeLevel.RequiredObjectives",
           "activeLevel != null","Let an early exit win without its objectives."),
    Mutant("bottom-vs-top",3,"Tiles/ButtonTile.cs","RequiredFace.Matches(player.BottomFace)",
           "RequiredFace.Matches(player.FaceTracker.CurrentTopFace)","Read the top instead of the arriving bottom face."),
    Mutant("forced-roll-orientation",6,PLAYER,"faceTracker.Roll(motion.Direction);",
           "if (land) faceTracker.Roll(motion.Direction);","Drop the intermediate physical rotation of a jump."),
    Mutant("ice-direction",5,"Tiles/IceTile.cs","TryForcedMove(player.LastMoveDirection)",
           "TryForcedMove(Vector2Int.down)","Always slide south instead of following entry."),
    Mutant("jump-skips-floor",6,"Tiles/JumpTile.cs","Mathf.Max(2, jumpDistance), false)",
           "Mathf.Max(2, jumpDistance), true)","Evaluate intermediate jump cells as ordinary landings."),
    Mutant("automatic-cost",5,PLAYER,"queued = new Motion { Direction = dir, Steps = count",
           "levelManager?.RegisterMove(); queued = new Motion { Direction = dir, Steps = count",
           "Charge every automatic continuation as a manual input."),
    Mutant("bridge-credit",13,"Tiles/PressurePlateTile.cs","RegisterObjective(LevelObjective.PressurePlate);",
           "RegisterObjective(LevelObjective.PressurePlate | LevelObjective.ToggleBridge);",
           "Award bridge traversal for pressing its plate."),
    Mutant("inverse-bridge",16,"Tiles/ToggleBridgeTile.cs","SetActiveState(!isActive);",
           "SetActiveState(true);","Activate instead of toggling the linked bridge."),
    Mutant("single-use-plate",30,"Tiles/PressurePlateTile.cs","(singleUse && hasBeenUsed) || ",
           "","Allow a spent single-use switch to retrigger."),
    Mutant("inactive-bridge",14,"Tiles/ToggleBridgeTile.cs","base.CanPlayerEnter(player) && isActive",
           "base.CanPlayerEnter(player)","Let a player enter an inactive bridge."),
    Mutant("tier-wall",17,PLAYER,"1.01f * tileSize || !floor.CanEnter",
           "2.01f * tileSize || !floor.CanEnter","Allow walking across a two-tier cliff."),
    Mutant("void-vs-block",1,PLAYER,"if (floor == null) return true;",
           "if (floor == null) return false;","Silently reject a hole instead of falling and rewinding."),
    Mutant("red-regeneration",9,"Tiles/BreakableTile.cs","if (state == JustCollapsed) state = Absent;",
           "if (state == JustCollapsed) RestoreTurnState(Solid);","Restore red floor one manual turn too early."),
    Mutant("fuse-on-landing",11,"Tiles/OneTimeTile.cs","if (!isBroken) hasBeenSteppedOn = true;",
           "if (!isBroken) { hasBeenSteppedOn = true; BreakTile(); }","Destroy a fuse on entry rather than departure."),
    Mutant("turntable-chirality",28,PLAYER,"faceTracker.TurnClockwise();",
           "for (int n=0;n<3;n++) faceTracker.TurnClockwise();","Turn the logical rotor counterclockwise."),
    Mutant("undo-flags",2,MANAGER,"completedObjectives = objectives;",
           "completedObjectives |= objectives;","Keep newly earned flags after Undo."),
    Mutant("undo-direction",1,PLAYER,"lastMoveDirection = pose.LastDirection;",
           "lastMoveDirection = Vector2Int.zero;","Lose the restored entry direction on fall/Undo."),
    Mutant("undo-world",2,"Player/CubeTurnHistory.cs","tiles[i].RestoreTurnState(frame.TileStates[i]);",
           "tiles[i].RestoreTurnState(tiles[i].CaptureTurnState());","Restore the cube but leave the switch/door changed."),
)


class GuardError(RuntimeError): pass


def run(args,home,timeout):
    env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
             DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1", DOTNET_CLI_HOME=str(home),
             DOTNET_CLI_FORCE_UTF8_ENCODING="1", DOTNET_CLI_UI_LANGUAGE="en-US",
             NUGET_PACKAGES=str(home/"packages"), DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1")
    return subprocess.run([str(x) for x in args],cwd=home,env=env,stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT,text=True,encoding="utf-8",errors="replace",timeout=timeout)


def require_ok(result,what):
    if result.returncode!=0: raise GuardError(f"{what}: exit {result.returncode}\n{result.stdout[-2500:]}")


def copy_host(home):
    original=ROOT/"Tools/TurnQA/TurnQA.csproj"
    host=home/"Tools/TurnQA";host.mkdir(parents=True)
    for source in original.parent.glob("*.cs"): shutil.copy2(source,host/source.name)
    tree=ET.parse(original);group=tree.find("PropertyGroup")
    ET.SubElement(group,"StartupObject").text="WitnessGuardEntry"
    for item in tree.iter("Compile"):
        location=item.get("Include")
        if not location: continue
        # Only sources already named by the runtime-linked host, never arbitrary repository content.
        sources=sorted(original.parent.glob(location))
        if not sources: raise GuardError("empty production source pattern: "+location)
        for source in sources:
            source=source.resolve()
            rel=source.relative_to(ROOT/"Assets/Scripts")
            dest=home/"Assets/Scripts"/rel
            dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source,dest)
    (host/"WitnessGuardEntry.cs").write_text("""using System;
internal static class WitnessGuardEntry {
    public static int Main(string[] args) {
        try { return Program.Main(args); }
        catch(Exception ex) { Console.Error.WriteLine("GRAPH_REJECT "+ex.Message); return 78; }
    }
}
""", encoding="utf-8", newline="\n")
    tree.write(host/original.name,encoding="utf-8",xml_declaration=True)
    # All references come from the local SDK; there should be no package feed/network fallback.
    (home/"NuGet.Config").write_text('<configuration><packageSources><clear/></packageSources></configuration>', encoding="utf-8", newline="\n")
    return host/original.name,host/"bin/Release/net10.0/TurnQA.dll"


def build(dotnet,project,home,timeout,restore):
    cmd=[dotnet,"build",project,"-c","Release","--nologo","-m:1","-v:q","-p:UseSharedCompilation=false"]
    if not restore: cmd+=["--no-restore","-t:Rebuild"]
    require_ok(run(cmd,home,timeout),"mutated host build" if not restore else "unchanged host build")


def table(results):
    lines=["# Differential gate sensitivity", "",
           "Every row starts from a **temporary copy of production C#**. Exactly one plausible rule change is applied and compiled. "
           "The listed real player-input witness is the first rejection by the unchanged independent state graph. "
           "The unmodified source passes the same stage graphs first. This is mutation-test evidence for the listed faults, not a general bug-detection percentage or a Unity engine/playthrough.", "",
           "Reproduce: `python3 -B Tools/CampaignQA/sensitivity.py` with .NET 10 on PATH. "
           "`--graph-dir` accepts earlier complete shards; default generation stays outside the project.", "",
           "| Wrong rule | Stage | Actual input to representative | Probed action |",
           "|:---|:---|:---|:---|"]
    for c,prefix,action in results:
        lines.append(f"| {c.meaning} | {c.stage:02d} | `{prefix or '(spawn)'}` | `{action}` |")
    return "\n".join(lines)+"\n"


def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--dotnet",default=shutil.which("dotnet"),help="local .NET 10 executable")
    p.add_argument("--graph-dir",type=Path,help="complete independent shards (default: regenerate in temporary directory)")
    p.add_argument("--only",help="comma-separated case keys for a small CI shard")
    p.add_argument("--list",action="store_true")
    p.add_argument("--timeout",type=int,default=100,help="seconds per build or stage process")
    p.add_argument("--report",type=Path,help="optional stable Markdown witness table")
    p.add_argument("--verify",action="store_true",help="compare existing --report without writing")
    a=p.parse_args(argv)
    if a.list:
        for m in CASES: print(m.key,m.stage,m.meaning,sep="\t")
        return 0
    try:
        want=set(a.only.split(",")) if a.only else {m.key for m in CASES}
        cases=[m for m in CASES if m.key in want]
        if not cases or len(cases)!=len(want): raise GuardError("--only contains an unknown case")
        resolved=shutil.which(a.dotnet) if a.dotnet else None
        if not resolved: raise GuardError(".NET 10 SDK is required (--dotnet or PATH)")
        if Path(tempfile.gettempdir()).resolve().is_relative_to(ROOT):
            raise GuardError("set TMPDIR/TEMP outside the Unity checkout; test sources must never be imported as game scripts")
        if a.report and want!={m.key for m in CASES} and a.report.resolve()==HERE/"sensitivity.md":
            raise GuardError("a subset cannot overwrite/verify the full checked-in sensitivity report")
        if a.verify and not a.report: raise GuardError("--verify requires --report")
        dotnet=Path(resolved).resolve();start=time.monotonic()
        with tempfile.TemporaryDirectory(prefix="cube-sensitivity-") as temp:
            home=Path(temp);project,dll=copy_host(home)
            graph=a.graph_dir.resolve() if a.graph_dir else home/"graph"
            if not a.graph_dir:
                require_ok(run([sys.executable,"-B",HERE/"full_graph.py","--out",graph,"--workers","1"],home,a.timeout),"independent graph export")
            build(dotnet,project,home,a.timeout,True)
            def exercise(stage):
                return run([dotnet,dll,"--root",ROOT,"--graph",graph/f"Level_{stage:02d}.tsv.gz"],home,a.timeout)
            for level in sorted({c.stage for c in cases}): require_ok(exercise(level),f"unmodified stage {level}")
            results=[]
            for c in cases:
                path=home/"Assets/Scripts"/c.file;src=path.read_text(encoding="utf-8-sig")
                if src.count(c.before)!=1: raise GuardError(c.key+": mutation point moved; inspect the current implementation")
                try:
                    path.write_text(src.replace(c.before,c.after), encoding="utf-8", newline="\n")
                    build(dotnet,project,home,a.timeout,False)
                    result=exercise(c.stage)
                finally: path.write_text(src, encoding="utf-8", newline="\n")
                reason=re.search(rf"^GRAPH_REJECT Graph Level_{c.stage:02d}, representative ([0-9]+), prefix '([URDL]*)', ([URDL]/(?:BLOCK|MOVE|RECOVER|WIN)|prefix): (.+)$",result.stdout,re.M)
                if result.returncode!=78 or not reason:
                    raise GuardError(c.key+f": no identified gameplay mismatch (exit {result.returncode})\n"+result.stdout[-1200:])
                if not any(s in reason[4] for s in ("state mismatch","wrong move count","wrong previous direction","did not actually fall","BLOCK was accepted",
                        "expected accepted input was blocked","nonterminal move unexpectedly","winning input not committed","logical and physical",
                        "undo did not restore","fall discarded history","representative prefix fell","lost actual supporting cell","representative prefix input rejected")):
                    raise GuardError(c.key+": unexpected exception instead of a rule mismatch: "+reason[4])
                results.append((c,reason[2],reason[3]))
                print(f"DETECTED {c.key:24} Level_{c.stage:02d} prefix {reason[2] or '(spawn)'} / {reason[3]}: {reason[4]}",flush=True)
            if a.report:
                output=table(results)
                if a.verify:
                    if a.report.read_text(encoding="utf8")!=output: raise GuardError("sensitivity witness report stale: "+str(a.report))
                else: a.report.write_text(output,encoding="utf8", newline="\n")
            print(f"PASS: {len(results)}/{len(cases)} deliberately wrong, successfully compiled gameplay rules rejected by a real input witness; {time.monotonic()-start:.2f}s.")
            return 0
    except (OSError,ValueError,GuardError,subprocess.TimeoutExpired) as e:
        print("FAIL: "+str(e),file=sys.stderr);return 1


if __name__=="__main__":sys.exit(main())
