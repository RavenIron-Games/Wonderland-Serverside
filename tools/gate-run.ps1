# gate-run.ps1 [-AfhDll PATH] [-AfhRepo PATH] [-Fold] [-Upgrade] [-Dry] : Wonderland's test chain, in the order of Order of Ops v1
# (libs-Tools\ORDER-OF-OPS-v1.md). New in 1.13.1 (until then Wonderland had no chain script and no server smoke in its repo: gaps under
# hard rule 1). Copied from AwayFromHome's tools\gate-run.ps1 (itself Fatty's): its Step function, hash line and bookkeeping.
#
# ONE GATE JOB PER STEP: started plainly, each step is its own heavy.ps1 call, the chain stops at the first step that does not pass, and
# the verdict is the worst step: FAIL over NOT ASSESSED over PASS. A step the chain did not run is NOT ASSESSED, by name.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\gate-run.ps1 -AfhDll <AwayFromHome 1.0.19 dll> -AfhRepo <AwayFromHome folder>
#   ... -Fold   adds step 12 (fold the zip, then the zip's DLL must be the staged one)     ... -Dry   prints the plan, runs nothing
#   ... -Upgrade  with -Fold, adds step 12u: the upgrade case (tools\upgrade-case.ps1, 6G; the coordinator's addition of 2026-12-13)
#
# Steps:  1 build, warnings as errors (4G)   2 reference check, dedicated server (4G): a server-only mod
#   3 offline: Alice's tests\LinkTests (4G): the link protocol and the shared stack rule compile into both halves
#   4 stage (PostBuild copies bin -> HexiumDist\plugins; hashes compared)   5 build tools\wl-storetest (the width-safe load checks, 4G)
#   6 server smoke with the WLStoreTest driver, O1-O5 (6G; with -AfhDll the Keeper Stone rides along)
#   7 joint tests (6G): Away from Home's tools\afh-storetest\run-wonderland-joint.ps1 (needs -AfhRepo); with Alice: Alice's live test,
#     which takes a client: run it from Alice's tools\gate-run.ps1 -WithScreen -WonderlandDll <this build>
#   8 client autotest: not applicable (no client part)   9 two-player: no rig   10 pictures: waived (server-only, README v4.1.2 rule 5)
#   11 design check (DESIGN-CHECK.tsv)   12 fold + the zip's DLL hash check (4G)
param([string]$AfhDll = "", [string]$AfhRepo = "", [switch]$Fold, [switch]$Upgrade, [switch]$Dry)
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$LT = (Resolve-Path "$Mod\..\..\libs-Tools").Path
$Alice = (Resolve-Path "$Mod\..\ALICE").Path
$Dll = "$Mod\bin\Release\net472\Wonderland.dll"
$Staged = "$Mod\HexiumDist\plugins\Wonderland.dll"
$Version = (Select-String "$Mod\Plugin.cs" -Pattern 'ModVersion = "([^"]+)"').Matches[0].Groups[1].Value
$Ev = "$env:USERPROFILE\valheim-testbed\autotest-wonderland\chains\chain-" + (Get-Date -Format yyyyMMdd-HHmmss)
$ErrorActionPreference = "Stop"
$Gate = "$env:USERPROFILE\valheim-testbed\heavy.ps1"
$PS = "powershell"; $PSArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File")

$script:ran = @(); $script:worst = "PASS"; $script:notRun = @()
function Rank($v) { switch ($v) { "FAIL" { 3 } "NOT ASSESSED" { 2 } default { 1 } } }
function Note($n, $what, $verdict, $detail) {
    $script:ran += "step $n $what : $verdict $detail"
    Write-Output ("[chain] step {0,-2} {1,-46} {2}  {3}" -f $n, $what, $verdict, $detail)
    if ((Rank $verdict) -gt (Rank $script:worst)) { $script:worst = $verdict }
}
function Finish($why) {
    if ($script:worst -eq "PASS" -and $script:notRun.Count -gt 0) { $script:worst = "NOT ASSESSED" }
    $sha = if (Test-Path $Staged) { (Get-FileHash $Staged).Hash.ToLower() } else { "none staged" }
    $line = "==== CHAIN: $($script:worst) at $why ($($script:ran.Count) step result(s) reported; $($script:notRun.Count) NOT ASSESSED: $($script:notRun -join '; ')); staged DLL sha256 $sha"
    Write-Output $line
    New-Item -ItemType Directory -Force $Ev | Out-Null
    [IO.File]::WriteAllText("$Ev\chain.txt", (($script:ran + $line) -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
    Write-Output "evidence: $Ev\chain.txt"
    exit $(switch ($script:worst) { "PASS" { 0 } "FAIL" { 1 } default { 4 } })
}
# One step through the memory gate. $ok = the exit codes that are a PASS; 4 (the rigs' NOT ASSESSED) stops the chain too.
function Step($n, $what, $cap, $label, [string[]]$cmd, [int[]]$ok = @(0)) {
    if ($Dry) { Write-Output "[plan] step $n $what : heavy.ps1 $cap $label $($cmd -join ' ')"; return }
    # Native tools write notes to stderr (the README forge does); under ErrorActionPreference Stop, Windows PowerShell 5.1 turns such a
    # line into a terminating error through 2>&1 and kills the chain - and, through the gate's job object, the step with it (2026-12-13).
    $eap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $out = & $PS @PSArgs $Gate $cap $label @cmd 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -notmatch 'heavy\.ps1: waiting' }
    $code = $LASTEXITCODE
    $ErrorActionPreference = $eap
    New-Item -ItemType Directory -Force $Ev | Out-Null
    $out | ForEach-Object { "$_" } | Add-Content "$Ev\step-$n-$label.log" -Encoding utf8
    $tail = ($out | Where-Object { "$_" -match 'VERDICT|RESULT|failed of|checks passed|Error\(s\)|Warning\(s\)' } | Select-Object -Last 2 | ForEach-Object { "$_".Trim() }) -join " | "
    if (-not $tail) { $tail = ($out | Select-Object -Last 2 | ForEach-Object { "$_".Trim() }) -join " | " }
    $verdict = if ($ok -contains $code) { "PASS" } elseif ($code -eq 4) { "NOT ASSESSED" } else { "FAIL" }
    Note $n $what $verdict "(exit $code) $tail"
    if ($verdict -ne "PASS") { Finish "step $n $what" }
}
function ZipDllHash($zip, $entry) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip); $s = $z.GetEntry($entry).Open(); $ms = New-Object IO.MemoryStream; $s.CopyTo($ms); $s.Dispose(); $z.Dispose()
    return [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($ms.ToArray())).Replace("-", "")
}
# the zip's entry stamps (owner, 2026-12-13: "The build time"): one time for every entry, never the old fixed 1980-01-01
function ZipStamps($zip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try { return @($z.Entries | ForEach-Object { $_.LastWriteTime.DateTime.ToString('yyyy-MM-dd HH:mm:ss') } | Sort-Object -Unique) } finally { $z.Dispose() }
}

Set-Location $Mod
Write-Output "[chain] Wonderland $($Version): Away from Home $(if ($AfhDll) { $AfhDll } else { 'not given' }), fold $(if ($Fold) { 'ON' } else { 'off' }); evidence $Ev"

Step 1 "build, Release" "4G" "wonderland-build" @("dotnet", "build", "Wonderland.csproj", "-c", "Release", "-nologo", "-v", "q", "-warnaserror")
Step 2 "reference check, dedicated server" "4G" "wonderland-refcheck" @("dotnet", "run", "--project", "$LT\refcheck", "-c", "Release", "--", $Dll, "--refs", "$LT\1.0\server", "--refs", $LT)
Step 3 "offline: Alice's tests\LinkTests (shared protocol)" "4G" "wonderland-linktests" @("dotnet", "run", "--project", "$Alice\tests\LinkTests", "-c", "Release")

if ($Dry) { Write-Output "[plan] step 4 compare bin and HexiumDist\plugins (PostBuild copies them; no gate job)" }
else {
    $a = (Get-FileHash $Dll).Hash; $b = if (Test-Path $Staged) { (Get-FileHash $Staged).Hash } else { "none" }
    Note 4 "stage the DLL and PDB" $(if ($a -eq $b) { "PASS" } else { "FAIL" }) "DLL sha256 $($a.ToLower()) (staged $($b.Substring(0, [Math]::Min(12, $b.Length)).ToLower()))"
    if ($a -ne $b) { Finish "step 4 stage" }
}
Step 5 "build the WLStoreTest driver (against the built DLL)" "4G" "wonderland-driver-build" @("dotnet", "build", "tools\wl-storetest\WLStoreTest.csproj", "-c", "Release", "-nologo", "-v", "q")
$smoke = @($PS) + $PSArgs + @("tools\server-smoke.ps1")
if ($AfhDll) { $smoke += @("-Afh", $AfhDll) }
Step 6 "server smoke" "6G" "wonderland-server" $smoke
Step 6 "server smoke, a 1.13.0 config (AliceLinkCraftCheated = false kept)" "6G" "wonderland-server-oldcfg" (@($PS) + $PSArgs + @("tools\server-smoke.ps1", "-OldConfig"))
if ($AfhRepo) { Step 7 "joint test: Away from Home (the Keeper Stone)" "6G" "wonderland-afh-joint" (@($PS) + $PSArgs + @("$AfhRepo\tools\afh-storetest\run-wonderland-joint.ps1", "-WonderlandDll", $Staged)) }
else { $script:notRun += "step 7 joint test with Away from Home (needs -AfhRepo)" }
$script:notRun += "step 7 joint test with Alice (Alice's live test takes a client: Alice's tools\gate-run.ps1 -WithScreen, on the owner's go)"
$script:notRun += "step 9 two-player test (no rig)"
$script:notRun += "step 11 design check (DESIGN-CHECK.tsv: python -I %USERPROFILE%\.claude\skills\design-check\scripts\design_check.py --project .)"

if ($Fold) {
    Step 12 "fold: README, CHANGELOG, zip" "4G" "wonderland-fold" @("python", "-X", "utf8", "-I", "tools\fold.py")
    if (-not $Dry) {
        $zh = ZipDllHash "$Mod\HexiumDist\Wonderland-v$Version.zip" "plugins/Wonderland.dll"
        $same = $zh -eq (Get-FileHash $Staged).Hash
        Note 12 "the zip's DLL is the staged and tested DLL" $(if ($same) { "PASS" } else { "FAIL" }) "zip $($zh.Substring(0,12).ToLower()), staged $((Get-FileHash $Staged).Hash.Substring(0,12).ToLower())"
        if (-not $same) { Finish "step 12 hash check" }
        $zipPath = "$Mod\HexiumDist\Wonderland-v$Version.zip"
        $st = ZipStamps $zipPath
        $stampOk = ($st.Count -eq 1) -and ($st[0] -notlike '1980-*')
        Note 12 "the zip's entries all carry its build time" $(if ($stampOk) { "PASS" } else { "FAIL" }) "zip sha256 $((Get-FileHash $zipPath).Hash.ToLower()), stamped $($st -join ', ')"
        if (-not $stampOk) { Finish "step 12 stamp check" }
    }
} else { $script:notRun += "step 12 fold and the hash check (needs -Fold)" }
# the upgrade case (the coordinator's addition of 2026-12-13, not a studio standard): 1.13.0 installed and started, the folded zip extracted over
# it keeping its times and BepInEx's cache, started again: BepInEx must report the new version (tools\upgrade-case.ps1)
if ($Upgrade -and $Fold) {
    Step "12u" "upgrade case: 1.13.0 -> $Version, BepInEx's cache kept" "6G" "wonderland-upgrade" (@($PS) + $PSArgs + @("tools\upgrade-case.ps1", "-Name", "Wonderland", "-Folder", "Wubarrk-Wonderland",
        "-OldVersion", "1.13.0", "-NewVersion", $Version, "-NewZip", "$Mod\HexiumDist\Wonderland-v$Version.zip", "-OldZip", "$Mod\HexiumDist\Wonderland-v1.13.0.zip",
        "-Base", "$env:USERPROFILE\valheim-testbed\autotest-wonderland", "-Game", "$env:USERPROFILE\valheim-testbed\autotest-wonderland\server-game"))
} elseif ($Upgrade) { $script:notRun += "step 12u upgrade case (needs -Fold: it installs the zip this chain folded)" }
else { $script:notRun += "step 12u upgrade case (needs -Upgrade)" }
if ($Dry) { exit 0 }
Finish "the end"
