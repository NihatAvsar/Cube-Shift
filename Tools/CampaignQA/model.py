"""Independent, integer turn-state model of the authored Unity campaign.

A settled state is a decision boundary. A manual action costs one even if its
forced lane contains many physical rolls. A void landing rolls back the entire input and adds no graph edge; a
closed gate/height wall rejects entry. No teleport, undo, goal override, or
developer solution is consulted during search.
"""
from __future__ import annotations

from collections import deque
from dataclasses import dataclass, field
from typing import NamedTuple

from level_data import (ANY, ACTIVATE, BLUE, BREAK, BRIDGE, BUTTON, CROSS_BRIDGE,
                        DEACTIVATE, DIRS, DOOR, FACES, GOAL, GREEN, ICE, ICE_MIDDLE,
                        JUMP, KINDS, LEAP, Level, ONE, PLATE, PRESS_BUTTON, PRESS_PLATE,
                        PURPLE, RED, RED_FACE, Rules, SLIDE, SPEND_ONE, SPIN, TURNTABLE, Tile, WHITE,
                        YELLOW, objective_names)

VECTORS = ((0, 1), (1, 0), (0, -1), (-1, 0))
# Enumerate physical orientations by rotating six labelled body normals.
# World axes X=Right, Y=Up, Z=Up-arrow. At identity, -Y points to White.
NORMALS = ((0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1), (-1, 0, 0), (1, 0, 0))
HOME = (BLUE, WHITE, GREEN, PURPLE, RED_FACE, YELLOW)


def _roll(a, direction):
    # Unit cross product up × move is the axle of the roll. Rodrigues at 90°
    # with exact integers: v' = axle × v + axle * dot(axle, v).
    dx, dz = VECTORS[direction]
    ax, az = dz, -dx
    b = list(a)
    for color, (x, y, z) in zip(a, NORMALS):
        dot = ax*x + az*z
        v = (-az*y + ax*dot, az*x - ax*z, ax*y + az*dot)
        b[NORMALS.index(v)] = color
    return tuple(b)


def _orientations():
    poses = [HOME]
    rotations = []
    for pose in poses:
        row = []
        for direction in range(4):
            next_pose = _roll(pose, direction)
            if next_pose not in poses:
                poses.append(next_pose)
            row.append(poses.index(next_pose))
        rotations.append(tuple(row))
    if len(poses) != 24:
        raise AssertionError("orientation group must have 24 rotations")
    return tuple(poses), tuple(rotations)


POSES, ROLLS = _orientations()
# Right-handed +90° around world up (clockwise when viewed from above).
# A local +Z face moves to +X; old left moves to front. Top/bottom stay put.
YAW_CW = tuple(POSES.index((p[0], p[1], p[4], p[5], p[3], p[2])) for p in POSES)


class State(NamedTuple):
    pos: int
    pose: int
    done: int
    doors: int                  # bits per door, not per button
    bridges: int                # bits per bridge, including inverse initial pairs
    used_plates: int            # replay records all; search only needs single-use memory
    spent: int                  # permanently departed OneTime cells
    cooling: int                # red cells departed in the preceding manual turn
    buttons: int                # replay records individual activations (presentation/undo)


@dataclass(slots=True)
class Trace:
    rolls: int = 0
    visited: list[dict] = field(default_factory=list)
    events: list[str] = field(default_factory=list)
    reason: str = ""


class Board:
    """Precompiled static geometry. State remains immutable and hashable."""
    def __init__(self, level: Level, rules: Rules = Rules()):
        self.level = level
        self.rules = rules
        self.tiles = level.tiles
        self.index = {t.xy: i for i, t in enumerate(self.tiles)}
        if len(self.index) != len(self.tiles):
            raise ValueError("ambiguous duplicate coordinates")
        if rules.jump_length < 2:
            raise ValueError("unsupported jump distance (< 2)")
        self.kinds = [t.kind for t in self.tiles]
        self.heights = [t.height for t in self.tiles]
        # Separate compact bit space for each independent family.
        self.bits = [0] * len(self.tiles)
        self.control = [0] * len(self.tiles)
        doors_by_link, bridges_by_link = {}, {}
        next_bit = {k: 1 for k in (BUTTON, DOOR, BRIDGE, PLATE, ONE, RED)}
        self.single_plate_mask = 0
        doors, bridges = 0, 0
        for i, t in enumerate(self.tiles):
            if t.kind not in next_bit:
                continue
            bit = self.bits[i] = next_bit[t.kind]
            next_bit[t.kind] <<= 1
            if t.kind == PLATE and t.single:
                self.single_plate_mask |= bit
            if t.kind == DOOR:
                doors_by_link[t.link] = doors_by_link.get(t.link, 0) | bit
                if rules.door_starts_open:
                    doors |= bit
            if t.kind == BRIDGE:
                bridges_by_link[t.link] = bridges_by_link.get(t.link, 0) | bit
                if t.active:
                    bridges |= bit
        for i, t in enumerate(self.tiles):
            if t.link and t.kind in (BUTTON, PLATE):
                self.control[i] = (doors_by_link if t.kind == BUTTON else bridges_by_link).get(t.link, 0)
        self.neighbours = [
            tuple(self.index.get((t.xy[0]+x, t.xy[1]+z), -1) for x, z in VECTORS)
            for t in self.tiles]
        self.jumps = {
            (i, di): tuple(self.index.get((t.xy[0] + dx*k, t.xy[1] + dz*k), -1)
                           for k in range(1, rules.jump_length + 1))
            for i, t in enumerate(self.tiles) if t.kind == JUMP
            for di, (dx, dz) in enumerate(VECTORS)}
        self.uses_faces = any(
            (t.kind == PLATE and t.face != ANY)
            or (t.kind == BUTTON and (t.face != ANY or rules.button_needs_yellow))
            or (t.kind == RED and rules.red_needs_red)
            or (t.kind == JUMP and rules.jump_needs_green) for t in self.tiles)
        self.initial = State(self.index[level.start], 0, 0, doors, bridges, 0, 0, 0, 0)

    def won(self, s: State) -> bool:
        return self.kinds[s.pos] == GOAL and s.done & self.level.required == self.level.required

    def search_state(self, state: State) -> State:
        # Keep *all* movement-relevant state. Successful buttons only OR their
        # doors open; a reusable plate's used light does not affect future input.
        return state._replace(done=state.done & self.level.required, buttons=0,
                              used_plates=state.used_plates & self.single_plate_mask,
                              pose=state.pose if self.uses_faces else 0)

    def advance(self, s: State, direction: str, trace: Trace | None = None) -> State | None:
        """One accepted manual move and its full forced chain, or no safe successor.

        A rejected first move and a fatal void both yield no graph edge.
        For a player-facing replay, Trace.reason distinguishes the two cases.
        """
        di = DIRS.index(direction)
        pos, pose, done, doors, bridges, used_plates, spent, old_cooling, buttons = s
        cooling = 0

        def is_hole(i):
            return (i < 0 or (self.kinds[i] == ONE and spent & self.bits[i])
                    or (self.kinds[i] == RED and (old_cooling | cooling) & self.bits[i]))

        def blocked(i, h):
            if is_hole(i):
                return False
            k, bit = self.kinds[i], self.bits[i]
            return (abs(self.heights[i] - h) > 1 or
                    (k == DOOR and not (doors & bit)) or
                    (k == BRIDGE and not (bridges & bit)))

        def depart(i):
            nonlocal spent, done, cooling
            k = self.kinds[i]
            if k == ONE:
                spent |= self.bits[i]
                done |= SPEND_ONE
                if trace is not None:
                    trace.events.append(f"Spent OneTime {self.tiles[i].xy}")
            elif k == RED and self.rules.red_enabled and (not self.rules.red_needs_red or POSES[pose][1] == RED_FACE):
                cooling |= self.bits[i]
                if trace is not None:
                    trace.events.append(f"Collapsed RedBreakable {self.tiles[i].xy}")

        def record_roll(i, p, skipped=False):
            if trace is not None:
                trace.rolls += 1
                trace.visited.append({"xy": None if i < 0 else self.tiles[i].xy, "bottom": FACES[POSES[p][1]],
                                      "tile": "Void" if is_hole(i) else KINDS[self.kinds[i]],
                                      "intermediate": skipped})

        def stop_with(reason):
            if trace is not None:
                trace.reason = reason
            return None

        dest = self.neighbours[pos][di]
        if blocked(dest, self.heights[pos]):
            return stop_with("blocked: height, closed door or inactive bridge")
        depart(pos)
        pose = ROLLS[pose][di]
        record_roll(dest, pose)
        if is_hole(dest):
            return stop_with("fell: destination has no supporting tile")
        pos = dest

        # Forced motion never changes direction. Each successful iteration
        # moves strictly along the finite row/column; there is no magic cutoff.
        while True:
            tile: Tile = self.tiles[pos]
            kind, bottom = tile.kind, POSES[pose][1]
            if kind == RED and self.rules.red_enabled and (not self.rules.red_needs_red or bottom == RED_FACE):
                done |= BREAK
            elif kind == BUTTON and (not self.rules.button_once or not buttons & self.bits[pos]):
                required_face = tile.face or (YELLOW if self.rules.button_needs_yellow else ANY)
                if required_face == ANY or required_face == bottom:
                    done |= PRESS_BUTTON
                    buttons |= self.bits[pos]
                    doors |= self.control[pos]
            elif kind == PLATE and (not tile.single or not (used_plates & self.bits[pos])):
                if tile.face == ANY or tile.face == bottom:
                    done |= PRESS_PLATE
                    used_plates |= self.bits[pos]
                    targets = self.control[pos]
                    if tile.mode == ACTIVATE:
                        bridges |= targets
                    elif tile.mode == DEACTIVATE:
                        bridges &= ~targets
                    else:
                        bridges ^= targets
            elif kind == BRIDGE:
                done |= CROSS_BRIDGE
            elif kind == TURNTABLE:
                pose = YAW_CW[pose]
                done |= SPIN
                if trace is not None:
                    trace.events.append("Turntable: clockwise quarter turn, no extra input")
            elif kind in (ICE, ICE_MIDDLE):
                dest = self.neighbours[pos][di]
                if blocked(dest, tile.height):
                    break  # pad rests safely; no successful slide
                done |= SLIDE
                pose = ROLLS[pose][di]
                record_roll(dest, pose)
                if is_hole(dest):
                    return stop_with("fell: ice continued into a hole")
                pos = dest
                continue
            elif kind == JUMP and (not self.rules.jump_needs_green or bottom == GREEN):
                route = self.jumps[pos, di]
                height = tile.height
                # Walls, closed doors and inactive bridges block the WHOLE launch.
                # Holes are legal between pads and carry the previous physical Y;
                # intermediate effects (including goals and OneTime) never fire.
                for cell in route:
                    if blocked(cell, height):
                        break
                    if not is_hole(cell):
                        height = self.heights[cell]
                else:
                    done |= LEAP
                    for n, cell in enumerate(route):
                        pose = ROLLS[pose][di]
                        record_roll(cell, pose, n < len(route)-1)
                    pos = route[-1]
                    if is_hole(pos):
                        return stop_with("fell: jump landing lacks support")
                    continue
            break

        after = State(pos, pose, done, doors, bridges, used_plates, spent, cooling, buttons)
        if trace is not None:
            trace.events += ["Objective: " + name for name in objective_names(done & ~s.done)]
        return after


@dataclass(frozen=True, slots=True)
class SearchResult:
    route: str | None
    visited: int
    expanded: int


class BudgetExceeded(RuntimeError):
    pass


def shortest(board: Board, limit: int = 1_000_000) -> SearchResult:
    """FIFO breadth-first search over full turn states. First win is minimal."""
    start = board.initial
    q = deque([start])
    seen = {start: None}
    expanded = 0
    while q:
        current = q.popleft()
        if board.won(current):
            parts = []
            while seen[current] is not None:
                current, direction = seen[current]
                parts.append(direction)
            return SearchResult("".join(reversed(parts)), len(seen), expanded)
        expanded += 1
        for direction in DIRS:
            nxt = board.advance(current, direction)
            if nxt is None:
                continue
            nxt = board.search_state(nxt)
            if nxt in seen:
                continue
            if len(seen) >= limit:
                raise BudgetExceeded(f"{board.level.name}: budget {limit:,} hit; minimum UNKNOWN")
            seen[nxt] = (current, direction)
            q.append(nxt)
    return SearchResult(None, len(seen), expanded)


class ReplayError(ValueError):
    pass


def replay(board: Board, route: str, *, require_win=True, detailed=False) -> dict:
    state = board.initial
    history = []
    rolls = 0
    for n, direction in enumerate(route, 1):
        if board.won(state):
            raise ReplayError(f"input {n} follows a completed goal")
        test = Trace()
        nxt = board.advance(state, direction, test)
        if nxt is None:
            raise ReplayError(f"input {n} {direction} from {board.tiles[state.pos].xy}: {test.reason}")
        if detailed:
            history.append({"turn": n, "input": direction, "landings": test.visited,
                            "events": test.events, "at": board.tiles[nxt.pos].xy})
        rolls += test.rolls
        state = nxt
    if require_win and not board.won(state):
        mask = board.level.required & ~state.done
        raise ReplayError(f"ended at {board.tiles[state.pos].xy}, "
                          f"{'on' if board.kinds[state.pos] == GOAL else 'not on'} goal; "
                          f"missing: {', '.join(objective_names(mask)) or 'none'}")
    return {"won": board.won(state), "manual_moves": len(route), "physical_rolls": rolls,
            "ending_xy": board.tiles[state.pos].xy, "ending_bottom": FACES[POSES[state.pose][1]],
            "completed_mask": state.done, "completed": objective_names(state.done),
            **({"turns": history} if detailed else {})}
