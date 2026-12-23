# Forward recovery and dead-end audit

This is an exhaustive analysis of settled player-input states, not a random sample. Reverse reachability starts at **all real goal completions**. A *losing* state is reachable, but no remaining forward-only route from that state can win. A blocked step or a fall is rolled back, so neither counts as a turn here.

Across 50 stages, 67,378 distinct movement-relevant states were reachable; 27,644 were losing. **36 stages admit a win from every reachable state**; 14 have at least one losing choice. All starting positions can win. Full Undo/Restart must stay available: the table is not a reason to force the goal or change an objective.

The **frontier** is the number of legal edges from a still-winnable state into a losing region. A **physical sink** has no safe forward move. A **cycle-reachable** losing state can wander indefinitely, potentially exhausting a finite undo history; a fresh restart must recover it. The state counts are not player difficulty ratings or probabilities.

| Stage | Reachable | Viable | Losing | Frontier | Physical sinks | Cycle-reachable |
|:---|---:|---:|---:|---:|---:|---:|
| Level_01 | 5 | 5 | 0 | 0 | 0 | 0 |
| Level_02 | 7 | 7 | 0 | 0 | 0 | 0 |
| Level_03 | 166 | 166 | 0 | 0 | 0 | 0 |
| Level_04 | 178 | 178 | 0 | 0 | 0 | 0 |
| Level_05 | 6 | 6 | 0 | 0 | 0 | 0 |
| Level_06 | 6 | 6 | 0 | 0 | 0 | 0 |
| Level_07 | 129 | 129 | 0 | 0 | 0 | 0 |
| Level_08 | 74 | 74 | 0 | 0 | 0 | 0 |
| Level_09 | 27 | 27 | 0 | 0 | 0 | 0 |
| Level_10 | 126 | 123 | 3 | 3 | 3 | 0 |
| Level_11 | 10 | 7 | 3 | 1 | 0 | 3 |
| Level_12 | 416 | 226 | 190 | 24 | 12 | 178 |
| Level_13 | 14 | 14 | 0 | 0 | 0 | 0 |
| Level_14 | 514 | 514 | 0 | 0 | 0 | 0 |
| Level_15 | 56 | 56 | 0 | 0 | 0 | 0 |
| Level_16 | 24 | 24 | 0 | 0 | 0 | 0 |
| Level_17 | 10 | 10 | 0 | 0 | 0 | 0 |
| Level_18 | 800 | 530 | 270 | 74 | 0 | 270 |
| Level_19 | 560 | 560 | 0 | 0 | 0 | 0 |
| Level_20 | 574 | 272 | 302 | 24 | 0 | 302 |
| Level_21 | 712 | 712 | 0 | 0 | 0 | 0 |
| Level_22 | 354 | 354 | 0 | 0 | 0 | 0 |
| Level_23 | 392 | 392 | 0 | 0 | 0 | 0 |
| Level_24 | 959 | 959 | 0 | 0 | 0 | 0 |
| Level_25 | 3030 | 2280 | 750 | 36 | 0 | 750 |
| Level_26 | 658 | 658 | 0 | 0 | 0 | 0 |
| Level_27 | 454 | 454 | 0 | 0 | 0 | 0 |
| Level_28 | 44 | 44 | 0 | 0 | 0 | 0 |
| Level_29 | 1154 | 1154 | 0 | 0 | 0 | 0 |
| Level_30 | 767 | 767 | 0 | 0 | 0 | 0 |
| Level_31 | 23673 | 4879 | 18794 | 581 | 0 | 18794 |
| Level_32 | 1836 | 1836 | 0 | 0 | 0 | 0 |
| Level_33 | 991 | 991 | 0 | 0 | 0 | 0 |
| Level_34 | 85 | 85 | 0 | 0 | 0 | 0 |
| Level_35 | 204 | 204 | 0 | 0 | 0 | 0 |
| Level_36 | 94 | 44 | 50 | 9 | 0 | 50 |
| Level_37 | 57 | 57 | 0 | 0 | 0 | 0 |
| Level_38 | 1238 | 440 | 798 | 28 | 0 | 798 |
| Level_39 | 217 | 217 | 0 | 0 | 0 | 0 |
| Level_40 | 2502 | 1798 | 704 | 72 | 0 | 704 |
| Level_41 | 3612 | 3612 | 0 | 0 | 0 | 0 |
| Level_42 | 1525 | 1525 | 0 | 0 | 0 | 0 |
| Level_43 | 700 | 700 | 0 | 0 | 0 | 0 |
| Level_44 | 2196 | 1039 | 1157 | 98 | 0 | 1157 |
| Level_45 | 2178 | 2178 | 0 | 0 | 0 | 0 |
| Level_46 | 1484 | 1484 | 0 | 0 | 0 | 0 |
| Level_47 | 1918 | 1892 | 26 | 23 | 22 | 4 |
| Level_48 | 1066 | 501 | 565 | 26 | 10 | 555 |
| Level_49 | 1888 | 1888 | 0 | 0 | 0 | 0 |
| Level_50 | 7688 | 3656 | 4032 | 120 | 0 | 4032 |

## Reproducible first losing choices

Follow the prefix, take the losing input, then **Undo once**. The continuation below wins from the restored state. A dash means no prefix. The observation describes what changed on that turn, not a unique cause. Other, later mistakes may also exist.

| Stage | Reach a viable boundary | Losing input | Observable change | Reviewed design intent | Winning continuation after one undo |
|:---|:---|:---:|:---|:---|:---|
| Level_10 | `RU` | **U** | red floor cooling, automatic travel | Set the dispatch switch before the one-way flight. | `DLLULDRULRDRRUURR` |
| Level_11 | `RRD` | **U** | fuse spent | A fuse can carry one crossing; leaving back toward the start spends it. | `DRD` |
| Level_12 | `R` | **R** | committed to fuse | Open the gate before crossing the fuse to the far bank. | `UULRDDRRRRR` |
| Level_18 | `R` | **L** | fuse spent | Reserve one of the two fuse crossings for the return trip. | `RURURDLURLLLLLL` |
| Level_20 | `-` | **D** | committed to fuse | Set the near-bank switch before committing to the fuse/launch route. | `ULDLUDRURDDDRRUUUR` |
| Level_25 | `ULLDRULRRDDDRRRRR` | **R** | automatic travel | Finish the fuse siding and key work before the capstone flight. | `LDDLUDRUURRRULUUR` |
| Level_31 | `LL` | **R** | fuse spent | Spend and reserve the orchard crossings in the correct order. | `LULDRUUULRDRRRRRDRDRRRLLDDLLLLLLLLDD` |
| Level_36 | `RR` | **L** | committed to fuse | Do not spend the fuse that the spring should skip. | `RDLURLLUU` |
| Level_38 | `-` | **R** | automatic travel | Power the low switch before leaving on the first flight. | `ULDLURRDLURDRURULLLL` |
| Level_40 | `RRR` | **L** | fuse spent | Use the outbound fuse and the reverse launch in the right order. | `RRRDLDLLLLLUULLDLURRRUURR` |
| Level_44 | `RRD` | **R** | committed to fuse | Do the key work before committing to the one-way north island. | `URRRDLDRUULLRDRDLLUURRR` |
| Level_47 | `DD` | **U** | fuse spent | Leave the central fuse toward the workshop, not back to the entrance. | `DDRRRDLULLLLUURRR` |
| Level_48 | `LDL` | **U** | gate opened | Opening the gate early removes an essential ice brake. | `RURRRULUURLLLLLDDDRRRRRRR` |
| Level_50 | `LDLUURRDRRRRRRR` | **L** | fuse spent | Complete remote work and switch the return brake before launching home. | `DDLDLLULLLDDLLLUUUURRRUUURRR` |

## Content reachability

Checked each authored tile column against all moves that can still be followed by a win (including jumps *over* a tile). Also checked that each individual button and pressure plate can actually accept a landing on some such run. This is stronger than a global objective bit alone.

All authored tile columns are traversable on some winning run; every authored button and pressure plate can actually activate on some winning run.

## Bounded undo stress case

On **Level_11**, take its losing witness above, then `LR` to a loop. `LR` returns to the exact same full state, including orientation and used flags. Repeating it past the configured undo limit can remove every earlier viable boundary from history. The Play Mode test must verify the complete bounded rewind and the real, cancellable Pause → Restart path without changing previously earned records.
