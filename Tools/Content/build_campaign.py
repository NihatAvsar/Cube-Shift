#!/usr/bin/env python3
"""Build deterministic, solved Unity LevelData assets from the Atlas's drawn boards."""

from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from dataclasses import dataclass, replace
import json
from pathlib import Path
import re
import subprocess
import os
import sys
import tempfile
from uuid import UUID, uuid5

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUT = ROOT / 'Assets' / 'Levels'
SOLVER = ROOT / 'Tools' / 'CampaignQA' / 'campaign_qa.py'
SOURCE = HERE / 'campaign.txt'
TR_SOURCE = HERE / 'campaign.tr.txt'
LEVEL_SCRIPT_GUID = '63730f2875763d64291bf177d46883cb'
NEW_ASSET_NAMESPACE = UUID('46e0bdaa-2f26-46d1-8208-d051f7a3ea11')
FACE = {'Any': 0, 'White': 1, 'Blue': 2, 'Red': 3, 'Yellow': 4, 'Green': 5, 'Purple': 6}
MODES = {'activate': 0, 'deactivate': 1, 'toggle': 2}
CIRCUITS = {'button': 6, 'door': 7, 'plate': 13, 'bridge': 14}
# A bridge objective means standing on an active bridge; launching it from a plate is not enough.
OBJECTIVES = {'crack': 1, 'button': 2, 'jump': 4, 'ice': 8, 'plate': 16, 'bridge': 32, 'fuse': 64, 'turn': 128}
TILE_OBJECTIVE = {4: 1, 6: 2, 8: 4, 10: 8, 11: 8, 13: 16, 14: 32, 15: 64, 16: 128}


@dataclass(frozen=True)
class Tile:
    kind: int
    link: str = ''
    face: int = 0
    mode: int = 0
    active: bool = True
    once: bool = False
    h: int = 0


BASICS = {g: Tile(t) for g, t in {
    '.': 1, 'S': 2, 'G': 3, '!': 4, ',': 5, '^': 8,
    '%': 9, '=': 10, '-': 11, ':': 12, 'x': 15, 'r': 16,
}.items()}


@dataclass(frozen=True)
class Board:
    number: int
    title: str
    hint: str
    notes: str
    width: int
    height: int
    tiles: dict[tuple[int, int], Tile]
    objectives: int
    title_tr: str = ''
    hint_tr: str = ''

    @property
    def level_id(self):
        return f'Level_{self.number:02}'

    @property
    def start(self):
        return next(p for p, t in self.tiles.items() if t.kind == 2)


def _rule(line):
    items = line.split()
    if len(items) < 4:
        raise ValueError(f'incomplete circuit: {line!r}')
    g, role, channel, face, *options = items
    if len(g) != 1 or g == '_' or g in BASICS or role not in CIRCUITS:
        raise ValueError(f'invalid role or glyph: {line}')
    if not re.fullmatch(r'[a-z][a-z0-9]*', channel) or face not in FACE:
        raise ValueError(f'invalid channel or face: {line}')
    if role in ('door', 'button') and options:
        raise ValueError(f'unexpected options: {line}')
    if role == 'bridge' and options not in (['on'], ['off']):
        raise ValueError(f'bridge requires on or off: {line}')
    if role == 'plate' and (not options or options[0] not in MODES or options[1:] not in ([], ['once'])):
        raise ValueError(f'plate requires a mode and optional once: {line}')
    return g, Tile(CIRCUITS[role], channel, FACE[face],
                   MODES[options[0]] if role == 'plate' else 0,
                   options != ['off'], 'once' in options)


def parse_turkish(source):
    titles, hints = {}, {}
    active = None
    for raw in Path(source).read_text(encoding='utf-8-sig').splitlines():
        line = raw.strip()
        if not line or line.startswith('#'):
            continue
        header = re.fullmatch(r'@ (\d{2}) \| (.+)', line)
        if header:
            active = int(header[1])
            title = header[2].strip()
            if active in titles or not title or title.casefold() in {v.casefold() for v in titles.values()}:
                raise ValueError(f'duplicated Turkish stage id or title: {line}')
            titles[active] = title
        elif line.startswith('ipucu: ') and active is not None and active not in hints:
            hint = line[7:].strip()
            if not hint or hint.casefold() in {v.casefold() for v in hints.values()}:
                raise ValueError(f'empty or repeated Turkish hint for {active:02}')
            hints[active] = hint
        else:
            raise ValueError(f'unexpected line in Turkish script: {line!r}')
    if set(titles) != set(hints):
        raise ValueError(f'Turkish stages missing hints: {sorted(set(titles) - set(hints))}')
    return {n: (t, hints[n]) for n,t in titles.items()}


def parse(source=SOURCE, turkish_source=TR_SOURCE):
    # Input is kept north-up for the person drawing it. Convert exactly once here.
    text = Path(source).read_text(encoding='utf-8')
    matches = list(re.finditer(r'^@ (\d{2}) \| (.+)$', text, re.M))
    if not matches:
        raise ValueError('no numbered boards found')
    boards = []
    for i, found in enumerate(matches):
        body = text[found.end():matches[i + 1].start() if i + 1 < len(matches) else None]
        n, title = int(found[1]), found[2].strip()
        scalars, multi = {}, {}
        section = ''
        try:
            for raw in body.splitlines():
                line = raw.strip()
                if not line or line.startswith('#'):
                    continue
                if line in ('map:', 'circuits:', 'heights:'):
                    section = line[:-1]
                    if section in multi:
                        raise ValueError('duplicate section ' + section)
                    multi[section] = []
                    continue
                if re.match(r'^(hint|design|need): ', line):
                    key, val = line.split(': ', 1)
                    if key in scalars:
                        raise ValueError('duplicate field ' + key)
                    scalars[key], section = val, ''
                    continue
                if not section:
                    raise ValueError(f'unexpected line: {line!r}')
                multi[section].append(line)
            rows = multi['map']
            if not rows or not scalars['hint'] or not scalars['design']:
                raise ValueError('missing map, hint or design')
            glyphs = dict(BASICS)
            channels = defaultdict(list)
            for line in multi.get('circuits', []):
                g, t = _rule(line)
                if g in glyphs or not any(g in row for row in rows):
                    raise ValueError('duplicate or unused glyph ' + g)
                glyphs[g] = t
                channels[t.link].append(t)
            for link, group in channels.items():
                kinds = {t.kind for t in group}
                if kinds not in ({6, 7}, {13, 14}):
                    raise ValueError(f'broken circuit {link}: {kinds}')
            w, h = max(map(len, rows)), len(rows)
            heights = multi.get('heights')
            if heights is not None and len(heights) != h:
                raise ValueError('height rows must match board rows')
            tiles = {}
            for r, row in enumerate(rows):
                hrow = heights[r] if heights else ''
                if heights and len(hrow) != len(row):
                    raise ValueError(f'height width differs on map row {r+1}')
                for x, glyph in enumerate(row):
                    if glyph == '_':
                        if heights and hrow[x] != '_':
                            raise ValueError(f'height on void at row {r+1}, col {x+1}')
                        continue
                    if glyph not in glyphs:
                        raise ValueError(f'unknown glyph {glyph!r} at row {r+1}')
                    if heights and hrow[x] not in '0123':
                        raise ValueError(f'invalid height at row {r+1}, col {x+1}')
                    tiles[x, h - 1 - r] = replace(glyphs[glyph], h=int(hrow[x]) if heights else 0)
            c = Counter(t.kind for t in tiles.values())
            if c[2] != 1 or c[3] != 1:
                raise ValueError('expected exactly one spawn and one goal')
            possible = 0
            for kind in c:
                possible |= TILE_OBJECTIVE.get(kind, 0)
            objective = possible
            if 'need' in scalars:
                names = scalars['need'].split()
                if not names or len(names) != len(set(names)) or ('none' in names and names != ['none']):
                    raise ValueError('need must be unique mechanic names or none')
                objective = sum(OBJECTIVES[k] for k in names if k != 'none')
                if objective & ~possible:
                    raise ValueError('objective references absent mechanic')
            boards.append(Board(n, title, scalars['hint'], scalars['design'], w, h, tiles, objective))
        except (ValueError, KeyError) as exc:
            raise ValueError(f'Level_{n:02} {title}: {exc}') from exc
    numbers = [b.number for b in boards]
    if any(not 1 <= n <= 50 for n in numbers) or len(numbers) != len(set(numbers)):
        raise ValueError('campaign ID outside 1-50 or duplicated')
    if len(set(x.title.casefold() for x in boards)) != len(boards):
        raise ValueError('repeated titles')
    if len(set(x.hint.casefold() for x in boards)) != len(boards):
        raise ValueError('repeated player hints')
    translations = parse_turkish(turkish_source)
    if set(numbers) != set(translations):
        raise ValueError('English/Turkish level-ID mismatch: ' + str(sorted(set(numbers) ^ set(translations))))
    for b in boards:
        tr_title, tr_hint = translations[b.number]
        if tr_hint.casefold() == b.hint.casefold():
            raise ValueError(f'{b.level_id}: untranslated hint')
    return [replace(b, title_tr=translations[b.number][0], hint_tr=translations[b.number][1]) for b in boards]


def scalar(value):
    return json.dumps(value, ensure_ascii=False)


def asset_text(b, moves=0, solution=''):
    lines = ['%YAML 1.1', '%TAG !u! tag:unity3d.com,2011:', '--- !u!114 &11400000',
             'MonoBehaviour:', '  m_ObjectHideFlags: 0', '  m_CorrespondingSourceObject: {fileID: 0}',
             '  m_PrefabInstance: {fileID: 0}', '  m_PrefabAsset: {fileID: 0}',
             '  m_GameObject: {fileID: 0}', '  m_Enabled: 1', '  m_EditorHideFlags: 0',
             f'  m_Script: {{fileID: 11500000, guid: {LEVEL_SCRIPT_GUID}, type: 3}}',
             '  m_Name: ' + b.level_id, '  m_EditorClassIdentifier: Assembly-CSharp::CubeShift.LevelDesign.LevelData',
             '  levelName: ' + b.level_id, '  displayName: ' + scalar(b.title),
             '  displayNameTr: ' + scalar(b.title_tr), '  playerHint: ' + scalar(b.hint),
             '  playerHintTr: ' + scalar(b.hint_tr),
             f'  parMoves: {moves}', f'  width: {b.width}', f'  height: {b.height}', '  tileSize: 1',
             f'  startPosition: {{x: {b.start[0]}, y: {b.start[1]}}}',
             f'  requiredObjectives: {b.objectives}', '  tiles:']
    for (x, y), t in sorted(b.tiles.items(), key=lambda kv: (kv[0][1], kv[0][0])):
        lines += [f'  - coordinate: {{x: {x}, y: {y}}}', f'    tileType: {t.kind}',
                  '    linkId: ' + scalar(t.link), f'    heightLevel: {t.h}', f'    requiredFace: {t.face}',
                  f'    plateActivationMode: {t.mode}', f'    startsActive: {int(t.active)}',
                  f'    singleUse: {int(t.once)}', '    note: ""']
    lines += ['  notes: ' + scalar(b.notes), '  verifiedSolution: ' + scalar(solution)]
    return '\n'.join(lines) + '\n'


def legacy_guids():
    entries = {}
    for line in (HERE / 'legacy-guids.tsv').read_text(encoding='ascii').splitlines():
        if not line or line.startswith('#'):
            continue
        name, guid = line.split('\t')
        if name in entries or guid in entries.values() or not re.fullmatch(r'[a-f0-9]{32}', guid):
            raise ValueError('invalid legacy GUID manifest')
        entries[name] = guid
    if set(entries) != {f'Level_{n:02}' for n in range(1, 26)}:
        raise ValueError('incomplete legacy GUID manifest')
    return entries


def read_guid(path):
    if path.is_file():
        hits = re.findall(r'^guid: ([a-f0-9]{32})$', path.read_text(encoding='utf-8-sig'), re.M)
        if len(hits) == 1:
            return hits[0]
    raise ValueError(f'missing or invalid Unity .meta GUID: {path}')


def meta_text(b):
    guid = uuid5(NEW_ASSET_NAMESPACE, b.level_id).hex
    return ('fileFormatVersion: 2\n' + f'guid: {guid}\nNativeFormatImporter:\n'
            '  externalObjects: {}\n  mainObjectFileID: 11400000\n'
            '  userData:\n  assetBundleName:\n  assetBundleVariant:\n')


def ids(spec):
    result = set()
    for span in spec.split(','):
        parts = [int(x) for x in span.split('-')]
        if len(parts) not in (1, 2) or not (0 < parts[0] <= parts[-1] <= 50):
            raise ValueError('expected numbers or ranges in 1-50')
        result.update(range(parts[0], parts[-1] + 1))
    return result


def solve(file):
    r = subprocess.run([sys.executable, '-B', str(SOLVER), 'solve', str(file), '--json'],
                       cwd=ROOT, capture_output=True, text=True, encoding='utf-8',
                       env=dict(os.environ, PYTHONIOENCODING='utf-8'), check=False)
    if r.returncode:
        raise ValueError(f'{file.name}: {r.stderr.strip()} {r.stdout.strip()}')
    data = json.loads(r.stdout)
    n, words = data['minimum_moves'], data['solution']
    if not isinstance(n, int) or n < 1 or not words:
        raise ValueError(f'{file.name}: no proof: {data}')
    if isinstance(words, list):
        words = ', '.join(words)
    if len(words.split(', ')) != n or not set(words.split(', ')) <= {'Up','Down','Left','Right'}:
        raise ValueError(f'{file.name}: invalid witness {words!r} for S={n}')
    return n, words


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    mode = ap.add_mutually_exclusive_group()
    mode.add_argument('--write', action='store_true', help='replace selected assets only after all selected levels solve')
    mode.add_argument('--draft-dir', type=Path, help='emit unsolved QA inputs outside the shipping Assets directory')
    ap.add_argument('--levels', default='1-50', help='e.g. 1-10,25,50 (default: 1-50)')
    ap.add_argument('--source', type=Path, default=SOURCE)
    ap.add_argument('--turkish-source', type=Path, default=TR_SOURCE)
    args = ap.parse_args()
    desired = ids(args.levels)
    boards = [b for b in parse(args.source, args.turkish_source) if b.number in desired]
    if {b.number for b in boards} != desired or len(boards) != len(desired):
        ap.error('input has missing or duplicate requested numbers')
    if args.draft_dir:
        folder = args.draft_dir.resolve()
        if folder == ROOT or ROOT / 'Assets' in (folder, *folder.parents):
            ap.error('refusing to place unsolved drafts in the game')
        folder.mkdir(parents=True, exist_ok=True)
        for b in boards:
            (folder / (b.level_id + '.asset')).write_text(asset_text(b), encoding='utf-8', newline='\n')
        return
    targets, summaries = {}, []
    original = legacy_guids()
    # Stage and solve everything first: a failed puzzle must not partly overwrite a chapter.
    with tempfile.TemporaryDirectory(prefix='cube-shift-atlas-') as tmp:
        for b in boards:
            filename = b.level_id + '.asset'
            file = Path(tmp) / filename
            file.write_text(asset_text(b), encoding='utf-8', newline="\n")
            moves, solution = solve(file)
            summaries.append(f'{b.level_id}: S={moves:2} | {b.title}')
            targets[OUT / filename] = asset_text(b, moves, solution)
            meta = OUT / (filename + '.meta')
            if b.number > 25:
                expected = meta_text(b)
                if meta.exists() and read_guid(meta) != uuid5(NEW_ASSET_NAMESPACE, b.level_id).hex:
                    raise ValueError(f'conflicting GUID in {meta}; refusing to rewrite references')
                targets[meta] = expected
            elif read_guid(meta) != original[b.level_id]:
                raise ValueError(f'original GUID changed for {b.level_id}; restore its .meta from version control')
    different = [p for p,v in targets.items() if not p.is_file() or p.read_text(encoding='utf-8') != v]
    if args.write:
        for p in different:
            p.write_text(targets[p], encoding='utf-8', newline='\n')
    elif different:
        sys.exit('Assets do not match source/proofs:\n' + '\n'.join(str(p.relative_to(ROOT)) for p in different))
    print('\n'.join(summaries))
    print(f'{len(boards)} solved boards; {len(different)} files ' + ('updated.' if args.write else 'out of date.'))


if __name__ == '__main__':
    main()
