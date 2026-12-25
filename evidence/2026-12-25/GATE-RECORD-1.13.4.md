# Wonderland 1.13.4: the gate record

The DLL that ships: **sha256 c11e2306b122af1900d7fa0de83300fb235fc24029cd6bf202dc1627c33eed1b**, built 2026-12-25. It is the file that was tested and the file that runs on the
owner's modded server since 2026-12-25 16:25 EST: never rebuilt since (the publicizer's output differs from run to run, so a rebuild has another hash).
The package: `Wonderland-v1.13.4.zip`, sha256 007255ca2271fd4b140b816aa1020770edce697c8942f987b4b471e143237a16, entries stamped 2026-12-25 16:34:50.

| Step | Result | Where it comes from |
|:--|:--|:--|
| 1 build, Release | PASS, 0 warnings, 0 errors | `spread-test-c11e2306.txt` |
| 2 reference check, dedicated server | PASS, 56 Harmony targets | same |
| 2b offline checks | not applicable: the shared protocol and the translated messages did not change | the diff since v1.13.3 |
| 3 headless server, a world of a million objects, nobody on (new part W) | PASS, 9 of 9: one walk finds what the game's own search finds (1,020 of 1,020), stations fill up, beside a Keeper Stone too, nothing lost or doubled | same |
| 3 the same on 1.13.3, for comparison | PASS, 9 of 9: the behaviour is the same, the time is not | same |
| 3 headless server, three stand-in players (parts S, R, M, B, H) | PASS, 28 of 28 | same |
| 4, 4b, 9, 11 client, windows, mod-manager install, two players | not applicable: server only (the owner's exception) | |
| 5 design check | NOT ASSESSED: the change is covered by step 3, the older rows were not run again | |
| 5b server authority and sync | PASS: no RPC and no synced setting was added or changed (5 source files) | the diff since v1.13.3 |
| 6 leftovers | PASS: no log line, test hook or TODO in the lines added | same |
| 7 credits | PASS: no new library or borrowed file | same |
| 7b manifest | PASS 5 of 5: 1.13.4 free on both stores, dependencies unchanged since 1.13.3, link 200, icon unchanged, description re-read and still true | 2026-12-25 |
| 8 fold | PASS: 36 badges, store texts 3 of 3, PDB matches, the zip's DLL is the tested DLL | 2026-12-25 |
| 10 a world and config from 1.13.3 | PASS: the owner's live world came up on this DLL, 0 error lines | 2026-12-25 |

**On the live server, nobody on:** Wonderland took 4.66 to 4.96 ms of a frame before (three five-minute reports), 1.06 ms in the first five minutes after.
**NOT ASSESSED:** the numbers with real players on. Nobody had been online on that server since the update when this was released.
