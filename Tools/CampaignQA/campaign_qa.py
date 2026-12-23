#!/usr/bin/env python3
"""Prove, replay, or audit Cube Shift campaign data. Run with -B to avoid pycache."""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from asset_contract import check_rig, check_level_file
from level_data import (WORDS, ANY, BRIDGE, BUTTON, DIRS, DOOR, GOAL, GREEN, ICE, ICE_MIDDLE, JUMP,
                        ONE, PLATE, RED, RED_FACE, TURNTABLE, YELLOW, DataError, Level, load_asset, load_rules,
                        parse_route, validate)
from model import Board, BudgetExceeded, POSES, ReplayError, Trace, replay, shortest

ROOT = Path(__file__).resolve().parents[2]


def solution_row(level: Level, rules, limit: int):
    issues = validate(level)
    if issues:
        raise DataError(f"{level.name}: " + "; ".join(issues))
    board = Board(level, rules)
    proof = shortest(board, limit)
    if proof.route is None:
        raise ReplayError(f"{level.name}: no objective-complete route ({proof.expanded} states exhausted)")
    details = replay(board, proof.route)
    return {"level": level.name, "title": level.title, "minimum_moves": len(proof.route),
            "route": proof.route, "solution": ", ".join(WORDS[d] for d in proof.route),
            "physical_rolls": details["physical_rolls"], "required_mask": level.required,
            "completed_mask": details["completed_mask"], "par_moves": level.par,
            "expanded": proof.expanded, "visited": proof.visited}, board


def audit_row(level: Level, rules, limit):
    r, board = solution_row(level, rules, limit)
    issues = []
    declared = None
    try:
        declared = parse_route(level.solution)
        checked = replay(board, declared)
        r["authored_physical_rolls"] = checked["physical_rolls"]
    except (DataError, ReplayError) as exc:
        issues.append("authored route: " + str(exc))
    if declared is not None and len(declared) != r["minimum_moves"]:
        issues.append(f"authored route has {len(declared)} manual moves, minimum is {r['minimum_moves']}")
    if level.par != r["minimum_moves"]:
        issues.append(f"parMoves {level.par!r} != proven minimum {r['minimum_moves']}")
    r["authored_route"] = declared
    return r, issues


def table(rows):
    lines = [
        "# Cube Shift: campaign minimum-move certificates", "",
        "Generated from the saved assets and tile prefabs, independently of their supplied solutions.",
        "Recompute: `python3 -B Tools/CampaignQA/campaign_qa.py check --proof Tools/CampaignQA/proof.md --oracle Tools/CampaignQA/turns.tsv --probes Tools/CampaignQA/probes.tsv --verify-proof`.",
        "`U/R/D/L` are arrows (+Z/+X/−Z/−X). Each character is one accepted, manual input.",
        "Rolls include automatic travel; expansions count distinct settled states searched before the first victory.",
        "The route column replays the authored S solution. Multiple equal optima are possible.", "",
        f"Across {len(rows)} levels: **{sum(r['minimum_moves'] for r in rows)} manual inputs** and **{sum(r['authored_physical_rolls'] for r in rows)} physical rolls** on these S paths.", "",
        "Objective bit values: crack 1, button 2, jump 4, ice 8, plate 16, bridge landing 32, spent fuse 64, turntable 128; masks add the required bits.", "",
        "| Level | Stage | Required mask | S = minimum | Physical rolls | BFS expansions | One optimal input string |",
        "|:---|:---|---:|---:|---:|---:|:---|"]
    for r in rows:
        title = r['title'].replace('|', '&#124;').replace('\n',' ')
        lines.append(f"| {r['level']} | {title} | {r['required_mask']} | {r['minimum_moves']} | "
                     f"{r['authored_physical_rolls']} | {r['expanded']} | `{r['authored_route']}` |")
    return "\n".join(lines) + "\n"


def stamp(board, state):
    # C# CubeFace assigns White=0; RequiredCubeFace (data) starts White=1.
    faces = "".join(str(face - 1) for face in POSES[state.pose])
    dynamic = []
    for i, tile in enumerate(board.tiles):
        bit = board.bits[i]
        if tile.kind == BUTTON:
            dynamic.append("1" if state.buttons & bit else "0")
        elif tile.kind == DOOR:
            dynamic.append("1" if state.doors & bit else "0")
        elif tile.kind == BRIDGE:
            dynamic.append("1" if state.bridges & bit else "0")
        elif tile.kind == PLATE:
            dynamic.append("1" if state.used_plates & bit else "0")
        elif tile.kind == ONE:
            dynamic.append("3" if state.spent & bit else "1" if state.pos == i else "0")
        elif tile.kind == RED:
            armed = (state.pos == i and board.rules.red_enabled and
                     (not board.rules.red_needs_red or POSES[state.pose][1] == RED_FACE))
            dynamic.append("x" if state.cooling & bit else "a" if armed else "0")
    x,z = board.tiles[state.pos].xy
    return f"{x}\t{z}\t{faces}\t{state.done}\t{''.join(dynamic) or '-'}"


def oracle_rows(board: Board, route: str):
    """Cross-language per-turn oracle for real Unity, not just its final state."""
    state = board.initial
    lines = []
    for turn, direction in enumerate("-" + route):
        if turn:
            state = board.advance(state, direction)
            if state is None:
                raise ReplayError(f"oracle failed at input {turn}")
        lines.append(f"{board.level.name}\t{turn}\t{direction}\t{stamp(board,state)}")
    return lines


def probe_rows(board: Board, route: str):
    """Pick distinct *alternative* actions at reachable boundaries, never force a state.
    A reference path alone fails to detect runtimes which accept forbidden shortcuts.
    For each stage use at most one of each case, in deterministic anchor/input order.
    """
    state = board.initial
    out, seen = [], set()
    for anchor, main in enumerate(route):
        for direction in DIRS:
            if direction == main: continue
            trace=Trace()
            alt = board.advance(state,direction,trace)
            dest = board.neighbours[state.pos][DIRS.index(direction)]
            kind = board.kinds[dest] if dest >= 0 else None
            case = "alternate-step"
            result, expected = "MOVE", alt
            if alt is None:
                expected = state
                if trace.reason.startswith("blocked:"):
                    result = "BLOCK"
                    if dest >= 0 and abs(board.heights[state.pos]-board.heights[dest])>1: case="height-wall"
                    elif kind==DOOR: case="closed-door"
                    elif kind==BRIDGE: case="inactive-bridge"
                    else: raise AssertionError(f"lost preflight rejection cause: {trace.reason}")
                elif trace.reason.startswith("fell:"):
                    result = "RECOVER"
                    if "jump" in trace.reason: case="jump-void"
                    elif "ice" in trace.reason: case="ice-void"
                    elif kind==RED: case="cooling-red"
                    elif kind==ONE: case="spent-fuse"
                    else: case="edge"
                else: raise AssertionError(f"unexpected rejection: {trace.reason}")
            else:
                if board.won(alt):
                    continue  # a completed run is intentionally not rewindable in play mode
                t = board.tiles[alt.pos]
                bottom=POSES[alt.pose][1]
                if t.kind==GOAL: case="early-goal"
                elif t.kind==BUTTON:
                    need=t.face or (YELLOW if board.rules.button_needs_yellow else ANY)
                    if board.rules.button_once and state.buttons & board.bits[alt.pos]: case="spent-button"
                    else: case="button-wrong-face" if need and need!=bottom else "button-accepted"
                elif t.kind==PLATE:
                    if t.single and state.used_plates & board.bits[alt.pos]: case="spent-plate"
                    elif t.face and t.face!=bottom: case="plate-wrong-face"
                    else: case="plate-accepted"
                elif t.kind in (ICE,ICE_MIDDLE): case="ice-braked"
                elif t.kind==JUMP:
                    case=("jump-wrong-face" if board.rules.jump_needs_green and bottom!=GREEN else "jump-braked")
                elif t.kind==TURNTABLE: case="turntable-entry"
                elif t.kind==BRIDGE: case="active-bridge"
                elif t.kind==ONE: case="fresh-fuse"
                elif t.kind==RED: case="red-entry"
                elif trace.rolls>1: case="forced-run"
            if case in seen: continue
            seen.add(case)
            out.append(f"{board.level.name}\t{anchor}\t{direction}\t{result}\t{case}\t{stamp(board,expected)}")
        state=board.advance(state,main)
        if state is None: raise ReplayError(f"probe anchor failed at turn {anchor}")
    return out


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    solve = sub.add_parser("solve", help="search one asset, ignoring its supplied route/par")
    solve.add_argument("asset", type=Path)
    solve.add_argument("--json", action="store_true")
    play = sub.add_parser("replay", help="replay strict U/R/D/L or a comma-separated full-name route")
    play.add_argument("asset", type=Path)
    play.add_argument("route", nargs="?", help="default: the asset's verifiedSolution")
    play.add_argument("--trace", action="store_true", help="include coordinates, bottom faces and events")
    check = sub.add_parser("check", help="prove and replay every campaign asset, fail if a par/route is wrong")
    check.add_argument("--levels", type=Path, default=ROOT/"Assets/Levels")
    check.add_argument("--count", type=int, default=50, help="expected consecutive level count")
    check.add_argument("--proof", type=Path, help="destination for the deterministic Markdown certificate")
    check.add_argument("--oracle", type=Path, help="cross-language per-turn TSV expected by the Unity Play Mode harness")
    check.add_argument("--probes", type=Path, help="bounded alternative-input TSV for real rollback/blocking/wrong-face checks")
    check.add_argument("--verify-proof", action="store_true", help="compare --proof without writing")
    check.add_argument("--json", action="store_true")
    for c in (solve, check):
        c.add_argument("--limit", type=int, default=1_000_000, help="state budget per board; never approximates")
    args = parser.parse_args(argv)
    try:
        rules = load_rules(ROOT)
        if args.command in ("solve", "replay"):
            level = load_asset(args.asset)
            if args.command == "solve":
                r, _ = solution_row(level, rules, args.limit)
                print(json.dumps(r, ensure_ascii=False) if args.json else
                      f"{r['level']} | minimum {r['minimum_moves']} | {r['route']} | {r['expanded']} states expanded")
            else:
                issues = validate(level)
                if issues:
                    raise DataError("; ".join(issues))
                route = parse_route(level.solution if args.route is None else args.route)
                print(json.dumps(replay(Board(level, rules), route, detailed=args.trace), ensure_ascii=False, indent=2))
            return 0
        if args.verify_proof and not (args.proof or args.oracle or args.probes):
            parser.error("--verify-proof requires --proof, --oracle or --probes")
        if args.count < 1:
            parser.error("--count must be positive")
        files = sorted(args.levels.glob("Level_*.asset"))
        expected = [f"Level_{n:02}.asset" for n in range(1, args.count+1)]
        if [p.name for p in files] != expected:
            raise DataError("campaign file sequence mismatch: missing=" +
                            str(sorted(set(expected)-{p.name for p in files})) + " extra=" +
                            str(sorted({p.name for p in files}-set(expected))))
        script_guid = check_rig(ROOT)
        rows, problems = [], []
        oracle = ["level\tturn\tinput\tx\tz\tfaces_TBFBkLR\tcompleted\tdynamic"]
        probes = ["level\tanchor\tinput\taction\tcase\tx\tz\tfaces_TBFBkLR\tcompleted\tdynamic"]
        for p in files:
            try:
                check_level_file(p, script_guid)
                lv = load_asset(p)
                if lv.name != p.stem:
                    problems.append(f"{p.name}: unstable internal level id {lv.name!r}")
                r, errs = audit_row(lv, rules, args.limit)
                if not errs and (args.oracle or args.probes):
                    board = Board(lv,rules)
                    if args.oracle: oracle.extend(oracle_rows(board, r["authored_route"]))
                    if args.probes: probes.extend(probe_rows(board, r["authored_route"]))
                rows.append(r)
                problems += [f"{lv.name}: {e}" for e in errs]
                if not args.json:
                    print(f"{lv.name}: {r['minimum_moves']:3} inputs / {r['physical_rolls']:3} roll(s) | "
                          f"{'PASS' if not errs else 'FAIL'}", flush=True)
            except (OSError, ValueError, BudgetExceeded) as exc:
                problems.append(f"{p.name}: {exc}")
        if not problems:
            for path, result in ((args.proof, table(rows) if args.proof else ""),
                                 (args.oracle, "\n".join(oracle) + "\n"),
                                 (args.probes, "\n".join(probes) + "\n")):
                if not path:
                    continue
                if args.verify_proof:
                    if path.read_text(encoding="utf-8") != result:
                        problems.append(f"{path}: output stale; recompute and inspect changes")
                else:
                    path.write_text(result, encoding="utf-8", newline="\n")
        if args.json:
            print(json.dumps({"rows": rows, "problems": problems}, ensure_ascii=False))
        if problems:
            for p in problems:
                print("FAIL: " + p, file=sys.stderr)
            return 1
        if not args.json:
            print(f"PASS: {len(rows)}/{args.count} exact S targets and complete player-input replays.")
        return 0
    except (OSError, ValueError, BudgetExceeded) as e:
        print("FAIL: " + str(e), file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
