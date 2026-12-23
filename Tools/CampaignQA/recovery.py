#!/usr/bin/env python3
"""Audit the entire reachable, directed turn graph, not only the winning path.

'Dead' means no forward-input continuation can win. It does NOT mean the UI
is locked: these branches are undoable at their boundary, and restart must
remain available even if a player deliberately ages out the 96-turn history.
"""
from __future__ import annotations

import argparse
import sys
from array import array
from collections import deque
from dataclasses import dataclass
from pathlib import Path

from campaign_qa import stamp
from level_data import BRIDGE, BUTTON, DIRS, GOAL, KINDS, ONE, PLATE, RED, load_asset, load_rules, validate
from model import Board, BudgetExceeded, Trace

ROOT = Path(__file__).resolve().parents[2]
NIL = -1
# Explicit author review, not a whitelist generated from findings: an accidental
# new losing stage is a release failure even if every golden path still passes.
APPROVED_COMMITMENTS = {
    "Level_10":"Set the dispatch switch before the one-way flight.",
    "Level_11":"A fuse can carry one crossing; leaving back toward the start spends it.",
    "Level_12":"Open the gate before crossing the fuse to the far bank.",
    "Level_18":"Reserve one of the two fuse crossings for the return trip.",
    "Level_20":"Set the near-bank switch before committing to the fuse/launch route.",
    "Level_25":"Finish the fuse siding and key work before the capstone flight.",
    "Level_31":"Spend and reserve the orchard crossings in the correct order.",
    "Level_36":"Do not spend the fuse that the spring should skip.",
    "Level_38":"Power the low switch before leaving on the first flight.",
    "Level_40":"Use the outbound fuse and the reverse launch in the right order.",
    "Level_44":"Do the key work before committing to the one-way north island.",
    "Level_47":"Leave the central fuse toward the workshop, not back to the entrance.",
    "Level_48":"Opening the gate early removes an essential ice brake.",
    "Level_50":"Complete remote work and switch the return brake before launching home."
}


@dataclass(slots=True)
class Result:
    level: str
    states: int
    winning: int
    viable: int
    dead: int
    frontier: int
    terminal: int
    repeatable: int
    finite_depth: int
    before: str
    losing: str
    winning_from_before: str
    change: str
    inaccessible: list
    unfirable: list


def analyze(b: Board, limit=400_000) -> Result:
    nodes=[b.initial]
    index={b.initial:0}
    parent=array("i",[NIL]); incoming=bytearray([0])
    links=array("i")
    rev=[[]]
    goal=[]
    # A state can have four outgoing actions; blocked/rolled-back actions are
    # omitted instead of creating arbitrary self-loops. Rejected inputs cannot
    # age the undo history in the real controller.
    for u,s in enumerate(nodes):
        if b.won(s):
            goal.append(u); links.extend([NIL]*4); continue
        for di,d in enumerate(DIRS):
            nxt=b.advance(s,d)
            if nxt is None:
                links.append(NIL); continue
            nxt=b.search_state(nxt)
            v=index.get(nxt)
            if v is None:
                if len(nodes)>=limit: raise BudgetExceeded(f"{b.level.name}: budget {limit:,}; recovery UNKNOWN")
                v=index[nxt]=len(nodes)
                nodes.append(nxt); parent.append(u); incoming.append(di); rev.append([])
            links.append(v); rev[v].append(u)
    if not goal: raise ValueError(f"{b.level.name}: no winning node in entire reachable graph")
    distances=array("i",[NIL])*len(nodes)
    q=deque(goal)
    for g in goal: distances[g]=0
    while q:
        v=q.popleft()
        for u in rev[v]:
            if distances[u]==NIL:
                distances[u]=distances[v]+1; q.append(u)
    if distances[0]<0: raise AssertionError("computed a reachable win but no path from start")

    dead=sum(v==NIL for v in distances)
    frontier=0
    first=None
    degree=bytearray(len(nodes))
    terminals=[]
    geometry=set()
    traversed={b.initial.pos}
    fire_buttons=fire_plates=0
    # A square jumped over counts as a traversed column, not as a button
    # activation or a goal. Only count moves whose resulting state can still win.
    for u,s in enumerate(nodes):
        if distances[u]<0:
            degree[u]=sum(v!=NIL for v in links[4*u:4*u+4])
            if degree[u]==0: terminals.append(u)
            continue
        for di,v in enumerate(links[4*u:4*u+4]):
            if v==NIL: continue
            if distances[v]<0:
                frontier+=1
                if first is None: first=(u,di,v)
                continue
            edge=(s.pos,nodes[v].pos)
            if edge not in geometry:
                geometry.add(edge)
                x,z=b.tiles[s.pos].xy; tx,tz=b.tiles[nodes[v].pos].xy
                dx=(tx>x)-(tx<x); dz=(tz>z)-(tz<z)
                while (x,z)!=(tx,tz):
                    x+=dx; z+=dz
                    tile=b.index.get((x,z))
                    if tile is not None: traversed.add(tile)
            if b.kinds[nodes[v].pos] in (BUTTON,PLATE):
                full=b.advance(s,DIRS[di])
                fire_buttons |= full.buttons
                fire_plates |= full.used_plates
    # Repeatedly remove forward sinks inside losing regions. What remains is
    # exactly the set of losing states that can reach a directed cycle, hence
    # can be played in indefinitely without ever restoring a winning boundary.
    depth=array("i",[0])*len(nodes)
    q=deque(terminals)
    for v in q: depth[v]=1
    while q:
        v=q.popleft()
        for u in rev[v]:
            if distances[u]>=0 or not degree[u]: continue
            depth[u]=max(depth[u],depth[v]+1)
            degree[u]-=1
            if not degree[u]: q.append(u)
    repeatable=sum(distances[u]<0 and degree[u]>0 for u in range(len(nodes)))
    finite=max((depth[u] for u in range(len(nodes)) if distances[u]<0 and degree[u]==0),default=0)

    before=losing=escape=change=""
    if first:
        u,di,v=first
        cursor=u
        parts=[]
        while parent[cursor]!=NIL:
            parts.append(DIRS[incoming[cursor]]); cursor=parent[cursor]
        before="".join(reversed(parts)); losing=DIRS[di]
        parts=[]; cursor=u
        while distances[cursor]>0:
            for i,other in enumerate(links[4*cursor:4*cursor+4]):
                if other!=NIL and distances[other]==distances[cursor]-1:
                    parts.append(DIRS[i]); cursor=other; break
            else: raise AssertionError("missing escape path")
        escape="".join(parts)
        s,t=nodes[u],nodes[v]; tr=Trace(); b.advance(s,losing,tr)
        changed=[]
        if t.spent!=s.spent: changed.append("fuse spent")
        if b.kinds[t.pos]==ONE: changed.append("committed to fuse")
        if t.used_plates!=s.used_plates: changed.append("single-use plate spent")
        if t.bridges!=s.bridges: changed.append("bridge switched")
        if t.doors!=s.doors: changed.append("gate opened")
        if t.cooling: changed.append("red floor cooling")
        if tr.rolls>1: changed.append("automatic travel")
        change=", ".join(changed) or "one-way approach/orientation"
    inaccessible=[f"{KINDS[t.kind]}{t.xy}" for i,t in enumerate(b.tiles) if i not in traversed]
    unfirable=[f"{KINDS[t.kind]}{t.xy}" for i,t in enumerate(b.tiles)
               if (t.kind==BUTTON and not fire_buttons & b.bits[i]) or
                  (t.kind==PLATE and not fire_plates & b.bits[i])]
    return Result(b.level.name,len(nodes),len(goal),len(nodes)-dead,dead,frontier,len(terminals),repeatable,finite,
                  before,losing,escape,change,inaccessible,unfirable)


def report(rows):
    labels=sum(r.dead>0 for r in rows)
    lines=["# Forward recovery and dead-end audit","",
           "This is an exhaustive analysis of settled player-input states, not a random sample. Reverse reachability starts at **all real goal completions**. A *losing* state is reachable, but no remaining forward-only route from that state can win. A blocked step or a fall is rolled back, so neither counts as a turn here.","",
           f"Across {len(rows)} stages, {sum(r.states for r in rows):,} distinct movement-relevant states were reachable; {sum(r.dead for r in rows):,} were losing. **{len(rows)-labels} stages admit a win from every reachable state**; {labels} have at least one losing choice. All starting positions can win. Full Undo/Restart must stay available: the table is not a reason to force the goal or change an objective.","",
           "The **frontier** is the number of legal edges from a still-winnable state into a losing region. A **physical sink** has no safe forward move. A **cycle-reachable** losing state can wander indefinitely, potentially exhausting a finite undo history; a fresh restart must recover it. The state counts are not player difficulty ratings or probabilities.","",
           "| Stage | Reachable | Viable | Losing | Frontier | Physical sinks | Cycle-reachable |",
           "|:---|---:|---:|---:|---:|---:|---:|"]
    for r in rows:
        lines.append(f"| {r.level} | {r.states} | {r.viable} | {r.dead} | {r.frontier} | {r.terminal} | {r.repeatable} |")
    lines+=["","## Reproducible first losing choices","",
            "Follow the prefix, take the losing input, then **Undo once**. The continuation below wins from the restored state. A dash means no prefix. The observation describes what changed on that turn, not a unique cause. Other, later mistakes may also exist.","",
            "| Stage | Reach a viable boundary | Losing input | Observable change | Reviewed design intent | Winning continuation after one undo |",
            "|:---|:---|:---:|:---|:---|:---|"]
    for r in rows:
        if r.dead: lines.append(f"| {r.level} | `{r.before or '-'}` | **{r.losing}** | {r.change} | {APPROVED_COMMITMENTS.get(r.level,'Not approved')} | `{r.winning_from_before}` |")
    lines+=["","## Content reachability","",
            "Checked each authored tile column against all moves that can still be followed by a win (including jumps *over* a tile). Also checked that each individual button and pressure plate can actually accept a landing on some such run. This is stronger than a global objective bit alone.",""]
    issues=[r for r in rows if r.inaccessible or r.unfirable]
    if not issues:
        lines.append("All authored tile columns are traversable on some winning run; every authored button and pressure plate can actually activate on some winning run.")
    else:
        for r in issues:
            lines.append(f"- **{r.level}**: unused columns: {', '.join(r.inaccessible) or 'none'}; never-activatable contacts: {', '.join(r.unfirable) or 'none'}.")
    return "\n".join(lines)+"\n"


def stable_loop(board, start, limit=2000):
    """A concrete genuine loop from a proven losing state, preserving *full*
    position, faces, objectives, spent floors and even cosmetic used flags.
    Useful to test exhaustion of bounded undo without spawning/teleporting."""
    queue=deque([(start,"")]); seen={start}
    while queue and len(seen)<=limit:
        state,approach=queue.popleft()
        for i,d in enumerate(DIRS):
            n=board.advance(state,d)
            if n is None or board.won(n): continue
            reverse=DIRS[(i+2)%4]
            if board.advance(n,reverse)==state:
                # Run the loop once before measuring it. Even when the final
                # approach direction was different, subsequent repetitions now
                # restore LastMoveDirection as well as every State field.
                return approach+d+reverse,d+reverse
            if n not in seen: seen.add(n);queue.append((n,approach+d))
    return None


def witness_rows(board, key, state, route):
    rows=[f"{key}\t0\t-\t{stamp(board,state)}"]
    for turn,d in enumerate(route,1):
        state=board.advance(state,d)
        if state is None or board.won(state): raise AssertionError("invalid losing witness")
        rows.append(f"{key}\t{turn}\t{d}\t{stamp(board,state)}")
    return state,rows


def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--levels",type=Path,default=ROOT/"Assets/Levels")
    p.add_argument("--count",type=int,default=50)
    p.add_argument("--limit",type=int,default=400_000)
    p.add_argument("--report",type=Path)
    p.add_argument("--witness",type=Path,help="alternative viable prefix then one losing input, plus restore-path proof")
    p.add_argument("--verify",action="store_true")
    args=p.parse_args(argv)
    if args.verify and not (args.report or args.witness): p.error("--verify requires an output path to compare")
    try:
        files=sorted(args.levels.glob("Level_*.asset"))
        if [x.stem for x in files]!=[f"Level_{n:02}" for n in range(1,args.count+1)]: raise ValueError("campaign level list mismatch")
        rules=load_rules(ROOT);rows=[]
        buffer_case=None
        witness=["level\tturn\tinput\tx\tz\tfaces_TBFBkLR\tcompleted\tdynamic"]
        for path in files:
            level=load_asset(path)
            errors=validate(level)
            if errors: raise ValueError(level.name+": "+"; ".join(errors))
            b=Board(level,rules); r=analyze(b,args.limit); rows.append(r)
            if r.inaccessible or r.unfirable:
                raise ValueError(f"{r.level}: unreachable winning-run content: columns={r.inaccessible}, contacts={r.unfirable}")
            if r.dead:
                if r.level not in APPROVED_COMMITMENTS:
                    raise ValueError(f"{r.level}: NEW unapproved losing choice after prefix {r.before or '-'} + {r.losing}; inspect before changing policy")
                if int(r.level[-2:])<=9:
                    raise ValueError(f"{r.level}: introduced a forward-only losing state before the first commitment lesson")
                trap,probe=witness_rows(b,r.level,b.initial,r.before+r.losing); witness.extend(probe)
                if buffer_case is None and r.repeatable:
                    route=stable_loop(b,trap)
                    if route:
                        approach,loop=route
                        entry,probe=witness_rows(b,r.level+"/approach",trap,approach); witness.extend(probe)
                        finish,probe=witness_rows(b,r.level+"/loop",entry,loop); witness.extend(probe)
                        if finish!=entry: raise AssertionError("buffer loop not full-state identical")
                        buffer_case=(r.level,approach,loop)
                state=b.initial
                for d in r.before+r.winning_from_before: state=b.advance(state,d)
                if state is None or not b.won(state): raise AssertionError("invalid recovery continuation")
            print(f"{r.level}: reachable {r.states}; losing {r.dead}, cycle-reachable {r.repeatable}, "
                  f"sinks {r.terminal}; unused contacts {r.unfirable}",flush=True)
        if any(r.repeatable for r in rows) and buffer_case is None:
            raise ValueError("cycle-reachable dead regions but no concrete repeatable buffer test case")
        extra=""
        if buffer_case:
            lv,approach,loop=buffer_case
            extra=("\n## Bounded undo stress case\n\n"+f"On **{lv}**, take its losing witness above, then `{approach or '-'}` to a loop. "
                   f"`{loop}` returns to the exact same full state, including orientation and used flags. "
                   "Repeating it past the configured undo limit can remove every earlier viable boundary from history. "
                   "The Play Mode test must verify the complete bounded rewind and the real, cancellable Pause → Restart path without changing previously earned records.\n")
        for target,value in ((args.report,report(rows)+extra),(args.witness,"\n".join(witness)+"\n")):
            if target:
                if args.verify:
                    if target.read_text(encoding="utf-8")!=value: raise ValueError(f"stale recovery evidence: {target}")
                else: target.write_text(value,encoding="utf-8", newline="\n")
        print(f"PASS: {sum(r.states for r in rows):,} reachable states; {sum(not r.dead for r in rows)}/{len(rows)} stages fully forward-recoverable; "
              f"{sum(bool(r.unfirable) for r in rows)} stages with never-activatable contacts; see per-stage losing-state evidence.")
        return 0
    except (OSError,ValueError,BudgetExceeded) as e:
        print("FAIL: "+str(e),file=sys.stderr);return 1


if __name__=="__main__": sys.exit(main())
