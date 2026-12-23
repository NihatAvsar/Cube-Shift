"""Independent hand-derived examples, including regressions that formerly passed."""
from __future__ import annotations

import contextlib
import io
import sys
import tempfile
import unittest
from dataclasses import replace
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from campaign_qa import audit_row, main, oracle_rows, probe_rows, stamp
from level_data import (ACTIVATE, ANY, BLUE, BREAK, BRIDGE, BUTTON, CROSS_BRIDGE, DEACTIVATE, DIRS,
                        DOOR, FACES, GOAL, GREEN, ICE, JUMP, LEAP, NORMAL, ONE, PLATE, PRESS_BUTTON,
                        PRESS_PLATE, PURPLE, RED, RED_FACE, SLIDE, SPEND_ONE, SPIN, START, TOGGLE, TURNTABLE, WHITE,
                        YELLOW, DataError, Level, Rules, Tile, load_asset, load_rules, parse_route, validate)
from model import Board, BudgetExceeded, HOME, POSES, ROLLS, YAW_CW, ReplayError, Trace, replay, shortest

ROOT = HERE.parents[1]
KIND = {"S": START, "G": GOAL, ".": NORMAL, "r": RED, "b": BUTTON, "d": DOOR,
        "j": JUMP, "i": ICE, "p": PLATE, "t": BRIDGE, "o": ONE, "@": TURNTABLE}


def board(*rows, required=0, variants=None, rules=Rules()):
    """Drawn top (+Z) to bottom. # is absent floor; no implicit rectangle walls."""
    variants = variants or {}
    width = max(map(len, rows)); height = len(rows)
    tiles = []
    for z, line in enumerate(reversed(rows)):
        for x, char in enumerate(line):
            if char == "#":
                continue
            base, options = variants.get(char, (char, {}))
            basic = {"link": "door"} if base in "bd" else {"link": "bridge"} if base in "pt" else {}
            if base == "t":
                basic["active"] = False
            tiles.append(Tile((x, z), KIND[base], **(basic | options)))
    start = next(t.xy for t in tiles if t.kind == START)
    return Board(Level("test", width, height, start, required, tuple(tiles)), rules)


def take(b, route, s=None):
    s = b.initial if s is None else s
    for i, d in enumerate(route):
        trace = Trace()
        s = b.advance(s, d, trace)
        if s is None:
            raise AssertionError(f"unexpected failure at {route[:i+1]}: {trace.reason}")
    return s


class OrientationTests(unittest.TestCase):
    def test_actual_identity_and_first_bottom_faces(self):
        self.assertEqual([FACES[x] for x in HOME], ["Blue","White","Green","Purple","Red","Yellow"])
        self.assertEqual([POSES[ROLLS[0][d]][1] for d in range(4)], [GREEN,YELLOW,PURPLE,RED_FACE])

    def test_24_distinct_physical_poses_and_inverses(self):
        self.assertEqual(len(set(POSES)), 24)
        for p in range(24):
            for di in range(4):
                self.assertEqual(ROLLS[ROLLS[p][di]][(di+2)%4], p)
                got = p
                for _ in range(4): got = ROLLS[got][di]
                self.assertEqual(got, p)
            self.assertEqual(set(POSES[p]), set(range(1,7)))

    def test_path_history_changes_orientation_on_same_coordinate(self):
        b = board("..", "S.")
        s = take(b, "URDL")
        self.assertEqual(s.pos, b.initial.pos)
        self.assertNotEqual(s.pose, b.initial.pose)

    def test_post_roll_face_not_spawn_face_or_requested_direction(self):
        good = board("SbdG", required=PRESS_BUTTON, variants={"b": ("b", {"face": YELLOW})})
        self.assertTrue(replay(good, "RRR")["won"])
        bad = board("SbdG", required=PRESS_BUTTON, variants={"b": ("b", {"face": WHITE})})
        self.assertEqual(take(bad,"R").done, 0)
        self.assertIsNone(shortest(bad).route)

    def test_orientation_loops_permit_nontrivial_gate(self):
        b = board("..##", "SbdG", required=PRESS_BUTTON, variants={"b": ("b", {"face": GREEN})})
        route = shortest(b).route
        self.assertIsNotNone(route)
        self.assertGreater(len(route), 3)
        self.assertTrue(replay(b, route)["won"])


class GatingTests(unittest.TestCase):
    def test_goal_without_objectives_does_not_advance(self):
        b = board("r#", "SG", required=BREAK)
        s = take(b, "R")
        self.assertEqual(b.kinds[s.pos], GOAL)
        self.assertFalse(b.won(s))
        with self.assertRaisesRegex(ReplayError, "missing: RedBreakable"): replay(b,"R")
        self.assertEqual(shortest(b).route, "UDR")
        self.assertTrue(replay(b,"UDR")["won"])

    def test_token_after_victory_not_silently_ignored(self):
        with self.assertRaisesRegex(ReplayError, "follows a completed"):
            replay(board("SG."), "RR")

    def test_independent_button_links_and_multiple_recipient_doors(self):
        b = board("SbddqG", variants={"q": ("d", {"link": "other"})})
        s = take(b,"RRR")
        self.assertTrue(s.done & PRESS_BUTTON)
        self.assertEqual(s.doors.bit_count(), 2)
        self.assertIsNone(b.advance(s,"R"))

    def test_any_button_delegates_to_actual_prefab_fallback(self):
        no_gate = board("SbG", required=PRESS_BUTTON)
        self.assertTrue(b_won(no_gate, "RR"))
        red_default = board("G", "b", "S", required=PRESS_BUTTON, rules=Rules(button_needs_yellow=True))
        self.assertFalse(take(red_default,"U").done & PRESS_BUTTON)

    def test_plate_cannot_claim_bridge_traversal_objective(self):
        b = board("SpG", "##t", required=PRESS_PLATE | CROSS_BRIDGE)
        s = take(b,"RR")
        self.assertTrue(s.done & PRESS_PLATE)
        self.assertFalse(s.done & CROSS_BRIDGE)
        self.assertFalse(b.won(s))
        self.assertTrue(b_won(b, "RRDU"))

    def test_initially_active_inverse_bridges_swap_individually(self):
        b = board("#aG#", "Spbt", variants={"p": ("p", {"mode": TOGGLE}),
                  "a": ("t", {"active": True}), "b": ("t", {"active": False})})
        s = take(b, "R")
        self.assertEqual(s.bridges.bit_count(), 2)  # b and t on, a off
        self.assertIsNone(b.advance(s,"U"))
        self.assertTrue(take(b,"R",s).done & CROSS_BRIDGE)
        again = take(b, "LR", s)
        self.assertEqual(again.bridges, b.initial.bridges)

    def test_wrong_color_plate_does_not_consume_single_use(self):
        b = board("..#", "SpG", variants={"p": ("p", {"face": GREEN,"mode": TOGGLE,"single": True})})
        s = take(b, "R")
        self.assertEqual((s.used_plates, s.done), (0,0))

    def test_single_use_toggle_does_not_flip_again(self):
        b = board("SptG", variants={"p": ("p", {"mode": TOGGLE, "single": True})})
        s = take(b, "RLR")
        self.assertEqual(s.used_plates.bit_count(), 1)
        self.assertEqual(s.bridges.bit_count(), 1)
        self.assertTrue(b_won(b, "RLRRR"))

    def test_active_deactive_and_repeated_toggle(self):
        b = board("SpqtG", variants={"q": ("p", {"mode": DEACTIVATE})})
        self.assertEqual(take(b,"R").bridges.bit_count(), 1)
        s = take(b,"RR")
        self.assertEqual(s.bridges, 0)
        self.assertIsNone(b.advance(s,"R"))

    def test_single_use_is_independent_even_with_same_link(self):
        opts = ("p", {"mode": TOGGLE, "single": True})
        b = board("SpqtG", variants={"p":opts, "q":opts})
        s = take(b,"RR")
        self.assertEqual(s.used_plates.bit_count(), 2)
        self.assertEqual(s.bridges, 0)

    def test_height_up_and_down_two_levels_block_without_reorienting(self):
        high = board("ShG", variants={"h": (".", {"height": 2})})
        self.assertIsNone(high.advance(high.initial, "R"))
        down = board("ShG", variants={"S": ("S", {"height": 2}), "h": (".",{"height":0})})
        self.assertIsNone(down.advance(down.initial, "R"))
        good = board("ShG", variants={"h": (".",{"height":1})})
        self.assertTrue(b_won(good, "RR"))


def b_won(b, route):
    return replay(b, route)["won"]


class MotionTests(unittest.TestCase):
    def test_ice_jump_chain_one_input_seven_rotations(self):
        b = board("Sij#iiiG", required=SLIDE|LEAP)
        r = replay(b, "R", detailed=True)
        self.assertEqual((r["manual_moves"], r["physical_rolls"], r["ending_xy"]),
                         (1,7,(7,0)))
        self.assertEqual(r["ending_bottom"], "Red")
        self.assertTrue(r["turns"][0]["landings"][2]["intermediate"])
        self.assertEqual(r["completed_mask"], SLIDE | LEAP)

    def test_ice_carries_incoming_direction_not_down_axis(self):
        for b, d in ((board("G","i","S"),"U"),(board("S","i","G"),"D"),
                     (board("SiG"),"R"),(board("GiS"),"L")):
            self.assertEqual(replay(b,d)["physical_rolls"], 2)
            self.assertEqual(shortest(b).route, d)

    def test_closed_door_blocks_carry_not_a_missing_floor(self):
        b = board("SidG")
        s = take(b, "R")
        self.assertEqual(b.tiles[s.pos].xy,(1,0))
        self.assertFalse(s.done & SLIDE)
        self.assertIsNone(b.advance(s,"R"))

    def test_void_is_fatal_not_safe_ice_stop(self):
        b = board("Si#G")
        trace = Trace()
        self.assertIsNone(b.advance(b.initial,"R",trace))
        self.assertIn("ice continued into a hole", trace.reason)

    def test_jump_preflights_entire_arc(self):
        for row in ("SjdG","Sj.dG","SjtG","Sj.tG"):
            b = board(row)
            s = take(b,"R")
            self.assertEqual(b.tiles[s.pos].xy,(1,0))
            self.assertEqual(POSES[s.pose][1], YELLOW)
            self.assertFalse(s.done & LEAP)

    def test_jump_over_void_preserves_height_until_touchdown(self):
        b = board("Sj#G", variants={"G": ("G",{"height":1})}, required=LEAP)
        self.assertEqual(replay(b,"R")["physical_rolls"],3)
        wall = board("Sj#G", variants={"G": ("G",{"height":2})})
        self.assertEqual(wall.tiles[take(wall,"R").pos].xy,(1,0))
        stair = board("SjhG", variants={"h": (".",{"height":1}), "G": ("G",{"height":2})})
        self.assertTrue(b_won(stair, "R"))

    def test_jump_skips_goals_plates_and_one_time(self):
        b = board("SjG.")
        s = take(b,"R")
        self.assertEqual(b.tiles[s.pos].xy,(3,0))
        self.assertFalse(b.won(s))
        b = board("SjpG", required=PRESS_PLATE)
        s = take(b,"R")
        self.assertFalse(s.done & PRESS_PLATE)
        b = board("SjoG", required=SPEND_ONE)
        s = take(b,"R")
        self.assertEqual(s.spent,0)
        self.assertFalse(b.won(s))

    def test_jump_void_destination_is_not_a_successful_route(self):
        b = board("Sj.#G")
        with self.assertRaisesRegex(ReplayError, "jump landing lacks support"): replay(b,"R")

    def test_configurable_green_prefab(self):
        b = board("Sj#G", rules=Rules(jump_needs_green=True))
        s = take(b, "R")  # yellow on pad
        self.assertEqual(b.tiles[s.pos].xy, (1,0))
        self.assertFalse(s.done & LEAP)
        b = board("G","#","j","S", rules=Rules(jump_needs_green=True))
        self.assertTrue(b_won(b,"U"))

    def test_one_time_fires_on_departure_not_entry_and_never_recovers(self):
        b = board("....", "So.G", required=SPEND_ONE)
        s = take(b, "R")
        self.assertFalse(s.done & SPEND_ONE)
        s = take(b, "R", s)
        self.assertTrue(s.done & SPEND_ONE)
        self.assertIsNone(b.advance(s, "L"))
        s = take(b, "UD", s)
        self.assertIsNone(b.advance(s, "L"))

    def test_red_is_safe_while_occupied_then_absent_for_exactly_one_accepted_turn(self):
        b = board("....", "Sr.G", required=BREAK)
        s = take(b,"R")
        self.assertEqual((s.done, s.cooling), (BREAK,0))
        s = take(b,"R",s)
        self.assertEqual(s.cooling.bit_count(),1)
        self.assertIsNone(b.advance(s, "L"))  # hole, no committed move, no aging
        self.assertIsNone(b.advance(s, "D"))
        s = take(b, "U", s)
        self.assertEqual(s.cooling, 0)
        s = take(b,"DL",s)
        self.assertEqual(b.tiles[s.pos].kind, RED)

    def test_two_red_tiles_age_independently(self):
        b = board("Srr.G")
        a = take(b,"RR")
        c = take(b,"R",a)
        self.assertNotEqual(a.cooling,c.cooling)
        self.assertEqual(a.cooling.bit_count(),1)
        self.assertEqual(c.cooling.bit_count(),1)

    def test_forced_substeps_do_not_age_red(self):
        b = board("SriiG")
        s = take(b,"RR")
        self.assertEqual(b.tiles[s.pos].xy,(4,0))
        self.assertEqual(s.cooling.bit_count(),1)

    def test_red_face_requirement_reads_prefab(self):
        b = board("SrG", rules=Rules(red_needs_red=True))
        s = take(b,"RR")
        self.assertEqual((s.done, s.cooling), (0,0))
        reverse = board("GrS",rules=Rules(red_needs_red=True),required=BREAK)
        self.assertTrue(b_won(reverse,"LL"))


class RecoveryAndCoverageTests(unittest.TestCase):
    def test_every_stage_boundary_in_a_plain_corridor_can_still_win(self):
        from recovery import analyze
        r=analyze(board("S.G"))
        self.assertEqual((r.states,r.dead,r.frontier,r.terminal),(3,0,0,0))

    def test_chosen_fuse_can_create_a_terminal_sink_recoverable_by_one_undo(self):
        from recovery import analyze
        b=board("G##","So.")
        r=analyze(b)
        self.assertGreater(r.dead,0)
        self.assertEqual((r.terminal,r.repeatable,r.finite_depth),(1,0,1))
        self.assertEqual((r.before,r.losing),("R","R"))
        self.assertTrue(b_won(b,r.before+r.winning_from_before))

    def test_cycle_can_outlast_finite_undo_even_though_first_losing_move_rewinds(self):
        from recovery import analyze, stable_loop
        b=board("G###","So..")
        r=analyze(b)
        self.assertGreater(r.repeatable,0)
        self.assertEqual(r.terminal,0)
        dead=take(b,r.before+r.losing)
        approach,loop=stable_loop(b,dead)
        entry=take(b,approach,dead)
        self.assertEqual(take(b,loop,entry),entry)
        self.assertEqual(approach[-1],loop[-1])

    def test_optional_switch_can_be_on_a_reachable_tile_but_never_accept_a_face(self):
        from recovery import analyze
        # One-dimensional red/blue rotation orbit: Green is never underneath.
        b=board("SbgG",variants={"b":("b",{"face":GREEN}),"g":(".",{})})
        r=analyze(b)
        self.assertFalse(r.inaccessible)
        self.assertEqual(r.unfirable,["YellowButton(1, 0)"])

    def test_full_graph_includes_last_direction_and_locked_terminal_is_not_playable_anchor(self):
        from full_graph import enumerate_cases
        rows=[]
        n,wins,counts,longest=enumerate_cases(board("S.G"),100,rows.append)
        self.assertEqual(n,3)  # fresh start, normal, returned start (same colors, new last direction)
        self.assertEqual((wins,sum(counts.values()),longest),(1,12,2))
        self.assertEqual(rows[0],"id\tprefix\tanchor\tU\tR\tD\tL\n")
        entries=[row.rstrip("\n").split("\t") for row in rows[1:]]
        self.assertEqual({row[1] for row in entries},{"-","R","RL"})
        self.assertEqual(entries[0][2],entries[2][2])  # direction encoded in the executable prefix
        self.assertTrue(any(c.startswith("WIN|") for row in entries for c in row[3:]))
        self.assertTrue(any("RECOVER|=" in row for row in entries))

    def test_full_graph_budget_fails_instead_of_writing_a_partial_success(self):
        from full_graph import enumerate_cases
        with self.assertRaisesRegex(BudgetExceeded,"INCOMPLETE"):
            enumerate_cases(board("SG"),1,lambda x:None)

class BranchOracleTests(unittest.TestCase):
    def test_distinguishes_rejected_fall_and_rewindable_alternative(self):
        b = board("d##","SbG",required=PRESS_BUTTON)
        rows=[row.split("\t") for row in probe_rows(b,"RR")]
        self.assertIn(("BLOCK","closed-door"), {(r[3],r[4]) for r in rows})
        self.assertIn(("RECOVER","edge"), {(r[3],r[4]) for r in rows})
        self.assertIn(("MOVE","alternate-step"), {(r[3],r[4]) for r in rows})
        for r in rows:
            if r[3] in ("BLOCK","RECOVER") and r[1]=="0":
                self.assertEqual("\t".join(r[5:]), stamp(b,b.initial))

    def test_button_and_non_single_plate_light_are_individual_undoable_flags(self):
        b=board("SbbdpG",variants={"p":("p",{"mode":ACTIVATE})})
        s = take(b,"R")
        self.assertEqual(s.buttons.bit_count(),1)
        self.assertEqual(s.doors.bit_count(),1)
        s = take(b,"R",s)
        self.assertEqual(s.buttons.bit_count(),2)
        self.assertEqual(s.doors.bit_count(),1)
        s = take(b,"RR",s)
        self.assertEqual(s.used_plates.bit_count(),1)
        self.assertEqual(stamp(b,s).split("\t")[-1],"1111")

    def test_one_time_stamp_tracks_first_touch_then_permanent_departure(self):
        b=board("SoG",required=SPEND_ONE)
        rows=oracle_rows(b,"RR")
        self.assertEqual([r.split("\t")[-1] for r in rows],["0","1","3"])

    def test_case_label_is_not_duplicated_or_after_a_win(self):
        b=board("...","S.G")
        route="RR"
        rows=[row.split("\t") for row in probe_rows(b,route)]
        self.assertEqual(len({r[4] for r in rows}),len(rows))
        for row in rows:
            self.assertLess(int(row[1]),len(route))
            self.assertNotEqual(row[2],route[int(row[1])])


class TurntableTests(unittest.TestCase):
    def test_clockwise_yaw_old_left_is_new_front_and_four_spins_are_identity(self):
        for p,faces in enumerate(POSES):
            yawed = POSES[YAW_CW[p]]
            self.assertEqual(yawed, (faces[0],faces[1],faces[4],faces[5],faces[3],faces[2]))
            self.assertEqual(YAW_CW[YAW_CW[YAW_CW[YAW_CW[p]]]],p)

    def test_rotor_is_necessary_even_ignoring_the_spin_objective(self):
        from invariants import rotor_control
        b = board("S@bdG",required=SPIN|PRESS_BUTTON,variants={"b":("b",{"face":GREEN})})
        self.assertEqual(shortest(b).route,"RRRR")
        s = take(b,"R")
        self.assertEqual(POSES[s.pose][1],YELLOW)  # yaw preserves bottom
        self.assertEqual(POSES[s.pose][5],GREEN)  # old front is new right
        self.assertEqual(s.done,SPIN)
        self.assertTrue(b_won(b,"RRRR"))
        lab = rotor_control(replace(b.level,solution="RRRR"),b.rules,1000)
        self.assertFalse(lab["same_route_wins"])
        self.assertIsNone(lab["minimum"])

    def test_ice_and_jump_final_landings_spin_but_intermediate_does_not(self):
        for raw,mask,rolls in (("Si@G",SLIDE|SPIN,2),("Sj#@G",LEAP|SPIN,3),("Sj@G",LEAP,3)):
            b=board(raw)
            r=replay(b,"R",require_win=False)
            self.assertEqual((r["completed_mask"],r["physical_rolls"]),(mask,rolls))
            p=0
            for _ in range(rolls): p=ROLLS[p][1]
            self.assertEqual(take(b,"R").pose,YAW_CW[p] if mask & SPIN else p)

    def test_reentry_spins_again_not_single_use(self):
        b=board("S@.G")
        first=take(b,"R")
        plain=ROLLS[ROLLS[first.pose][1]][3]
        again=take(b,"RL",first)
        self.assertEqual(again.pos,first.pos)
        self.assertEqual(again.pose,YAW_CW[plain])
        self.assertNotEqual(again.pose,first.pose)

    def test_chirality_excludes_reflections(self):
        from invariants import transforms
        self.assertEqual(len(transforms(board("S@G").level)),4)
        self.assertEqual(len(transforms(board("S.G").level)),8)


class DataAndProofTests(unittest.TestCase):
    def test_wrong_s_target_fails_even_with_a_valid_route(self):
        b = board("S.........G")
        level = replace(b.level, par=8, solution="R"*10)
        row, issues = audit_row(level, Rules(), 1000)
        self.assertEqual(row["minimum_moves"],10)
        self.assertIn("parMoves 8 != proven minimum 10",issues)

    def test_long_but_replayable_authored_route_fails_clean_par(self):
        b = board("S.G")
        row, issues = audit_row(replace(b.level,par=2,solution="RLRR"),Rules(),1000)
        self.assertEqual(row["minimum_moves"],2)
        self.assertTrue(any("4 manual moves, minimum is 2" in e for e in issues))

    def test_prose_does_not_get_misread_as_a_route(self):
        self.assertEqual(parse_route("Up, Right, Down, Left"),"URDL")
        self.assertEqual(parse_route("u r d l"),"URDL")
        for s in ("Down/Up(toggle C)", "Right, evade", "R,,L","S","rr?","Left,"):
            with self.subTest(s=s), self.assertRaises(DataError): parse_route(s)

    def test_search_has_no_oracle_or_rank_as_input(self):
        b = board("S.G")
        wrong = Board(replace(b.level, solution="jump, win!", par=-3))
        self.assertEqual(shortest(wrong).route,"RR")

    def test_disconnected_and_budget_results_are_not_conflated(self):
        b = board("S#G")
        self.assertIsNone(shortest(b).route)
        with self.assertRaisesRegex(BudgetExceeded,"UNKNOWN"): shortest(board("S.G"),limit=1)

    def test_minimum_counts_actions_not_physical_distance(self):
        b = board("SiiG","....")
        self.assertEqual(shortest(b).route,"R")
        self.assertEqual(replay(b,"R")["physical_rolls"],3)

    def test_bad_assets_have_actionable_errors(self):
        b = board("SbG", required=SPEND_ONE)
        errors = "; ".join(validate(b.level))
        self.assertIn("has no YellowDoor",errors)
        self.assertIn("no matching tile: OneTime",errors)
        problems = validate(replace(b.level, tiles=b.tiles + (b.tiles[0],), required=256))
        self.assertTrue(any("duplicate coordinate" in e for e in problems))
        self.assertTrue(any("unknown objective" in e for e in problems))
        self.assertTrue(any("exactly one Start" in e for e in problems))

    def test_parser_defaults_and_folded_routes(self):
        raw = """%YAML 1.1
MonoBehaviour:
  levelName: Level_07
  width: 3
  height: 1
  tileSize: 1
  startPosition: {x: 0, y: 0}
  requiredObjectives: 0
  tiles:
  - coordinate: {x: 0, y: 0}
    tileType: 2
  - coordinate: {x: 1, y: 0}
    tileType: 1
  - coordinate: {x: 2, y: 0}
    tileType: 3
  verifiedSolution: Right,
    Right
  displayName: 'O''Brien'
  parMoves: 2
"""
        with tempfile.TemporaryDirectory() as temp:
            path=Path(temp)/"level.asset"
            path.write_text(raw, encoding="utf-8", newline="\n")
            lv=load_asset(path)
            self.assertEqual((lv.par,lv.title,parse_route(lv.solution)),(2,"O'Brien","RR"))
            self.assertEqual(validate(lv),[])
            self.assertEqual(audit_row(lv,Rules(),1000)[1],[])
            path.write_text(raw.replace("tileType: 1","tileType: 1\n    tileType: 5"), encoding="utf-8", newline="\n")
            with self.assertRaisesRegex(DataError,"duplicate tile field"): load_asset(path)

    def test_unknown_new_tile_rule_cannot_silently_receive_a_certificate(self):
        text=(ROOT/"Assets/Levels/Level_01.asset").read_text(encoding="utf-8-sig").replace("    heightLevel: 0","    freezeAfter: 3\n    heightLevel: 0",1)
        with tempfile.TemporaryDirectory() as scratch:
            path=Path(scratch)/"level.asset"; path.write_text(text, encoding="utf-8", newline="\n")
            with self.assertRaisesRegex(DataError,"unmodeled tile field 'freezeAfter'"): load_asset(path)

    def test_nonsensical_settings_on_plain_floor_are_not_silently_ignored(self):
        b=board("S.G",variants={".":(".",{"link":"x","face":BLUE,"mode":TOGGLE,"single":True,"active":False})})
        errors="; ".join(validate(b.level))
        for field in ("inert face", "inert circuit", "inert plate", "inert startsActive"):
            self.assertIn(field,errors)

    def test_receiver_face_cue_must_match_its_own_source_but_is_not_a_second_lock(self):
        good=board("SbdG",variants={"b":("b",{"face":YELLOW}), "d":("d",{"face":YELLOW})})
        self.assertEqual(validate(good.level),[])
        self.assertTrue(replay(good,"RRR")["won"])  # bottom at the door is Blue, not Yellow.
        other=board("SbdG",variants={"b":("b",{"face":YELLOW}),"d":("d",{"face":GREEN})})
        self.assertIn("receiver face cue",";".join(validate(other.level)))

    def test_oracle_contains_start_orientation_and_whole_world(self):
        b = board("SpbtG", variants={"p": ("p", {"mode": TOGGLE, "single": True}), "b": (".", {})})
        raw = oracle_rows(b,"RRRR")
        fields = [r.split("\t") for r in raw]
        self.assertEqual(fields[0], ["test","0","-","0","0","104523","0","00"])
        self.assertEqual(fields[1][-1],"11")
        self.assertEqual(fields[-1][-2],str(PRESS_PLATE|CROSS_BRIDGE))

    def test_cli_reproduction_is_read_only_and_rejects_stale_side_probes(self):
        with tempfile.TemporaryDirectory() as scratch:
            home=Path(scratch)
            # One real authored Unity asset, checked against its real shipping prefab flags.
            (home/"Level_01.asset").write_bytes((ROOT/"Assets/Levels/Level_01.asset").read_bytes())
            args=["check","--levels",str(home),"--count","1","--proof",str(home/"proof.md"),
                  "--oracle",str(home/"turns.tsv"),"--probes",str(home/"probes.tsv")]
            with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
                self.assertEqual(main(args),0)
                self.assertEqual(main(args+["--verify-proof"]),0)
                broken=(home/"probes.tsv").read_text(encoding="utf-8-sig")+"unexpected stale row\n"
                (home/"probes.tsv").write_text(broken, encoding="utf-8", newline="\n")
                self.assertEqual(main(args+["--verify-proof"]),1)
                self.assertEqual((home/"probes.tsv").read_text(encoding="utf-8-sig"),broken)

    def test_shipped_prefab_flags_were_not_inferred_from_display_colors(self):
        rules = load_rules(ROOT)
        self.assertEqual(rules.jump_length,2)
        self.assertTrue(rules.red_enabled)
        self.assertFalse(rules.red_needs_red)
        self.assertFalse(rules.jump_needs_green)
        self.assertFalse(rules.button_needs_yellow)
        self.assertFalse(rules.door_starts_open)


if __name__ == "__main__":
    unittest.main()
