#!/usr/bin/env python3
"""Counterfactual design checks, separate from the shipping campaign's exact solution certificate.

The controls below are imaginary levels in memory. They never edit an asset or
recommend that the game relax its rules.
"""
from __future__ import annotations

import argparse
from dataclasses import replace
from pathlib import Path
import statistics
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / 'Tools' / 'CampaignQA'))
from invariants import rotor_control, shape_key
from level_data import (ACTIVATE, ANY, BRIDGE, BUTTON, DEACTIVATE, NORMAL, ONE, PLATE,
                        TURNTABLE, load_asset, load_rules, parse_route)
from model import Board, Trace, replay, shortest

LIMIT = 1_000_000
CHAPTERS = ('The Relay Yard', 'Switchworks', 'Prism Exchange', 'The Glassway', 'Last Light')


def expect(value, message):
    if not value:
        raise ValueError(message)


def minimum(lvl, rules):
    path = shortest(Board(lvl, rules), LIMIT).route
    return None if path is None else len(path)


def imagine(lvl, change_tile, *, no_checklist=False):
    tiles = tuple(change_tile(t) for t in lvl.tiles)
    return replace(lvl, tiles=tuple(t for t in tiles if t is not None),
                   required=0 if no_checklist else lvl.required)


def width(v):
    return 'unreachable' if v is None else str(v)


def table(rows):
    return '\n'.join('| ' + ' | '.join(map(str, row)) + ' |' for row in rows)


def trace(lvl, rules):
    return replay(Board(lvl, rules), parse_route(lvl.solution), detailed=True)['turns']


def launches(turns):
    for turn in turns:
        rolls = turn['landings']
        for i, roll in enumerate(rolls[:-2]):
            if roll['tile'] == 'GreenJumpUp' and rolls[i+1]['intermediate']:
                yield roll['xy'], turn['input'], rolls[i+1], rolls[i+2]


class NoLaunch(Board):
    """Reject one launch direction; ordinary moves in the same direction remain legal."""
    def __init__(self, lvl, rules, direction):
        super().__init__(lvl, rules)
        self.direction = direction

    def advance(self, state, direction, trace=None):
        test = trace if trace is not None else Trace()
        next_state = super().advance(state, direction, test)
        if direction == self.direction and any(
                v['tile'] == 'GreenJumpUp' and test.visited[i+1]['intermediate']
                for i, v in enumerate(test.visited[:-2])):
            return None
        return next_state


def mechanics(levels, rules):
    def lv(n):
        return levels[n-1]

    for n in (18,31):
        l = lv(n)
        fuses = [t for t in l.tiles if t.kind == ONE]
        expect(len(fuses) == (2 if n == 18 else 5), f'{l.name}: changed ferry network')
        for fuse in fuses:
            v = imagine(l, lambda t: None if t == fuse else t, no_checklist=True)
            expect(minimum(v,rules) is None, f'{l.name}: can avoid fuse {fuse.xy}; revisit its design note')

    l = lv(22)
    solo = []
    buttons = [t for t in l.tiles if t.kind == BUTTON]
    expect(len(buttons)==2 and len({t.link for t in buttons})==1, 'L22 requires two genuine alternative keys')
    for gone in buttons:
        k = minimum(imagine(l,lambda t: replace(t,kind=NORMAL) if t==gone else t),rules)
        expect(k is not None, 'L22: both individual keys must offer a complete route')
        solo.append(k)
    expect(min(solo) == l.par and max(solo)>min(solo), 'L22: fork lost its meaningful choice')

    freight = max(trace(lv(27),rules), key=lambda t: len(t['landings']))['landings']
    kinds = [s['tile'] for s in freight]
    expect(kinds[0].startswith('Ice') and 'GreenJumpUp' in kinds and kinds[-1]=='PressurePlate'
           and any(x['intermediate'] for x in freight) and len(freight)>=7, 'L27: interlocking freight chain broken')

    alive = [u for p,d,u,v in launches(trace(lv(36),rules)) if u['tile']=='OneTime']
    expect(alive, 'L36: optimal solution must skip a live fuse')
    spent_cells = {t.xy for t in lv(47).tiles if t.kind == ONE}
    gone = [u for p,d,u,v in launches(trace(lv(47),rules)) if u['tile']=='Void' and u['xy'] in spent_cells]
    expect(gone, 'L47: must jump the same fuse after it has become an actual hole')

    for n in (39,50):
        l = lv(n)
        expect(any(t.kind==PLATE and t.mode==DEACTIVATE for t in l.tiles), l.name+' lost its bridge brake')
        v = imagine(l, lambda t: replace(t,mode=ACTIVATE) if t.kind==PLATE and t.mode==DEACTIVATE else t,
                    no_checklist=True)
        expect(minimum(v,rules) is None, f'{l.name}: supposed rail brake can be bypassed even geometrically')

    l = lv(44)
    used = [(p,d) for p,d,_,_ in launches(trace(l,rules))]
    expect(len({p for p,d in used})==1 and set(d for p,d in used)=={'U','R'},
           'L44: two perpendicular flights should use one physical spring')
    alternate = shortest(NoLaunch(replace(l,required=0),rules,'R'),LIMIT).route
    expect(alternate is not None and len(alternate)>l.par,
           'L44: reversing the first rail should remain a longer, valid alternate')
    expect(shortest(NoLaunch(replace(l,required=0),rules,'U'),LIMIT).route is None,
           'L44: the north island must still require its flight')

    l = lv(48)
    expect(minimum(replace(l,required=0), replace(rules,door_starts_open=True)) is None,
           'L48: opening the shutter early should genuinely remove the brake')

    l = lv(49)
    plates = [t for t in l.tiles if t.kind==PLATE]
    expect(len(plates)==2 and len({t.link for t in plates})==2, 'L49 changed switchboard structure')
    for plate in plates:
        v = imagine(l,lambda t: replace(t,single=True) if t==plate else t, no_checklist=True)
        expect(minimum(v,rules) is None,f'L49: {plate.link} toggle no longer needs to be reused')
    expect(lv(50).required == 255, 'finale must really require all eight mechanics')
    return sorted(solo), len(freight), len(alternate)


def build_report():
    paths=sorted((ROOT / 'Assets/Levels').glob('Level_*.asset'))
    levels=[load_asset(p) for p in paths]
    expect([l.name for l in levels] == [f'Level_{n:02}' for n in range(1,51)], 'missing campaign IDs')
    rules=load_rules(ROOT)
    rows=[]; rotors=[]; seen_shapes={}; color_levels=0
    for l in levels:
        base=Board(l,rules)
        exact=replay(base,parse_route(l.solution))
        expect(exact['manual_moves']==l.par, l.name+' has a stale route; run the exact solver first')
        ph=exact['physical_rolls']
        goal=minimum(replace(l,required=0),rules)
        colored=any(t.face!=ANY and t.kind in (BUTTON,PLATE) for t in l.tiles)
        color_levels += int(colored)
        neutral=imagine(l,lambda t: replace(t,face=ANY) if t.kind in (BUTTON,PLATE) else t)
        wild=minimum(neutral,rules)
        # Passing through a conditional *toggle* indiscriminately can make things worse;
        # a wildcard is not mathematically guaranteed to relax a particular toggle circuit.
        expect(goal is not None and goal<=l.par, l.name+' impossible exit-only bound')
        shape=shape_key(l)
        expect(shape not in seen_shapes, f'{l.name} repeats the floor silhouette of {seen_shapes.get(shape)}')
        seen_shapes[shape]=l.name
        if any(t.kind==TURNTABLE for t in l.tiles):
            ctl=rotor_control(l,rules,LIMIT)
            expect(not ctl['same_route_wins'] and (ctl['minimum'] is None or ctl['minimum']>l.par),
                   l.name+' has a cosmetic turntable under the normal-floor control')
            rotors.append((l.name,l.par,ctl['minimum']))
        rows.append((l,ph,wild,goal))
    solo, freight, sideways = mechanics(levels,rules)
    ch=[]; medians=[]
    for i,name in enumerate(CHAPTERS):
        section=rows[i*10:i*10+10]
        vals=[r[0].par for r in section]
        med=statistics.median(vals); medians.append(med)
        ch.append((f'{i+1}. {name}',f'{i*10+1:02}–{i*10+10:02}',min(vals),f'{med:g}',max(vals),sum(vals)))
    expect(all(a<b for a,b in zip(medians,medians[1:])), 'revisit the median progression across chapters')
    lines=['# Campaign design verification','',
      'Generated by `python3 -B Tools/Content/design_checks.py --write-report`. Controls are in-memory experiments, not game modes.',
      'For shortest-path certificates and independent symmetry replays use `Tools/CampaignQA`. None of this substitutes for a human difficulty or usability test.','',
      '## Pacing','', 'S is the exact minimum number of voluntary inputs. Ice, spring travel and turntable yaw do not cost extra inputs. Short spotlight levels interrupt the harder chains on purpose.','',
      table([('Chapter','Levels','Shortest S','Median S','Longest S','Total S'),(':--',':--','--:','--:','--:','--:'),*ch]),'',
      '## Design controls','',
      f'- All {len(rows)} floor silhouettes differ, even when position, rotation and reflection are disregarded; no colors, types, heights or link names are needed to distinguish them.',
      f'- {color_levels} boards use a colored button or plate. On {sum(w is not None and w<l.par for l,ph,w,g in rows)} boards, replacing all such checks with “any face” produces a strictly shorter completion. A toggle that fires unconditionally is not guaranteed to be easier.',
      f'- On {sum(g<l.par for l,ph,w,g in rows)} boards, merely reaching the goal admits a shortcut that misses a required activity. On the others, geometry and real locked doors/bridges enforce the obligations on a shortest path.',
      '- **18 / 31:** delete any one of the two ferry fuses or any one of the five orchard fuses: a goal is physically unreachable, even with its checklist turned off.',
      f'- **22:** either colored key can open the common gate. Keeping just one of them yields minima of {solo[0]} and {solo[1]} inputs.',
      f'- **27:** one voluntary input contains {freight} physical rolls: ice, a jump over a void, more ice, then a pressure plate.',
      '- **36 / 47:** the reference jumps respectively skip a live fuse and pass over the void left by a previously spent fuse at that exact coordinate.',
      '- **39 / 50:** leave the rail bridge up instead of lowering it: the perpendicular goal branch is physically unreachable, even when checklist requirements are removed.',
      f'- **44:** par uses the same spring in two directions. Disallow the eastbound flight and a real reverse-rail alternative takes {sideways} inputs; disallow the northbound flight and no route exists, even with no checklist.',
      '- **48:** start with the shutter already open: the remote plate cannot be reached and the goal stays inaccessible even with an empty checklist.',
      '- **49:** make either independent toggle single-use: the exit is physically unreachable even with no checklist. Both switch networks must change more than once.','',
      '### Turntable neutralization','',
      'Replace every turntable in the level with ordinary floor **and remove its objective bit**. The authored S route fails in every row. The table reports a fresh minimum, not just replay failure.','',
      table([('Level','Shipped S','Normal-floor minimum'),(':--','--:','--:'),*((name,par,width(blank)) for name,par,blank in rotors)]),'',
      '### Per-level tuning view','',
      '“Any face” keeps all physical gates and objectives but makes buttons/plates accept any face. “Goal only” keeps the real face checks and gates but removes the goal checklist. Entries are not time-to-complete estimates.','',
      table([('ID','Title','S','Physical rolls at S','Any face','Goal only'),(':--',':--','--:','--:','--:','--:'),
             *((l.name,l.title,l.par,ph,width(wild),goal) for l,ph,wild,goal in rows)]),'']
    return '\n'.join(lines)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--write-report',action='store_true',help='refresh design-report.md after reviewing content changes')
    args=parser.parse_args()
    report=build_report()
    file=HERE/'design-report.md'
    if args.write_report:
        file.write_text(report,encoding='utf-8',newline='\n')
    elif not file.is_file() or file.read_text(encoding='utf-8')!=report:
        sys.exit('Design report is missing or stale; review the changes then run with --write-report.')
    print('PASS: 50 silhouettes, chapter pacing, face/goal controls, turntable neutralization and concrete circuit checks.')


if __name__=='__main__':
    main()
