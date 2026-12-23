# Differential gate sensitivity

Every row starts from a **temporary copy of production C#**. Exactly one plausible rule change is applied and compiled. The listed real player-input witness is the first rejection by the unchanged independent state graph. The unmodified source passes the same stage graphs first. This is mutation-test evidence for the listed faults, not a general bug-detection percentage or a Unity engine/playthrough.

Reproduce: `python3 -B Tools/CampaignQA/sensitivity.py` with .NET 10 on PATH. `--graph-dir` accepts earlier complete shards; default generation stays outside the project.

| Wrong rule | Stage | Actual input to representative | Probed action |
|:---|:---|:---|:---|
| Let an early exit win without its objectives. | 09 | `RRR` | `R/MOVE` |
| Read the top instead of the arriving bottom face. | 03 | `UR` | `R/MOVE` |
| Drop the intermediate physical rotation of a jump. | 06 | `D` | `D/MOVE` |
| Always slide south instead of following entry. | 05 | `(spawn)` | `R/MOVE` |
| Evaluate intermediate jump cells as ordinary landings. | 06 | `D` | `D/MOVE` |
| Charge every automatic continuation as a manual input. | 05 | `(spawn)` | `R/MOVE` |
| Award bridge traversal for pressing its plate. | 13 | `R` | `R/MOVE` |
| Activate instead of toggling the linked bridge. | 16 | `RRRRU` | `U/MOVE` |
| Allow a spent single-use switch to retrigger. | 30 | `RRR` | `L/MOVE` |
| Let a player enter an inactive bridge. | 14 | `UURRU` | `U/BLOCK` |
| Allow walking across a two-tier cliff. | 17 | `R` | `R/BLOCK` |
| Silently reject a hole instead of falling and rewinding. | 01 | `(spawn)` | `U/RECOVER` |
| Restore red floor one manual turn too early. | 09 | `DDR` | `R/MOVE` |
| Destroy a fuse on entry rather than departure. | 11 | `RR` | `D/MOVE` |
| Turn the logical rotor counterclockwise. | 28 | `(spawn)` | `R/MOVE` |
| Keep newly earned flags after Undo. | 02 | `(spawn)` | `R/MOVE` |
| Lose the restored entry direction on fall/Undo. | 01 | `R` | `U/RECOVER` |
| Restore the cube but leave the switch/door changed. | 02 | `(spawn)` | `R/MOVE` |
