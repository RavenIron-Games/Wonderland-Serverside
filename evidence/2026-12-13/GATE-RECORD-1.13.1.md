# Wonderland 1.13.1: the gate record (Order of Ops v1 steps 1-12), ships with Alice 0.15.1

## THE RELEASE: the gate on DLL 8bcf05b9, 2026-12-13

The DLL that ships: **sha256 8bcf05b9ee3f9377738cd3fd594ce91796c834c84afd224c688bb471f9facffb**. It was first staged by chain 20261213-100730 (about 10:08,
from a working copy that already held the edits committed at 10:37 in `9a50f84` and `69e52e7`) and did not change again: the chains of 13:06 and 14:29
rebuilt it to the same hash (on `176ae4a` and `f00a991`), and every Alice run below names it in its `dll.sha256`. Evidence: `evidence/2026-12-13/8bcf05b9/` (copies with the home path written as `%USERPROFILE%`; the originals'
sha256 values are in `DESIGN-CHECK.tsv`'s header). Line endings: 1.13.1's DLL rebuilds byte for byte from the working copy it was built in; from a
fresh clone it differs in identity bytes only (line endings), not in code; to be pinned in the next release.

| Step | Verdict line | Where it comes from |
|:--|:--|:--|
| 1 build, Release | PASS (exit 0), 0 Warning(s), 0 Error(s) | chain-20261213-142934 |
| 2 reference check, dedicated server | PASS (exit 0), RESULT: OK | chain-20261213-142934 |
| 3 offline: Alice's LinkTests (the shared protocol) | PASS (exit 0), OK - 460 checks passed | chain-20261213-142934 |
| 4 stage the DLL and PDB | PASS, DLL sha256 8bcf05b9...facffb | chain-20261213-142934 |
| 5 build the WLStoreTest driver | PASS (exit 0), 0 Warning(s), 0 Error(s) | chain-20261213-142934 |
| 6 server smoke | `VERDICT: PASS (0 failed, 0 not assessed of 18 checks; ready=True)`, with "no Valheim process from this rig's own game folder is left running when the run ends (0 left)" | chain-20261213-142934 |
| 6 server smoke, a 1.13.0 config (AliceLinkCraftCheated = false kept) | `VERDICT: PASS (0 failed, 0 not assessed of 16 checks; ready=True)`, 0 left | chain-20261213-142934 |
| 7 joint test with Away from Home | its smoke used Away from Home ec3eb8f1 only as a fixture for the late-registry check; the pairing evidence for 1.13.1 is the Wonderland joint on the Away from Home DLL that ships (W5's record). Alice's Keeper Stone craft phase ran this DLL with Away from Home 8066ca36: `PASS 51 of 51` | run 20261213-161339 |
| 7 joint test with Alice | Alice's live test against this DLL: see Alice's GATE-RECORD-0.15.1 (the phases on Alice 72a2ad72; the headless test carried from Alice 854957aa with this same Wonderland) | Alice runs 20261213-124317 ... -180311 |
| 8 client autotest | not applicable: server only | |
| 9 two-player test | see "Step 9" below | |
| 10 pictures | waived: server only (README v4.1.2 rule 5) | |
| 11 design check | `16 claims - 14 pass, 0 broken, 0 missing, 2 not assessed` (exit 0) | `DESIGN-CHECK.tsv`, fed the stripped copies beside each run |
| 12 fold, then the hash and stamp checks | fold exit 0; `PASS the zip's DLL is the staged and tested DLL` (8bcf05b9); `PASS the zip's entries all carry its build time` | chain-20261213-142934 |
| 12u upgrade case (on the zip) | the chain's 12u failed on a rig fault (`upgrade-case.ps1` read BepInEx's log before it existed; fixed `fb0300a`), then rerun once on the same zip: `VERDICT: PASS (0 failed of 13 checks)` | upgrade-20261213-145333 |

- **The chain's closing line:** `==== CHAIN: FAIL at step 12u upgrade case: 1.13.0 -> 1.13.1, BepInEx's cache kept (11 step result(s) reported; 4 NOT
  ASSESSED: …)`. The one FAIL is the rig fault above; the case passed when rerun alone on the same zip, not refolded.

### The package that ships (the zip that was tested; never refold it)

- `HexiumDist/Wonderland-v1.13.1.zip`, 492,108 bytes, sha256 **4529805a91b5814d865e5dd6c55eccb0f770f50107de1cf6060b760a3ebeec4f**.
- Every entry stamped 2026-12-13 14:45:54, local time (the owner's "The build time"). The DLL inside: 8bcf05b9...facffb, the staged DLL.

### The upgrade case on that zip

`VERDICT: PASS (0 failed of 13 checks)`, run `upgrade-20261213-145333`, 1.13.0 from `HexiumDist/Wonderland-v1.13.0.zip` (sha256 f871dd5e…, its
entries stamped 1980-01-01; not checked against the published copy):
- control, second start: `PASS the 1980-stamped update loads under the OLD cached metadata, the fault the case must be able to see (Loading [Wonderland 1.13.0])`
- real, the update in place: `PASS DLL sha256 8bcf05b9ee3f = the zip's, write time 2026-12-13 19:45:54 UTC (old 1980-01-01 05:00:00 UTC; zip entry 2026-12-13 14:45:54)`
- real, second start: `PASS BepInEx reports the new version (Loading [Wonderland 1.13.1])`
- Every start: 0 left; the registry exactly as before. A dedicated server keeps the same plugin cache as a client (BepInEx 5.4.2360,
  `TypeLoader.cs:87`, `Chainloader.cs:328`).

### Step 9

Met by Alice's live test, phase T (run 20261213-174505, on this DLL), for the server deciding against another party's property; plus the three role
runs on this DLL (20261213-152650 vanilla view, 20261213-153225 client crash, 20261213-154600 server crash and restart: the escrow journal handed back
2 of 2 straight into the chest), for the vanilla client's view and state across a crash. Verdicts recomputed offline by the corrected runner from the
runs' own files; the runs were not repeated. NOT ASSESSED by the standard's own limits: two real clients at once, a second player's own input, a
second person's judgement.

### NOT ASSESSED

- C2, a serving dropped by the Keeper Stone stays on the ground: Away from Home's joint test (W5's).
- S4, ServerSync: a server-only mod; every setting is the server's own file (ServerSync linked from libs-Tools for the version handshake).
- Two real clients at once, a second player's own input, a second person's judgement (the standard's limits).
- The owner's own server config: whether MaxAllowedTier is pinned below BlackForest with ItemIntegritySweepCorrect on (which would delete, not refuse,
  thistle in chests; neither is a default). Not read.
