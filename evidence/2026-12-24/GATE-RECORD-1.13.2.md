# Wonderland 1.13.2: the gate record

The DLL that ships: **sha256 18aa586ccc2bd7ea143b6043a5a04068712b2a7c1ad3115b433337ed26c20687**, built 2026-12-23. It is the file that was tested and the file that runs on the
owner's server: never rebuilt since (the publicizer's output differs from run to run, so a rebuild has another hash).
The package: `Wonderland-v1.13.2.zip`, sha256 11abfee3462a21cf048a7ae4fd85047672eabfb9a3758722f6a293f94772c00f, entries stamped 2026-12-24 03:04:16.

| Step | Result | Where it comes from |
|:--|:--|:--|
| 1 build, Release | PASS, 0 warnings, 0 errors | `spread-test-18aa586c.txt` |
| 2 reference check, dedicated server | PASS, 11,364 references, 56 Harmony targets | same |
| 2b offline checks | not applicable: the shared protocol and the translated messages did not change | the diff since v1.13.1 |
| 3 headless server, three stand-in players on slowed sockets | PASS, 17 of 17 | same |
| 3 whole mod package of a live server on a copy, this DLL | PASS: up in 34 s, 0 errors, 2 saves | reported by the server's own session, 2026-12-23 |
| 4, 4b, 9, 11 client, windows, mod-manager install, two players | not applicable: server only (the owner's exception) | |
| 5 design check | NOT ASSESSED: the claims of this version are covered by step 3, the older rows were not run again | |
| 5b server authority and sync | PASS: no RPC and no synced setting was added or changed; one description text | the diff since v1.13.1 |
| 7b manifest | PASS 5 of 5: 1.13.2 free on both stores, both dependencies current on both, link 200, icon 256 x 256, description re-read and still true | 2026-12-24 |
| 8 fold | PASS: 36 badges, store texts 3 of 3, PDB matches, the zip's DLL is the tested DLL | 2026-12-24 |
| 10 a world and config from 1.13.1 | PASS: the owner's live world came up on this DLL, 0 errors in the first 48 minutes, world saved | reported by the server's own session, 2026-12-24 |

**NOT ASSESSED:** the spread repairs and harvest with real players, in real rain, on a slow server. Nobody had been online on the live server since the update when this was released.
