#!/usr/bin/env python3
"""Actual shipped-level teaching witnesses. Each starts at a real spawn.

Orthogonal to exact minimum proofs: these establish that the situations
described to players actually occur. They use legal prefixes from LevelData,
never a fabricated pose, tile mutation, teleport or direct objective credit.
"""
from __future__ import annotations

from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Tools'/'CampaignQA'))
from level_data import (BREAK, BUTTON, DOOR, FACES, GOAL, GREEN, JUMP, LEAP,
                        ONE, PLATE, PRESS_BUTTON, PURPLE, RED_FACE, SPEND_ONE,
                        SPIN, WHITE, YELLOW, load_asset, load_rules, parse_route)
from model import Board, HOME, POSES, Trace, replay
from recovery import analyze

RULES=load_rules(ROOT)


def need(ok,msg):
    if not ok:raise ValueError(msg)


def board(n):
    return Board(load_asset(ROOT/'Assets'/'Levels'/f'Level_{n:02}.asset'),RULES)


def run(b, path):
    state=b.initial
    turns=[]
    for direction in path:
        need(not b.won(state),'input supplied after a win')
        tr=Trace()
        nxt=b.advance(state,direction,tr)
        need(nxt is not None,f'{b.level.name} {direction}: {tr.reason}')
        turns.append((state,direction,nxt,tr))
        state=nxt
    return state,turns


def anchored_level(n, kind, face=None):
    b=board(n)
    hits=[t for t in b.tiles if t.kind==kind and (face is None or t.face==face)]
    need(len(hits)==1,f'{b.level.name}: required teaching fixture lost its unique marker')
    return b,hits[0].xy


def check():
    # L02: first face match from default orientation, not a static side color.
    b,xy=anchored_level(2,BUTTON,YELLOW)
    s,tr=run(b,'R')
    need(b.tiles[s.pos].xy==xy and POSES[s.pose][1]==YELLOW and s.done&PRESS_BUTTON and s.doors,
         'L02 first-roll yellow lesson is false')

    # L03: same contact, same number of moves, distinct results.
    b,xy=anchored_level(3,BUTTON,GREEN)
    outcomes=[run(b,p)[0] for p in ('RRU','URR','RUR')]
    need(all(b.tiles[s.pos].xy==xy for s in outcomes),'L03 three approach paths no longer land together')
    need([POSES[s.pose][1] for s in outcomes]==[GREEN,PURPLE,2],'L03 changed contact-face teaching fixture')
    need([bool(s.doors) for s in outcomes]==[True,False,False],'L03 wrong face may activate or correct face fails')

    # L04: each quarter-turn square returns to the same place with different
    # side and bottom colors. No progress/door state changed to create the result.
    b=board(4)
    a,_=run(b,'URDL');c,_=run(b,'RULD')
    need(a.pos==c.pos==b.initial.pos,'L04 square disappeared')
    need(len({POSES[s.pose][1] for s in (a,c,b.initial)})==3,
         'L04 loop no longer provides useful orientation change')
    need(not (a.doors or c.doors or a.done or c.done),'L04 test should use ordinary rolling alone')

    # L09: the ring is genuinely reachable before the target. A successful
    # cracked landing then distinguishes it from a route-only level.
    b=board(9);s,_=run(b,'RRRR')
    need(b.kinds[s.pos]==GOAL and not b.won(s) and not s.done&BREAK,
         'L09 no longer teaches reaching a locked goal first')
    replay(b,parse_route(b.level.solution))

    # L11: the first safe approach followed by a return spends the crossing.
    b=board(11);s,ts=run(b,'RRDU')
    before,_,after,tr=ts[-1]
    need(b.kinds[before.pos]==ONE and after.spent and after.done&SPEND_ONE and not b.won(after),
         'L11 return commitment no longer teaches a disappearing crossing')
    need(b.advance(after,'D') is None,'L11 spent fuse remains traversable')

    # L13: activating its actual pressure plate opens two linked tiles; it
    # does not give a bridge objective until a subsequent certified landing.
    b=board(13);s,ts=run(b,parse_route(b.level.solution))
    act=next((t for t in ts if t[0].bridges!=t[2].bridges),None)
    need(act and act[2].bridges.bit_count()==2 and not act[2].done&32,
         'L13 raising both spans should not itself count as crossing them')
    need(s.done&32 and b.won(s),'L13 route must cross the new spans')

    # L16: the switch does not blindly set both linked bridge states.
    b=board(16);s,ts=run(b,parse_route(b.level.solution))
    changes=[(a.bridges,c.bridges) for a,_,c,_ in ts if a.bridges!=c.bridges]
    need(len(changes)==1 and sum(x.bit_count() for x in changes[0])==2 and
         changes[0][0]&changes[0][1]==0 and b.won(s),'L16 complementary plate lesson missing')

    # L28: first eastward approach precisely demonstrates the yaw effect. No
    # turn input rotates the underside; the next ordinary roll reads new sides.
    b=board(28);s,ts=run(b,'RR')
    after_spin=ts[0][2]
    need(ts[0][3].rolls==1 and after_spin.done&SPIN and POSES[after_spin.pose][1]==YELLOW,
         'L28 spin must not add a physical roll or change the arriving yellow bottom')
    need(POSES[s.pose][1]==GREEN and s.done&PRESS_BUTTON,
         'L28 first approach no longer brings green underneath after the pad')

    # L34: the western spring really is an alternate, not decoration. Both
    # independently replayed legal prefixes land on the WHITE contact from
    # distinct axes and with different wrong bottom faces; the outer return
    # lets each be corrected instead of forcing a restart.
    b,xy=anchored_level(34,BUTTON,WHITE)
    a,ta=run(b,'UUUR');c,tc=run(b,'RRRU')
    need(a.pos==c.pos and b.tiles[a.pos].xy==xy and ta[-1][3].rolls==tc[-1][3].rolls==3,
         'L34 two springs no longer reach the same contact')
    need(POSES[a.pose][1]!=POSES[c.pose][1] and not a.doors and not c.doors,
         'L34 no longer contrasts two wrong arrival orientations')
    need(analyze(b).dead==0,'L34 alternate flight must remain recoverable')

    # L42: this is a real preflight stop, not a renamed ordinary step. From
    # spawn the third eastward input stops at the spring with no objective.
    # The *same* spring later launches through the previously blocked gate.
    b=board(42);s,ts=run(b,'RRR')
    need(b.kinds[s.pos]==JUMP and ts[-1][3].rolls==1 and not s.done&LEAP,
         'L42 first approach does not stop on its spring')
    _,full=run(b,parse_route(b.level.solution))
    need(any(tr.visited[i]['tile']=='YellowDoor' and tr.visited[i]['intermediate'] and a.doors and
        tr.visited[i-1]['xy']==b.tiles[s.pos].xy
        for a,_,c,tr in full for i in range(1,len(tr.visited))),
        'L42 spring never overflies its formerly closed gate after unlocking')
    need(analyze(b).dead==0,'L42 turning pocket must still recover every reachable state')

    # L49: each distinct toggle is used repeatedly; traversing a plate with
    # a mismatched face must preserve both bridge pairs. Check this on the
    # authored winning route, which includes passages through the center
    # without toggling.
    b=board(49);s,ts=run(b,parse_route(b.level.solution)); flips={}; misses=set()
    for a,d,c,_ in ts:
        tile=b.tiles[c.pos]
        if tile.kind!=PLATE:continue
        if a.bridges!=c.bridges:
            flips[tile.link]=flips.get(tile.link,0)+1
            need(a.bridges^c.bridges==b.control[c.pos],'L49 unrelated bridge changed')
        elif POSES[c.pose][1]!=tile.face:
            misses.add(tile.link)
    need(len(flips)==2 and all(v>=2 for v in flips.values()) and misses and b.won(s),
         'L49 reused independent bridge pairs / deliberate nonmatching crossing lost')
    print('PASS: 11 real teaching scenarios across 11 shipped stages, including two-route contact, locked goal, rotor, bridge parity and safe launch recovery.')


if __name__=='__main__':
    check()
