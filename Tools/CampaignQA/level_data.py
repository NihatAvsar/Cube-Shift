"""Strict reader for the small Unity-text LevelData subset used by Cube Shift.

This is deliberately not a general YAML parser. Unknown tile enums and malformed
required values fail closed rather than silently changing a board.
"""
from __future__ import annotations

import ast
import re
from dataclasses import dataclass
from pathlib import Path

# Stable serialized enum values from Assets/Scripts/LevelDesign.
EMPTY, NORMAL, START, GOAL, RED, RED_EXIT, BUTTON, DOOR, JUMP, JUMP_LANDING, ICE, ICE_MIDDLE, ICE_LANDING, PLATE, BRIDGE, ONE, TURNTABLE = range(17)
KINDS = ("Empty", "Normal", "Start", "Goal", "RedBreakable", "BreakableExit",
         "YellowButton", "YellowDoor", "GreenJumpUp", "JumpLanding", "IceDownStart",
         "IceMiddle", "IceLanding", "PressurePlate", "ToggleBridge", "OneTime", "Turntable")
ANY, WHITE, BLUE, RED_FACE, YELLOW, GREEN, PURPLE = range(7)
FACES = ("Any", "White", "Blue", "Red", "Yellow", "Green", "Purple")
BREAK, PRESS_BUTTON, LEAP, SLIDE, PRESS_PLATE, CROSS_BRIDGE, SPEND_ONE, SPIN = (1, 2, 4, 8, 16, 32, 64, 128)
OBJECTIVES = {BREAK: "RedBreakable", PRESS_BUTTON: "YellowButton", LEAP: "GreenJump",
              SLIDE: "IceSlide", PRESS_PLATE: "PressurePlate", CROSS_BRIDGE: "ToggleBridge",
              SPEND_ONE: "OneTime", SPIN: "Turntable"}
ACTIVATE, DEACTIVATE, TOGGLE = (0, 1, 2)
DIRS = "URDL"  # deterministic tie-break for equal-length witnesses; U is world +Z.
WORDS = {"U": "Up", "R": "Right", "D": "Down", "L": "Left"}
Coord = tuple[int, int]
TILE_FIELDS = {"coordinate", "tileType", "heightLevel", "linkId", "requiredFace",
               "plateActivationMode", "startsActive", "singleUse", "note"}


class DataError(ValueError):
    """Malformed, unsupported, or ambiguous authoring data."""


@dataclass(frozen=True, slots=True)
class Tile:
    xy: Coord
    kind: int
    height: int = 0
    link: str = ""
    face: int = ANY
    mode: int = ACTIVATE
    active: bool = True
    single: bool = False


@dataclass(frozen=True, slots=True)
class Level:
    name: str
    width: int
    height: int
    start: Coord
    required: int
    tiles: tuple[Tile, ...]
    solution: str = ""
    par: int | None = None
    seconds: float | None = None
    title: str = ""
    hint: str = ""
    size: float = 1.0


@dataclass(frozen=True, slots=True)
class Rules:
    jump_length: int = 2
    jump_needs_green: bool = False
    red_enabled: bool = True
    red_needs_red: bool = False
    button_needs_yellow: bool = False
    door_starts_open: bool = False
    button_once: bool = True


def truth(s: str) -> bool:
    if s not in ("0", "1"):
        raise DataError(f"expected Unity Boolean 0/1, got {s!r}")
    return s == "1"


def coord(s: str) -> Coord:
    m = re.fullmatch(r"\{\s*x:\s*(-?\d+),\s*y:\s*(-?\d+)\s*\}", s)
    if not m:
        raise DataError(f"expected Unity Vector2Int, got {s!r}")
    return int(m[1]), int(m[2])


def string(s: str) -> str:
    s = s.strip()
    if len(s) >= 2 and s[0] == s[-1] == "'":
        return s[1:-1].replace("''", "'")
    if len(s) >= 2 and s[0] == s[-1] == '"':
        try:
            value = ast.literal_eval(s)
            if isinstance(value, str):
                return value
        except (ValueError, SyntaxError):
            pass
        raise DataError(f"unsupported quoted Unity scalar: {s[:70]!r}")
    return s


def parse_route(raw: str) -> str:
    """URDL compact or an unambiguous list of full direction words; no prose."""
    raw = raw.strip()
    if not raw:
        return ""
    if re.fullmatch(r"[URDL]+", raw, re.I):
        return raw.upper()
    words = {v.upper(): k for k, v in WORDS.items()} | {k: k for k in DIRS}
    out = []
    for part in re.split(r"(?:\s*,\s*|\s+)", raw.upper()):
        if part not in words:
            raise DataError(f"not a direction in verifiedSolution: {part!r}")
        out.append(words[part])
    return "".join(out)


def objective_names(mask: int) -> list[str]:
    return [name for bit, name in OBJECTIVES.items() if mask & bit]


def load_asset(path: Path | str) -> Level:
    path = Path(path)
    # Only indent=2 top-level field names delimit sections. This avoids matching
    # names inside the long, often multiline, quoted historical author notes.
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    matches = [(i, m[1], m[2]) for i, line in enumerate(lines)
               if (m := re.match(r"^  ([A-Za-z_]\w*):(?: (.*)|$)", line))]
    entries: dict[str, str] = {}
    tiles: list[Tile] = []
    try:
        if sum(k == "tiles" for _, k, _ in matches) != 1:
            raise DataError("expected exactly one LevelData.tiles list")
        for j, (i, key, first) in enumerate(matches):
            next_i = matches[j + 1][0] if j + 1 < len(matches) else len(lines)
            if key != "tiles":
                if key in entries:
                    raise DataError(f"duplicate LevelData field {key}")
                entries[key] = " ".join(p.strip() for p in [first or "", *lines[i+1:next_i]]).strip()
                continue
            current: dict[str, str] | None = None
            for line in [*lines[i+1:next_i], "  - coordinate: END"]:
                if line.startswith("  - coordinate: "):
                    if current is not None:
                        tiles.append(Tile(
                            coord(current["coordinate"]), int(current["tileType"]),
                            int(current.get("heightLevel", "0")), string(current.get("linkId", "")),
                            int(current.get("requiredFace", "0")), int(current.get("plateActivationMode", "0")),
                            truth(current.get("startsActive", "1")), truth(current.get("singleUse", "0"))))
                    current = {"coordinate": line[16:].strip()}
                elif current is not None and (m := re.match(r"^    ([A-Za-z_]\w*):(?: (.*)|$)", line)):
                    if m[1] not in TILE_FIELDS:
                        raise DataError(f"unmodeled tile field {m[1]!r} at {current['coordinate']}; review the new field before certifying")
                    if m[1] in current:
                        raise DataError(f"duplicate tile field {m[1]} at {current['coordinate']}")
                    current[m[1]] = (m[2] or "").strip()
                elif line.strip() and not line.startswith("    "):
                    raise DataError(f"unsupported tile entry: {line!r}")
        return Level(
            string(entries["levelName"]), int(entries["width"]), int(entries["height"]),
            coord(entries["startPosition"]), int(entries["requiredObjectives"]), tuple(tiles),
            string(entries.get("verifiedSolution", "")),
            int(entries["parMoves"]) if "parMoves" in entries else None,
            float(entries["parSeconds"]) if "parSeconds" in entries else None,
            string(entries.get("displayName", "")), string(entries.get("playerHint", "")),
            float(entries["tileSize"]))
    except (KeyError, ValueError) as e:
        raise DataError(f"{path}: {e}") from e


def load_rules(root: Path) -> Rules:
    """Read the actual level prefab activation flags, not their display names."""
    p = root / "Assets/Prefabs/Tiles"
    def scalar(name: str, key: str) -> str:
        src = (p / (name + ".prefab")).read_text(encoding="utf-8-sig")
        values = re.findall(rf"^  {re.escape(key)}: (.+)$", src, re.M)
        if len(values) != 1:
            raise DataError(f"{name}.prefab: expected one {key}, found {len(values)}")
        return values[0].strip()
    # Fail closed if prefab authoring changes outside the model's explicit
    # rule surface. A missing floor at spawn or a decorative non-breaking fuse
    # must never receive a seemingly valid certificate.
    for name in ("NormalTile", "START", "Goal_BehindDoor", "LEFT_Red_Breaks", "BreakableExit",
                 "RIGHT_Yellow_OpensDoor", "DoorTile_YellowGate", "UP_Green_Jumps", "JumpLanding",
                 "DOWN_Ice_Slide_1", "Ice_Slide_Middle", "IceLanding", "PressurePlateTile",
                 "ToggleBridgeTile", "OneTimeTile", "TurntableTile"):
        if not truth(scalar(name, "walkable")):
            raise DataError(f"{name}: non-walkable prefab is not a supported campaign floor")
    for field,want in (("breakAfterLeaving",True),("hasBeenSteppedOn",False),("isBroken",False)):
        if truth(scalar("OneTimeTile",field)) != want:
            raise DataError(f"OneTimeTile.{field} disagrees with clean campaign spawn contract")
    return Rules(
        int(scalar("UP_Green_Jumps", "jumpDistance")), truth(scalar("UP_Green_Jumps", "requireGreenBottomFace")),
        truth(scalar("LEFT_Red_Breaks", "breakWhenRedFaceLands")), truth(scalar("LEFT_Red_Breaks", "requireRedBottomFace")),
        truth(scalar("RIGHT_Yellow_OpensDoor", "requireYellowBottomFace")),
        truth(scalar("DoorTile_YellowGate", "startsOpen")), truth(scalar("RIGHT_Yellow_OpensDoor", "triggerOnce")))


def validate(level: Level) -> list[str]:
    issues = []
    if level.width <= 0 or level.height <= 0 or level.size != 1.0:
        issues.append("expected positive board dimensions and a unit campaign grid")
    if level.required < 0 or level.required & ~255:
        issues.append(f"unknown objective bits: {level.required}")
    at: dict[Coord, Tile] = {}
    links: dict[int, set[str]] = {k: set() for k in (BUTTON, DOOR, PLATE, BRIDGE)}
    for t in level.tiles:
        if t.xy in at:
            issues.append(f"duplicate coordinate {t.xy}")
        at[t.xy] = t
        if not (0 <= t.xy[0] < level.width and 0 <= t.xy[1] < level.height):
            issues.append(f"out-of-bounds coordinate {t.xy}")
        if not 1 <= t.kind < len(KINDS):
            issues.append(f"unsupported or explicitly empty tile type {t.kind} at {t.xy}; holes must be absent")
        if t.height < 0 or not 0 <= t.face < len(FACES) or t.mode not in (ACTIVATE, DEACTIVATE, TOGGLE):
            issues.append(f"invalid height/face/plate mode at {t.xy}")
        # Fail on an authored setting that the production component on this
        # kind would silently ignore. Receiver face labels on doors/bridges
        # are circuit cues, not a second gate for the entering player's face.
        if t.face and t.kind not in (BUTTON, PLATE, DOOR, BRIDGE):
            issues.append(f"inert face requirement on a non-contact tile at {t.xy}")
        if t.link.strip() and t.kind not in links:
            issues.append(f"inert circuit link on a non-contact tile at {t.xy}")
        if (t.single or t.mode != ACTIVATE) and t.kind != PLATE:
            issues.append(f"inert plate setting on a non-plate tile at {t.xy}")
        if not t.active and t.kind != BRIDGE:
            issues.append(f"inert startsActive setting on a non-bridge tile at {t.xy}")
        if t.kind in links:
            if not t.link.strip():
                issues.append(f"{KINDS[t.kind]} missing linkId at {t.xy}")
            else:
                links[t.kind].add(t.link)
    if [t.xy for t in level.tiles if t.kind == START] != [level.start]:
        issues.append("need exactly one Start matching startPosition")
    if sum(t.kind == GOAL for t in level.tiles) != 1:
        issues.append("need exactly one Goal")
    for a, b in ((BUTTON, DOOR), (PLATE, BRIDGE)):
        for link in sorted(links[a] - links[b]):
            issues.append(f"{KINDS[a]} link {link!r} has no {KINDS[b]}")
        for link in sorted(links[b] - links[a]):
            issues.append(f"{KINDS[b]} link {link!r} has no {KINDS[a]}")
    for t in level.tiles:
        if t.kind not in (DOOR, BRIDGE) or t.face == ANY:
            continue
        source = BUTTON if t.kind == DOOR else PLATE
        if not any(u.kind == source and u.link == t.link and u.face == t.face for u in level.tiles):
            issues.append(f"receiver face cue at {t.xy} matches no source face on circuit {t.link!r}")
    masks = {RED: BREAK, BUTTON: PRESS_BUTTON, JUMP: LEAP, ICE: SLIDE, ICE_MIDDLE: SLIDE,
             PLATE: PRESS_PLATE, BRIDGE: CROSS_BRIDGE, ONE: SPEND_ONE, TURNTABLE: SPIN}
    possible = 0
    for t in level.tiles:
        possible |= masks.get(t.kind, 0)
    if missing := level.required & ~possible:
        issues.append("required objective has no matching tile: " + ", ".join(objective_names(missing)))
    return issues
