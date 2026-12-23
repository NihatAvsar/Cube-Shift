# Cube Shift: campaign minimum-move certificates

Generated from the saved assets and tile prefabs, independently of their supplied solutions.
Recompute: `python3 -B Tools/CampaignQA/campaign_qa.py check --proof Tools/CampaignQA/proof.md --oracle Tools/CampaignQA/turns.tsv --probes Tools/CampaignQA/probes.tsv --verify-proof`.
`U/R/D/L` are arrows (+Z/+X/−Z/−X). Each character is one accepted, manual input.
Rolls include automatic travel; expansions count distinct settled states searched before the first victory.
The route column replays the authored S solution. Multiple equal optima are possible.

Across 50 levels: **845 manual inputs** and **943 physical rolls** on these S paths.

Objective bit values: crack 1, button 2, jump 4, ice 8, plate 16, bridge landing 32, spent fuse 64, turntable 128; masks add the required bits.

| Level | Stage | Required mask | S = minimum | Physical rolls | BFS expansions | One optimal input string |
|:---|:---|---:|---:|---:|---:|:---|
| Level_01 | First Turn | 0 | 4 | 4 | 4 | `RRUU` |
| Level_02 | Closing the Circuit | 2 | 5 | 5 | 6 | `RRRUU` |
| Level_03 | Side Entrance | 2 | 5 | 5 | 24 | `RRUUR` |
| Level_04 | Quarter Loop | 2 | 10 | 10 | 71 | `URRDLURURR` |
| Level_05 | Rest Stop | 8 | 4 | 6 | 5 | `RUUR` |
| Level_06 | Across the Cut | 4 | 5 | 7 | 5 | `DDRRD` |
| Level_07 | Sidewinder | 10 | 9 | 11 | 31 | `RRULLRURR` |
| Level_08 | Homeward Signal | 2 | 12 | 12 | 55 | `DRURRLLLUURR` |
| Level_09 | Rivet Line | 1 | 8 | 8 | 26 | `DDRRUURR` |
| Level_10 | Depot Dispatch | 15 | 15 | 19 | 109 | `LULDRULRDRRUURR` |
| Level_11 | Tear Along the Seam | 64 | 6 | 6 | 9 | `RRDDRD` |
| Level_12 | Seal the Envelope | 66 | 12 | 12 | 269 | `RUULRDDRRRRR` |
| Level_13 | Drawbridge | 48 | 7 | 7 | 11 | `RRUURRR` |
| Level_14 | Counterweight | 48 | 16 | 16 | 124 | `RRRUUULDLLRRUURR` |
| Level_15 | Cold Return | 10 | 14 | 20 | 48 | `URULURDLRDLULL` |
| Level_16 | Polarity | 48 | 11 | 11 | 20 | `RRRRUUDDRRR` |
| Level_17 | Stepwell | 0 | 8 | 8 | 9 | `DDRRRUUL` |
| Level_18 | Ferry House | 112 | 16 | 16 | 683 | `RRURURDLURLLLLLL` |
| Level_19 | Door to Door | 2 | 21 | 21 | 437 | `LULRRRRRRDLURLLLLUULL` |
| Level_20 | Switchmaster | 118 | 18 | 20 | 494 | `ULDLUDRURDDDRRUUUR` |
| Level_21 | Double Dividend | 50 | 24 | 24 | 587 | `RRRULDLLLUUUDDRDRRURRUUR` |
| Level_22 | Tuning Fork | 2 | 11 | 11 | 210 | `UULDLURRRUU` |
| Level_23 | Glacier Switch | 56 | 14 | 16 | 175 | `RDRULLDRURRUUR` |
| Level_24 | Scrap Cycle | 67 | 16 | 16 | 854 | `DLLULULLDURRRURR` |
| Level_25 | Prism Relay | 127 | 25 | 30 | 2306 | `ULLDRULRRDDDDDRUURRRULUUR` |
| Level_26 | Second Shift | 50 | 18 | 18 | 626 | `UDLULLLURRDRRRRRRU` |
| Level_27 | Through Freight | 60 | 17 | 23 | 310 | `RRUURDDLUULLLLULL` |
| Level_28 | Quarter Deck | 130 | 7 | 7 | 22 | `RRRRURU` |
| Level_29 | Coil Winder | 58 | 15 | 27 | 479 | `RRDLULDDRUDRDRR` |
| Level_30 | The Escapement | 112 | 16 | 16 | 666 | `RRRRRURULRDDRRUU` |
| Level_31 | Glass Orchard | 114 | 38 | 38 | 23050 | `LLLULDRUUULRDRRRRRDRDRRRLLDDLLLLLLLLDD` |
| Level_32 | Roofline | 113 | 24 | 24 | 1272 | `RRRRUUULDRRRUULLLLRDDLLL` |
| Level_33 | Airlock | 130 | 12 | 12 | 455 | `RRRRULLRRURR` |
| Level_34 | Ghost Line | 6 | 19 | 23 | 56 | `RRRURDDDLURDDUULULL` |
| Level_35 | Block Brake | 14 | 21 | 32 | 142 | `RUUULDDDRUURULLDDDRRU` |
| Level_36 | Needle Thread | 70 | 11 | 13 | 65 | `RRRDLURLLUU` |
| Level_37 | Reverse Manifest | 65 | 8 | 8 | 38 | `URRRLULL` |
| Level_38 | Switchback Viaduct | 62 | 20 | 25 | 962 | `ULDLURRDLURDRURULLLL` |
| Level_39 | Bascule Yard | 56 | 12 | 15 | 98 | `LLULDRDURUUU` |
| Level_40 | The Glassworks | 127 | 28 | 32 | 1953 | `RRRRRRDLDLLLLLUULLDLURRRUURR` |
| Level_41 | Moon Clock | 130 | 14 | 14 | 2476 | `RURDDRUURURRRR` |
| Level_42 | Arc Lamp | 54 | 26 | 30 | 750 | `RRRUURDLULDRURDDLRRRDLURRR` |
| Level_43 | Star Chart | 58 | 30 | 32 | 492 | `URULDDRRRDDRUULLLLDDLDURUULLLL` |
| Level_44 | Afterimage | 126 | 24 | 30 | 1897 | `RRRRRDLDRUULLRDRDLLUURRR` |
| Level_45 | Negative Space | 50 | 24 | 24 | 711 | `RDLURRRRRRRLDRULLLUULLLL` |
| Level_46 | All Lights On | 54 | 33 | 35 | 1433 | `DRULLLLLURDRRRRDURULDRLLLLLLLLULU` |
| Level_47 | Shadow Step | 246 | 19 | 21 | 658 | `DDDDRRRDLULLLLUURRR` |
| Level_48 | Darkroom | 122 | 22 | 25 | 884 | `RRULUURLLLLLDDDRRRRRRR` |
| Level_49 | Twilight Switchboard | 50 | 48 | 48 | 1773 | `URDLLLURLLLLLDLURRRRRRUUUDDDLLLLLLDRURRRRRRRRRRR` |
| Level_50 | Last Light | 255 | 43 | 50 | 7413 | `LDLUURRDRRRRRRRDDLDLLULLLDDLLLUUUURRRUUURRR` |
