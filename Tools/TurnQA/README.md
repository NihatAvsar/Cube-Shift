# Source-linked turn regressions

Run from the repository root with an installed **.NET 10 SDK**. No NuGet test package or Unity license is needed for this check.

```sh
dotnet run --project Tools/TurnQA/TurnQA.csproj -c Release
```

This runs the actual C# player controller, keyboard/swipe/physical-pad adapters, face tracker, individual tile behaviours, circuit binding, authored marker meshes, turn-history ring and level completion gate. Test-only adapters supply controlled frame ticks, synthetic device events, transforms and in-memory render/collider flags. They do **not** reproduce Unity rendering, lighting, native physics, audio output, the event-module timing on real hardware, or platform builds.

The default run:

1. Exercises all 24 cube orientations, inverse rolls, quarter-turn yaw, a mixed ice→jump-over-void→turntable chain at three frame rates, bounded history, multi-turn undo, full rollback across falls, doors, bridge geometry, red regeneration, one-time departure, modal and input locking.
2. Checks actual generated triangles: top-facing winding, local bounds, one shared mesh per symbol, six pip patterns, locked/unlocked goal signs, hole/restore visibility, and nominal contrast changes on activated and rewound switches. These are geometry checks, not screenshots.
3. Reads the **50 serialized level assets**, resolves each rig prefab by its imported GUID and checks the tile script and relevant serialized defaults. It replays each certified route at two frame/effects settings. Every nonterminal input is undone and replayed; every reference pose, position, mutable tile flag, and objective mask is compared to the independent TSV oracle.
4. Feeds the independent off-route branches from `Tools/CampaignQA/probes.tsv` through the real C# controls, and also probes obvious adjacent mistakes along the routes. Committed victories are never reopened. Known truly isolated positions in stages 47 and 48 must retain Undo.

`--fixtures-only` skips the serialized campaign pass. Pass `--root <project>` when invoking from outside the checkout.

## Full reachable-state agreement

Generate the independent finite graph into a **temporary directory outside the repository**, then consume it:

```sh
python3 -B Tools/CampaignQA/full_graph.py --from 1 --to 50 --workers 1 --out ../cube-graph-cases
dotnet run --project Tools/TurnQA/TurnQA.csproj -c Release -- --graph ../cube-graph-cases
```

For a smaller diagnostic, pass `--from 47 --to 48` to *both* tools. The C# runner also accepts one `Level_NN.tsv.gz` file with its matching manifest in that directory. Fixtures are streamed, not copied into Assets. The runner verifies per-stage state, terminal, action and prefix counts against the independent export manifest, so a truncated set of rows cannot yield a release pass.

Each nonterminal representative is reached by its **real input prefix** (reusing natural Undo along common prefixes). All four directions run. The C# transition must match BLOCK / actual fall-RECOVER / MOVE / WIN and the predicted concrete state. Every nonwinning MOVE is undone and compared to its full prior world. After a WIN locks play, the runner constructs a fresh authored board and reaches the next position by input, never by injecting the supposed answer. The finite state covers grid position, six world faces, incoming direction, all completed objectives and per-tile puzzle flags. Elapsed clock, unbounded move count and arbitrarily long undo lineage are not separate graph vertices; the count for each concrete prefix and the history transitions are still checked.

Use [the Editor replay](../CampaignQA/README.md) for Unity's real scene/menu lifecycle. A packaged player, a GPU and an actual touch device remain distinct acceptance checks.

**Interrupted animation boundaries.** Included in the default run; invoke alone with `dotnet run --project Tools/TurnQA/TurnQA.csproj -c Release -- --in-flight`. The test measures the real production coroutine's yielded frames at a 60 Hz source clock on all 845 certified inputs and 83 independent off-route falling commands. At every one of 17,367 pre-commit sample points it freezes the menu/app focus/OS clock, verifies that no pose, state or time advanced, then deactivates and re-enables the actor GameObject. Only its pending turn may be canceled; the previous floor, complete pose, objectives, tile flags, history, and unearned save must remain intact. Every stage then earns its original route normally. Includes 2,739 falling, 1,582 forced/airborne and 54 rotating-platform samples. This exhausts these concrete frame traces, not every possible device framerate.


## Gamepad and player-field signage

The default run also parses the real rig's component IDs and exercises the source-linked gamepad adapter with synthetic input samples. A separate **licensed Unity Editor** gate uses the installed Input System package, a real virtual device, the actual Level_01 scene and the ordinary PlayerLoop:

```sh
Unity -batchmode -nographics -projectPath /absolute/path/to/checkout -executeMethod CubeShift.EditorTools.CampaignPadQA.Run -logFile /absolute/path/to/cube-pad.log
```

Use a disposable checkout and omit `-quit`; the asynchronous runner exits 0 on success or 1 on failure. It refuses interactive sessions or pre-existing gamepads. Test events cover D-pad versus analog priority, the LB rewind, the Start pause overlay, holding a direction across a fall and scene reload, hot swapping and finishing by controller. Progress is session-local. This is not a physical-controller or mobile certification.

On a licensed machine running normal-rate (ideally 60+ fps) dynamic input updates, append `-cubeQAPadWindow` for a stricter timing test. Two real virtual-device press/release pairs are queued in separate Input System updates, the second while the actual cube is near the end of its first ordinary roll. It must arrive at the second cell with two independently reversible commands. It reports a sampling-cadence failure if the runtime jumps across that window; it does not fake a native frame or force a movement. The regular gate also checks that reading time is zero, a first accepted gamepad move starts the clock, pause freezes it, returning to spawn with LB does not reset it, restart clears it, and the goal's saved time remains frozen.

The deterministic source gate covers early vs late fresh key/pad/analog taps; first-wins and expiry across a deliberate stall; first-cell gap, gate, and mid-roll gate changes; focus/suspend at the exact final roll yield or in flight/turntable/fall; adapter/device removal and hot swaps; held inputs across a modal opened and closed within one frame; repeat and special-chain suppression. Only a new voluntary command starts time, including a turn that eventually falls. The inspector option `allowLateMoveBuffer` disables the 80 ms feature without changing deliberate manual moves.

The [Turkish tile and face sign sheet](../../Docs/Karo-Isaretleri.svg) comes from the actual marker meshes and project material swatches. Reproduce from the project root with `dotnet run --project Tools/TurnQA/TurnQA.csproj -c Release -- --sign-sheet Docs/Karo-Isaretleri.svg`. It is a top-down vector reference, not a lighting or gameplay screenshot.

## Builder and earned-route coverage

The default run also executes the production `LevelBuilder.Start` and `RebuildLevel` integration (`--builder` to run that part alone). A deliberately narrow fixture decodes the authored shell/rig references, tile prefab hierarchies, serialized script fields, box sizes and material swatches. The engine adapter models prefab instantiation, lifecycle callbacks and deferred destruction; no rule for positioning, linking, rebuilding, signing or solving a board lives in that adapter. Across the 50 stage shells it checks 889 cells, 533 floor signs, 49 support columns, two same-frame rebuilds per stage (one interrupts an active roll), all 845 certified commands, and 50 earned wins. Fourteen independent losing-branch witnesses are played, undone, re-entered and rebuilt separately. One real authored losing loop exceeds the configured 96-turn buffer; every retained undo boundary and the unchanged save are checked before a fresh winning playthrough. The two valid startup orders of manager and builder are both exercised. A synthetic elevated/offset board covers non-unit tile/cube sizes and confirms bad replacement data leaves the last working board intact. This is not a native Unity asset import or renderer.

The actual `ProgressManager`, `CampaignPreferences`, trace and `PersonalRouteNotebook` are source-linked; only the native PlayerPrefs store is replaced with private in-memory values. Each completed route's boundaries, diagram distances, directions and bottom faces are checked against the independent oracle. Other fixtures prove incomplete play/falls cannot replace a record, a worse or equal record does not displace an existing valid best, the 512-input diagram limit does not invalidate a real score, and Undo can bring an over-limit or unsupported curved branch back into a representable run.

**Storage errors during a real authored goal.** The default source suite enters the actual Level_01 data through the real builder and manager, follows its four player inputs, and injects `PlayerPrefsException` at five distinct boundaries: score integer write, partial score time write, result flush, personal-route string write, and route flush. The winning player, result contract, S/4-move score, frozen time, unlock and earned route remain valid in RAM. Both Next and Restart requests are checked; gameplay and normal settings/scene saves must not implicitly retry persistence. A retry against the still-failing store remains session-only; a later explicit healthy retry persists every pending key. A simulated cold process discards the volatile platform and managed caches and verifies the durable snapshot, including unrelated data. This is deterministic failure injection through the native storage port, not a physical blocked-drive test, a Unity UI click rehearsal or an ad-SDK test.

**Optional presentation faults.** The default source suite compares intact and faulted gameplay at 19 real audio/particle/circuit entry points, including normal motion, a true authored four-input win, fall/Undo, one-time and cooling red floors, face rejection, linked gate/bridge, jump, ice and yaw. Unity's three observed sibling exception types and specifically demonstrated destroyed-handle/child null references are injected into the optional port. The independent audio, particles and circuit lanes warn once, stop attempting the broken service for that stage, and try again on a new board; a failing circuit view is deactivated without affecting its tiles. Unrelated rule/managed errors are not swallowed. With the fake native ports disabled, the warmed real facade allocates zero managed bytes across three 10,000-iteration windows. None of this substitutes for native renderer/audio device measurement.
