# Cube Shift campaign workshop

The 50 stages are drawn individually. They are not random seeds or themed recolors. The runtime consumes ordinary Unity `LevelData` assets; none of the Python tools, source diagrams or QA routes are needed to play.

**Bölüm içerikleri:** Beş bölüm grubunda 50 ayrı tahta var. Türkçe ad ve ipuçları [campaign.tr.txt](campaign.tr.txt) içinde; İngilizce metinleri çevrilmiş kimlik olarak kullanmıyoruz. İki dilde de aynı kayıt, tahta, yüz koşulları ve S hedefi geçerli. [Çözümsüz bölüm atlası](../../Docs/campaign-atlas.svg) gerçek bölüm verilerinden çizilmiş şemalardır, oyun ekran görüntüleri değildir.

## Start here

- [Campaign field atlas](../../Docs/campaign-atlas.svg): all 50 boards in chapter order, with a glyph key, colored-face initials and local circuit labels. Zoom the SVG to inspect small puzzles; hover a tile for its coordinates and rules. No solutions are shown.
- [Design report](design-report.md): difficulty targets, meaningful face/turntable controls, real alternate paths and exact tests of specific circuit designs. Contains **mechanic spoilers**.
- [Independent proof](../CampaignQA/proof.md) and [forward-recovery audit](../CampaignQA/recovery.md): shortest routes, all reachable states and deliberate irreversible decisions. These are developer material, not player hints.
- [Pacing diagnostics](pacing-report.md): exact shortest-path DAG and reference-route choice/quiet-walk counts, not a human difficulty metric.
- [Turkish player guide](../../Docs/Atlas-Rehberi.md): no solution paths.
- [Rank witnesses](rank-paths.tsv): a legal winning A and B route per level, in addition to its certified S. These test score bands, not recommended ways to solve puzzles.

## Edit and verify

Python 3.10+ is sufficient; no third-party packages, fonts, Unity installation or network access are required for this workflow. Run the commands at the checkout root. On Windows, `py -3` can replace `python3`.

```sh
# Read-only checks. These never rewrite a level.
python3 -B Tools/Content/build_campaign.py
python3 -B Tools/Content/test_authoring.py -v
python3 -B Tools/Content/check_text.py
python3 -B Tools/Content/design_checks.py
python3 -B Tools/Content/rank_witnesses.py
python3 -B Tools/Content/teaching_checks.py
python3 -B Tools/Content/pacing_checks.py
python3 -B Tools/Content/build_atlas.py
```

1. Draw the board, its intended interaction and its English hint in [campaign.txt](campaign.txt). Update its Turkish entry in [campaign.tr.txt](campaign.tr.txt); missing translations are an error. Do not change a save ID to translate a title.
2. Run `python3 -B Tools/Content/build_campaign.py --levels 33 --write`. Every selected level is staged and independently solved **before** an asset is touched. If a face cannot reach a lock, the build fails; the tool does not quietly remove the condition. Do not edit generated assets as the primary source.
3. Regenerate the affected QA products. The design report uses actual controlled variants; review changes rather than updating the expected results to mask a regression.
4. Run the Unity checks described in the project README. Offline model checks do not verify performance, actual UI text rendering, meshes, physics integration or mobile touch feel.

```sh
python3 -B Tools/Content/design_checks.py --write-report
python3 -B Tools/Content/rank_witnesses.py --write
python3 -B Tools/Content/pacing_checks.py --write-report
python3 -B Tools/Content/build_atlas.py --write
python3 -B Tools/CampaignQA/campaign_qa.py check --proof Tools/CampaignQA/proof.md
```

`--levels` accepts comma-separated IDs and closed ranges (for example, `9,31-40`). An optional `--draft-dir` emits unsolved temporary data outside `Assets` so a designer can use the standalone solver without publishing incomplete levels. To print one SVG chapter, for example: `python3 -B Tools/Content/build_atlas.py --chapter 4 --output chapter-4.svg --write`.

### Diagram reference

Rows read from north to south. `Up` is world +Z; `Right` is +X. Each occupied coordinate has exactly one tile. Ragged rows are fine; underscores are holes, not invisible floor. A matching `heights:` grid is optional; use a single digit on every tile and an underscore on each void. A two-level difference is a wall.

| Mark | Role |
|:--|:--|
| `S`, `G`, `.`, `_` | Spawn, exit, floor, void |
| `!`, `x` | Cracked floor cools down after leaving; a spent fuse is permanent for that run |
| `=`, `-`, `:` | Ice entry, continuing ice, non-slippery landing. Ice carries the incoming direction; it is not a one-way belt. |
| `^`, `%` | A spring skips intermediate landing effects, then evaluates its destination; `%` is an ordinary dry landing with a distinctive look. It can instead land on a switch or more ice. |
| `r` | Clockwise turntable: top/bottom stay put; side faces rotate. No additional voluntary move. |
| `,` | Optional dry breakable-exit marker (legacy tile type) |
| Other marks | Declared per-level in `circuits:`; reuse a channel name for components wired together. |

```text
circuits:
a button latch Green
A door latch Green
p plate tide Blue toggle once
B bridge tide Blue off
Q bridge tide Blue on
```

Buttons latch their gates open. Plates can `activate`, `deactivate` or `toggle` every bridge on their channel; `once` makes a plate single-use. Two bridges on the same channel can start in opposite states. Only a button/plate reads the cube's bottom face; a door/bridge face field identifies a circuit visually, not a second entry lock.

By default the goal asks for every mechanic family that appears. Optional `need: crack button jump ice plate bridge fuse turn` may select a subset; `need: none` is explicit. It is not sufficient to open a bridge to earn its traversal objective. A spin bit is never offered as proof that yaw matters: the design test removes that bit **and** the physical turntable, then searches again.

### Rank and reference safety

- S is the exact minimum **accepted voluntary moves** of a real solution. Forced ice rolls, overflights and yaw do not cost extra. The route is stored in `verifiedSolution`.
- Under the shipping rank rule, A permits `par + max(2, ceil(0.35 × par))`; B still means a completed board. The regression routes add legal reversible moves and replay the complete result without Undo, a fall or post-goal input. They are not creative route recommendations.
- `Level_01` through `Level_25` keep all [original asset GUIDs](legacy-guids.tsv), names and IDs. New asset IDs use a fixed deterministic namespace. `displayName` / `displayNameTr` and `playerHint` / `playerHintTr` never participate in identifying a save.
- Stages 1–9 admit a route to victory from every safely reached state. Deliberate commitments later include spending the only remaining return fuse, leaving a key behind a one-way flight, and opening a gate that was acting as an ice brake. Undo and Restart must stay available. The recovery audit keeps remaining intentional cases explicit rather than accepting new accidental traps.
