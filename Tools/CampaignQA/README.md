# Campaign QA

Two independent checks meet at the player's input: Python searches the serialized board; Unity replays the resulting witness through the actual player controller, tiles, menu and scorecard. The Python proof is **not** a claim that Unity or a device build was run.

## Quick checks (Python 3.10+; no packages)

From the repository root:

```sh
python3 -B -m unittest discover -s Tools/CampaignQA -p 'test_*.py' -v
python3 -B Tools/CampaignQA/campaign_qa.py check --proof Tools/CampaignQA/proof.md --oracle Tools/CampaignQA/turns.tsv --probes Tools/CampaignQA/probes.tsv --verify-proof
python3 -B Tools/CampaignQA/invariants.py
python3 -B Tools/CampaignQA/recovery.py --report Tools/CampaignQA/recovery.md --witness Tools/CampaignQA/recovery.tsv --verify
```

- [proof.md](proof.md) has the exact minimum and an executable, complete S route for every stage. `U/R/D/L` mean the Up/Right/Down/Left inputs: world `+Z/+X/-Z/-X`, not screen-relative camera vectors. Automatic steps do not cost moves; time is recorded, not graded.
- [turns.tsv](turns.tsv) is a compact per-input reference, including the initial state. Its six face digits are Unity `CubeFace` values in top, bottom, front (+Z), back, left, right order. `dynamic` is in asset tile order: button used, door open, bridge active and plate used are `0/1`; OneTime is `0` untouched, `1` occupied or `3` spent; red is `0` solid, `a` cracked beneath the cube, `x` missing for this next turn. Other tiles are omitted. All eight objective bits, not just required bits, are compared.
- [probes.tsv](probes.tsv) specifies alternative inputs at reachable reference-route boundaries. The Unity harness distinguishes an immediate **BLOCK**, an accepted fall followed by **RECOVER** (no history or counter change), and a successful alternative **MOVE** that must match its independent state before being undone. There is at most one probe per case per stage; no synthetic teleport or save edit creates the branches.
- `--verify-proof` reads but never overwrites the files. After an intentional design change, regenerate by running the same `check --proof … --oracle … --probes …` command **without** that flag, then inspect the diff. A wrong/missing stage, unsolved board, unsupported data, bad route, non-minimal S or stale checked-in file fails. A search budget exhaustion is reported as **unknown**, never as unsolvable.
- `invariants.py` checks that each level's optimum survives coordinate translation, permuted asset order, renamed links, and all physically equivalent board/face symmetries. Non-rotor levels support the eight rotations/reflections of a square; a clockwise-only turntable supports four rotations, **not** reflections. Actual mechanical duplicates are rejected, but reusing a floor silhouette with a different puzzle is allowed. As negative controls it solves a goal-only relaxation and solves each rotor layout with only the rotor replaced by normal floor **and its objective removed**; neither is a playable mode.

For a single stage:

```sh
python3 -B Tools/CampaignQA/campaign_qa.py solve Assets/Levels/Level_01.asset --json
python3 -B Tools/CampaignQA/campaign_qa.py replay Assets/Levels/Level_01.asset --trace
python3 -B Tools/CampaignQA/campaign_qa.py replay Assets/Levels/Level_01.asset RRUU
```

`solve` ignores the designer's stored route and target. `replay` accepts either a compact direction string or an unambiguous comma-separated/whitespace-separated list of directions. It rejects prose, extra commands after the win, holes, blocked inputs and premature goals.

## What the proof counts

FIFO breadth-first search starts from the real spawn orientation (top Blue, bottom White, front Green, back Purple, left Red, right Yellow). A state includes location, physical cube rotation, objective flags, individually open doors/bridges, single-use plates, spent OneTime cells and red-cell cooldowns. A legal edge is one accepted manual input plus its entire resolved automatic chain. A blocked input or a fall that rolls back the pending turn changes no settled state. Undo restores an earlier boundary; it cannot lower the length of a new optimal forward path.

Search discards objective bits not required by this level, cosmetic button/plate lights that affect no future actions, and orientation on boards with **no** face-dependent rule anywhere. A successful button can only open already-latched doors; repeating that operation is idempotent. The single-use plate bits and all actual door/bridge states are always retained. A turntable affects orientation even on those boards, but if nothing can read a face then positions and legal future actions are unchanged. The witness is replayed again **without** those reductions, including every rotation. BFS expands all smaller input depths before accepting a win.

| Bit | Gets credit when… |
|---:|---|
| 1 | A red tile cracks on a valid landing. It remains safe while occupied, is absent for the rest of the departure turn and all of the next accepted turn, then returns. |
| 2 | A button accepts its post-roll bottom face; it opens only doors carrying its exact link ID. |
| 4 | A jump actually launches. Both cells are preflighted; a void may be crossed in the middle, but not landed on. Passed-over cells do not fire. |
| 8 | Ice actually starts an automatic roll in the incoming direction. A wall or closed bridge may stop the cube safely; a final void causes recovery. |
| 16 | A pressure plate accepts its face and use-state; activate, deactivate or toggle applies to its linked bridges individually. |
| 32 | The cube **lands** on an active bridge, not merely on its pressure plate. |
| 64 | The cube **leaves** a OneTime tile; it then becomes a permanent hole in this run. |
| 128 | The cube lands on a turntable and makes its clockwise quarter turn about world up. Top/bottom stay unchanged; it does not cost another input. |

Normal steps permit height changes of at most one. Closed doors/inactive bridges block rather than becoming holes. The goal requires an actual landing on the goal cell with every required bit; a jump over the goal does not win. Temporary or permanent holes crossed in a jump retain the take-off height until the next supporting cell.

The release `check` also opens the serialized shared rig: every tile slot must target the expected prefab root carrying the expected script GUID (not just any existing prefab); unsupported persistent Unity events fail closed. Each LevelData must actually reference the LevelData script. All six painted physical cube slabs must align with their logical world axes and point to visible materials of the advertised colour. This is a structural check, not a replacement for visual inspection after post-processing or under colour-vision aids.

## Recovery analysis and complete source-linked differential

[Forward recovery report](recovery.md): unlike the shortest-path check, this exhausts the entire reachable directed decision graph, then works backwards from **all** legitimate wins. Both approachable-but-unfirable contacts and tile columns that can never occur on a winning run are rejected. The first nine introductory stages admit no losing state; later deliberate one-way commitments have an explicitly reviewed list. New losing stages fail the release gate rather than being automatically approved. Every listed branch gets an independently replayable exact input prefix, a losing input and a winning continuation after one Undo. Read the counts as states, not as player failure rates.

The larger source-linked gate deliberately uses **no state projection**. Each node retains actual position, all six faces, previous direction, **all** objective flags, per-button/plate lights, doors/bridges/fuses and red cooldown. Height is determined by the occupied tile. The first row for each nonterminal state gives a shortest *actual input prefix* from spawn (not a state to inject). Every such state is tested in all four directions: immediate block, real physical fall + rollback, successful move, or actual win. Terminal states are counted separately on arrival. Elapsed time, unbounded move count, arbitrary live-input timing and every possible historical undo lineage are **not** finite state dimensions; counters at the representative prefix and observed edge, and actual rewind state, are checked separately.

Generate temporary compressed shards **outside** the checkout (default 1 worker, maximum 2). Run the C# harness against them; the exporter alone is not a runtime pass. Use .NET 10 for the source-linked test host:

```sh
CASES="$(mktemp -d)"
python3 -B Tools/CampaignQA/full_graph.py --from 1 --to 50 --workers 1 --out "$CASES"
dotnet run --project Tools/TurnQA/TurnQA.csproj -c Release -- --graph "$CASES" --from 1 --to 50
```

Each shard is published atomically, with a range manifest recording full state/edge classifications, distinct terminals, maximum prefix length and elapsed time. The C# reader uses actual player moves and Undo to get to each prefix; it resets and replays when a real victory locks inputs. A small CI shard can use `--from 28 --to 28` on both commands. `--stats-only` re-enumerates without writing; a limit failure is **incomplete** coverage, never a pass. Do not commit the large temporary tables.

## Can a wrong game rule slip through?

The [mutation witness table](sensitivity.md) is a separate qualification of the tests, not a gameplay mode. The optional command below compiles isolated temporary copies of 18 plausible wrong **production C#** rules, without touching shipping sources, and expects the genuine graph reader to reject each with a named player input. A compiler failure, unrelated crash or a surviving defect is **not** a detection. The original C# must first pass the same stages. Use `--list` or, for quick CI, `--only objective-mask,turntable-chirality`. Temporary build and graph files are deleted on exit.

```sh
python3 -B Tools/CampaignQA/sensitivity.py --report Tools/CampaignQA/sensitivity.md --verify
```

## Unity Play Mode integration gate

Use the exact editor in `ProjectSettings/ProjectVersion.txt`, a licensed environment and an isolated checkout. In batch Edit/Play Mode the project uses a transient progress store, **not the player's save**. The harness refuses interactive runs. No goal, tile or frame is forced; it never calls `CompleteLevel` or edits an asset. Keep the batch process alive until it exits; **do not use `-quit`**.

```sh
"$UNITY" -batchmode -nographics -projectPath "$PWD" \
  -executeMethod CubeShift.EditorTools.CampaignQAReplay.Run \
  -cubeQAFrom 1 -cubeQATo 50 -logFile "$PWD/campaign-playmode.log"
```

The complete run starts via the real Home **Continue / Begin route** button, validates the stage atlas/settings without erasing progress and the bilingual, read-only stage notebook on stages 1 and 28, checks the unique input EventSystem on every scene, then sends the reference inputs with `TryMove`. Each settled turn is compared with the independent TSV: position/height, physical quaternion vs expected world-face normals, all logical faces, objectives and mutable world flags. It undoes and replays every nonterminal input, rewinds three turns at the fourth input when available, and checks real off-board recovery on stages with an adjacent starting hole. The first real stage deliberately earns a slower six-input, noncanonical ribbon, retries to earn its four-input S, then retries with six again to prove a longer completion cannot overwrite the better path. For each of the 50 genuine S clears the personal notebook is checked at **every** boundary: input direction, x/z cell, physical span (including forced steps) and observed bottom face. A never-cleared stage must not expose a ribbon. Translated-only and height-changed in-memory clones separately test valid/stale readback; cropped/damaged, detached copies must not decode or affect the valid record. The actual bilingual viewer is exercised from the real first-stage Retry. No saved record is seeded or overwritten by the harness. It verifies S on the scorecard, the in-memory records, every **Continue** transition, and stage 50 returning to the final atlas chapter. The separate [recovery witness](recovery.tsv) tests actual HUD Undo and cancellable Pause → Restart from every reviewed forward-losing stage. A real losing-region loop is played past the configured undo capacity; every retained turn is unwound until the stack genuinely runs out, then Restart must still restore the fresh attempt and keep previous records intact.

For a fast diagnostic use `-cubeQAFrom 1 -cubeQATo 3`; a range starting above 1 loads only that first stage as a fixture, then uses normal progression. `-cubeQAOracle <path>`, `-cubeQAProbes <path>` and `-cubeQARecovery <path>` override the three TSVs. `-cubeQASkipAtlas` skips the menu/notebook sweeps during early content work; omit it for release. A pass writes `[CampaignQA] PASS …` and exits 0; a mismatch, timeout or engine error exits nonzero. Headless checks are not a substitute for real graphics, sound, touch, aspect-ratio or target-device acceptance.
