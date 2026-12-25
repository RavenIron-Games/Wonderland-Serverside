# Wonderland 1.13.3: the gate record

The DLL that ships: **sha256 e1015485b597573adbb3301dc17c42542395b66beddd10e750427e9459cd15c9**, built 2026-12-24. It is the file that was tested and the file that runs on the
owner's server since 2026-12-24 22:29 EST: never rebuilt since (the publicizer's output differs from run to run, so a rebuild has another hash).
The package: `Wonderland-v1.13.3.zip`, sha256 739368cad988f60982f921427ce4c9d843f125edcf51207f2ac80aba4cf3167e, entries stamped 2026-12-25 06:14:24.

| Step | Result | Where it comes from |
|:--|:--|:--|
| 1 build, Release | PASS, 0 warnings, 0 errors | `spread-test-e1015485.txt` |
| 2 reference check, dedicated server | PASS, 11,369 references, 56 Harmony targets | same |
| 2b offline checks | not applicable: the shared protocol and the translated messages did not change | the diff since v1.13.2 |
| 3 headless server, three stand-in players | PASS, 28 of 28 (its new part S on 1.13.2: 9 of 11, it fails the two checks for this change) | same |
| 3 whole mod package of a live server on a copy, eight stand-in players, this DLL | PASS, 6 of 6, 0 error lines | 2026-12-24 |
| 4, 4b, 9, 11 client, windows, mod-manager install, two players | not applicable: server only (the owner's exception) | |
| 5 design check | NOT ASSESSED: the change is covered by step 3, the older rows were not run again | |
| 5b server authority and sync | PASS: no RPC and no synced setting was added or changed (4 source files) | the diff since v1.13.2 |
| 6 leftovers | PASS: no log line, test hook or TODO in the lines added | same |
| 7 credits | PASS: no new library or borrowed file | same |
| 7b manifest | PASS 5 of 5: 1.13.3 free on both stores, both dependencies current on both, link 200, icon 256 x 256, description re-read and still true | 2026-12-25 |
| 8 fold | PASS: 36 badges, store texts 3 of 3, PDB matches, the zip's DLL is the tested DLL | 2026-12-25 |
| 10 a world and config from 1.13.2 | PASS: the owner's live world came up on this DLL twice, on two machines, 0 error lines | 2026-12-24 and 25 |

**NOT ASSESSED:** a real player at a real wheel, and the numbers with real players on. Nobody had been online on the live server since the update when this was released.
