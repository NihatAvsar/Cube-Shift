#!/usr/bin/env python3
"""Adversarial release checks: rotate/reflect maps + cube labels, rename wires,
reverse asset order, translate the origin, then independently solve each variant.
No variant is ever written to an asset. No external packages.
"""
from __future__ import annotations

import argparse
import statistics
import sys
from dataclasses import replace
from pathlib import Path

from level_data import (ANY, BLUE, BRIDGE, BUTTON, DOOR, GREEN, ICE, ICE_LANDING, ICE_MIDDLE,
                        JUMP_LANDING, NORMAL, PLATE, PURPLE, RED_EXIT, RED_FACE, WHITE, YELLOW,
                        SPIN, TURNTABLE, Level, Rules, load_asset, load_rules, parse_route, validate)
from model import Board, BudgetExceeded, ReplayError, VECTORS, replay, shortest

ROOT = Path(__file__).resolve().parents[2]
DIRECTIONS = "URDL"
# Four rotations and four reflections of the (x,z) plane. Positive z is Up.
D4 = ((1,0,0,1), (0,-1,1,0), (-1,0,0,-1), (0,1,-1,0),
      (-1,0,0,1), (1,0,0,-1), (0,1,1,0), (0,-1,-1,0))
FACE_ON_SIDE = dict(zip(VECTORS, (GREEN, YELLOW, PURPLE, RED_FACE)))


def variant(level: Level, matrix, *, pad=0):
    a,b,c,d = matrix
    def transform(xy):
        x,z=xy
        return a*x+b*z, c*x+d*z
    occupied = [transform(t.xy) for t in level.tiles]
    low_x = min(x for x,z in occupied)
    low_z = min(z for x,z in occupied)
    def place(xy):
        x,z = transform(xy)
        return x-low_x+pad, z-low_z+pad
    face = {ANY:ANY, WHITE:WHITE, BLUE:BLUE}
    chars = {}
    for di,v in enumerate(VECTORS):
        new = transform(v)
        face[FACE_ON_SIDE[v]] = FACE_ON_SIDE[new]
        chars[DIRECTIONS[di]] = DIRECTIONS[VECTORS.index(new)]
    # Reverse serialized order and alpha-rename links: bit positions in a
    # correct state cache may change, but observed play must not.
    wires = {name: f"renamed-{i}" for i,name in enumerate(sorted({t.link for t in level.tiles if t.link}))}
    tiles = tuple(replace(t,xy=place(t.xy),face=face[t.face],link=wires.get(t.link,"")) for t in reversed(level.tiles))
    out = replace(level, start=place(level.start), width=max(t.xy[0] for t in tiles)+pad+1,
                  height=max(t.xy[1] for t in tiles)+pad+1, tiles=tiles)
    return out, chars


def shape_key(level):
    """Translation/D4-invariant occupied cells; shape repetition alone is not an error."""
    return min(tuple(sorted(t.xy for t in variant(level,m)[0].tiles)) for m in D4)


def transforms(level):
    # A clockwise-only turntable becomes counterclockwise in a mirror.
    # Claim equivalence only for its four proper rotations, never a reflection.
    return D4[:4] if any(t.kind == TURNTABLE for t in level.tiles) else D4


def without_turntables(level):
    return replace(level, required=level.required & ~SPIN,
                   tiles=tuple(replace(t,kind=NORMAL) if t.kind==TURNTABLE else t for t in level.tiles))


def rotor_control(level, rules, limit):
    """A neutral floor cannot fulfill yaw; explicitly remove that bit to avoid a trivial false proof."""
    if not any(t.kind == TURNTABLE for t in level.tiles):
        return None
    neutral = Board(without_turntables(level), rules)
    route = parse_route(level.solution)
    try:
        replay(neutral,route)
        same_route = True
    except ReplayError:
        same_route = False
    minimum = shortest(neutral,limit)
    return {"same_route_wins":same_route, "minimum":None if minimum.route is None else len(minimum.route),
            "neutral_expanded":minimum.expanded}


def mechanical_key(level):
    """Treat cosmetic landing art and arbitrary circuit labels as non-mechanics."""
    keys=[]
    for m in transforms(level):
        lvl,_ = variant(level,m)
        wires={}
        entries=[]
        for t in sorted(lvl.tiles,key=lambda t:t.xy):
            k={RED_EXIT:NORMAL, JUMP_LANDING:NORMAL, ICE_LANDING:NORMAL, ICE_MIDDLE:ICE}.get(t.kind,t.kind)
            circuit = 0
            if k in (BUTTON,DOOR,PLATE,BRIDGE):
                key = (0 if k in (BUTTON,DOOR) else 1,t.link)
                if key not in wires: wires[key]=len(wires)+1
                circuit=wires[key]
            entries.append((*t.xy,k,t.height,circuit,t.face if k in (BUTTON,PLATE) else 0,
                            t.mode if k==PLATE else 0,int(t.single) if k==PLATE else 0,int(t.active) if k==BRIDGE else 0))
        keys.append((lvl.required,tuple(entries)))
    return min(keys)


def certify(level, rules, limit):
    issues = validate(level)
    if issues: raise ValueError(f"{level.name}: {'; '.join(issues)}")
    route = parse_route(level.solution)
    base = Board(level,rules)
    baseline = replay(base,route)
    if level.par != len(route): raise ValueError(f"{level.name}: route/par mismatch")
    # The shipped red and spring prefabs accept any face; yellow buttons use
    # explicit data. With a fixed directional rule not preserved by a symmetry
    # it would be invalid to expect physical equivalence under that reflection.
    if rules.red_needs_red or rules.jump_needs_green or rules.button_needs_yellow:
        raise ValueError("fixed directional prefab gate: extend D4 label mapping or restrict tested symmetries")
    total_states=0
    for n,m in enumerate(transforms(level)):
        new,chars = variant(level,m,pad=1+n%2)
        mapped = "".join(chars[s] for s in route)
        model = Board(new,rules)
        result = replay(model,mapped)
        if ((result["physical_rolls"],result["completed_mask"]) !=
                (baseline["physical_rolls"],baseline["completed_mask"])):
            raise ValueError(f"{level.name}: symmetry {n} differs at replay")
        proof = shortest(model,limit)
        if proof.route is None or len(proof.route) != level.par:
            raise ValueError(f"{level.name}: symmetry {n} changes the exact minimum")
        total_states += proof.expanded
    objective_types = level.required.bit_count()
    # Additional *diagnostic* lower bound only: an imaginary evaluator ignoring
    # the objectives must never need MORE inputs. This is not a playable exit,
    # a shipped override or a certificate for the authored map.
    goal_only = shortest(Board(replace(level,required=0),rules),limit)
    if goal_only.route is None or len(goal_only.route)>level.par:
        raise ValueError(f"{level.name}: goal-only relaxation violated lower bound")
    return {"par":level.par, "rolls":baseline["physical_rolls"], "strict_extra":level.par-len(goal_only.route),
            "objective_types":objective_types, "states":total_states, "symmetries":len(transforms(level)),
            "rotor_control":rotor_control(level,rules,limit)}


def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--levels", type=Path, default=ROOT/"Assets/Levels")
    p.add_argument("--count",type=int,default=50)
    p.add_argument("--limit",type=int,default=1_000_000)
    opt=p.parse_args(argv)
    try:
        rules=load_rules(ROOT)
        files=sorted(opt.levels.glob("Level_*.asset"))
        if [f.stem for f in files] != [f"Level_{i:02}" for i in range(1,opt.count+1)] or not files:
            raise ValueError(f"expected contiguous {opt.count}-stage content")
        shapes,mechanics,titles,hints,rows=set(),{},set(),set(),[]
        for path in files:
            lvl=load_asset(path)
            for text,seen,label in ((lvl.title,titles,"display title"),(lvl.hint,hints,"hint")):
                key=text.strip().casefold()
                if not key or key in seen: raise ValueError(f"{lvl.name}: empty or repeated {label}")
                seen.add(key)
            tactical=mechanical_key(lvl)
            if tactical in mechanics: raise ValueError(f"{lvl.name}: duplicate puzzle of {mechanics[tactical]} incl rotation/reflection and relabelled wires")
            mechanics[tactical]=lvl.name
            shapes.add(shape_key(lvl))
            row=certify(lvl,rules,opt.limit)
            rows.append(row)
            extra = ""
            if row["rotor_control"] is not None:
                lab=row["rotor_control"]; extra=f"; no-yaw control: same route wins={lab['same_route_wins']}, minimum={lab['minimum']}"
                if lab["same_route_wins"]:
                    raise ValueError(f"{lvl.name}: neutral floor without the spin bit still wins on the identical route")
            print(f"{lvl.name}: {row['symmetries']}/{row['symmetries']} symmetries preserve par={row['par']}; goal-only lower bound {row['par']-row['strict_extra']}{extra}",flush=True)
        for i in range(0,len(rows),10):
            chapter=rows[i:i+10]; pars=[r['par'] for r in chapter]
            print(f"Chapter {i//10+1}: S moves min/median/max {min(pars)}/{statistics.median(pars):g}/{max(pars)}; "
                  f"{sum(r['rolls'] for r in chapter)} physical rolls across reference paths")
        print(f"PASS: {len(mechanics)} distinct mechanic layouts; {len(shapes)} distinct floor silhouettes under rotation/reflection; "
              f"{sum(r['symmetries'] for r in rows)} transformed shortest-path checks ({sum(r['states'] for r in rows):,} expanded states); "
              f"{sum(r['strict_extra']>0 for r in rows)} boards where objectives require a longer route than reaching the ring alone.")
        return 0
    except (ValueError,OSError,BudgetExceeded,ReplayError) as exc:
        print("FAIL: "+str(exc),file=sys.stderr)
        return 1


if __name__=="__main__":
    sys.exit(main())
