# server-smoke.ps1 [-Wait SEC] [-Afh DLL] : headless dedicated-server smoke for Wonderland on WINDOWS.
# Copied 2026-12-13 from AwayFromHome's tools/server-smoke.ps1 (itself DvergrAllies', itself BlightedHeart's) for 1.13.1; Wonderland had no
# server smoke in its repo (its earlier live tests are throwaway rigs under %USERPROFILE%\valheim-testbed and the Alice e2e rig).
#
# ALWAYS through the machine's gate:
#   powershell -NoProfile -ExecutionPolicy Bypass -File $env:USERPROFILE\valheim-testbed\heavy.ps1 6G wonderland-server <this file>
#
# Rides along: the WLStoreTest driver (tools\wl-storetest, build it after Wonderland): O1-O5 the width-safe container load, O6 the
# AliceLinkCraftCheated default (or, with -OldConfig, a 1.13.0 file keeping off).
# Boots a private copy of the dedicated server (%USERPROFILE%\valheim-testbed\autotest-wonderland\server-game) with BepInEx 5.4.2360 +
# Wonderland (bin\Release\net472), a fresh world, waits for it, lets it run 60 s, and stops it (a hidden Windows server cannot be sent
# Ctrl+C: it is killed; the shutdown save is not checked). -Afh adds an AwayFromHome.dll beside it (the Keeper Stone: the container
# registry must know AFH_KeeperStone once every mod has registered, logged either at the first discovery or by the late rebuild).
# -OldConfig seeds BepInEx\config\wubarrk.wonderland.cfg the way 1.13.0 saved it, with AliceLinkCraftCheated = false: 1.13.1 must keep
# that value (its new default is on) and refuse a cheated stack (WLStoreTest O6, and the file read back after the run).
# The registry (HKCU\Software\IronGate) is exported before and put back after.
# Exit 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2/3 could not run.
param([int]$Wait = 420, [string]$Afh = "", [switch]$OldConfig)
$ErrorActionPreference = 'Stop'
$Mod = (Resolve-Path "$PSScriptRoot\..").Path
$LT = (Resolve-Path "$Mod\..\..\libs-Tools").Path
$Steam = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server'
$Base = "$env:USERPROFILE\valheim-testbed\autotest-wonderland"
$Game = "$Base\server-game"
$Pack = "$Base\pack\BepInExPack_Valheim"
$Dll = "$Mod\bin\Release\net472\Wonderland.dll"
$Drv = "$Mod\tools\wl-storetest\bin\WLStoreTest.dll"   # the width-safe load checks O1-O5 (build it after Wonderland)
$Out = "$Base\server-" + (Get-Date -Format 'yyyyMMdd-HHmmss')
$Version = (Select-String "$Mod\Plugin.cs" -Pattern 'ModVersion = "([^"]+)"').Matches[0].Groups[1].Value

foreach ($f in @($Dll, "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip", "$Steam\valheim_server.exe")) { if (-not (Test-Path $f)) { Write-Output "smoke: missing $f"; exit 2 } }
if ($Afh -and -not (Test-Path $Afh)) { Write-Output "smoke: missing $Afh"; exit 2 }
$newer = @(Get-ChildItem $Mod -Include *.cs -Recurse -File | Where-Object { $_.FullName -notmatch '\\(bin|obj|tools)\\' -and $_.LastWriteTime -gt (Get-Item $Dll).LastWriteTime })
$newer += @(Get-ChildItem "$Mod\..\ALICE\Protocol" -Filter *.cs -File | Where-Object { $_.LastWriteTime -gt (Get-Item $Dll).LastWriteTime })
if ($newer.Count) { Write-Output "smoke: $($newer[0].Name) is newer than the DLL - rebuild first"; exit 2 }
if (-not (Test-Path $Drv)) { Write-Output "smoke: missing $Drv - build tools\wl-storetest first"; exit 2 }
if ((Get-Item $Dll).LastWriteTime -gt (Get-Item $Drv).LastWriteTime -or @(Get-ChildItem "$Mod\tools\wl-storetest\src" -Filter *.cs | Where-Object { $_.LastWriteTime -gt (Get-Item $Drv).LastWriteTime }).Count) { Write-Output 'smoke: the WLStoreTest driver is older than Wonderland or its source - rebuild the driver'; exit 2 }
if (@(Get-Process valheim_server -ErrorAction SilentlyContinue).Count -gt 0) { Write-Output 'smoke: a valheim_server is already running: not starting'; exit 3 }

New-Item -ItemType Directory -Force $Out, "$Out\saves" | Out-Null
# 2026-12-14: hard links to one shared read-only game copy (Autotester Standard 2.3, rule 2.2), not a full private copy
. (Join-Path $env:USERPROFILE "WubarrkCODING\ValheimMods\libs-Tools\rig\Sync-LinkedGame.ps1")
$sync = Sync-LinkedGame -Steam $Steam -Game $Game
if (-not $sync.Ok) { Write-Output "smoke: copying the server failed ($($sync.Error))"; exit 2 }
if (-not (Test-Path $Pack)) { Expand-Archive "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip" (Split-Path $Pack) -Force }
Copy-Item "$Pack\winhttp.dll", "$Pack\doorstop_config.ini" $Game -Force

$Prof = "$Out\profile"
foreach ($d in 'BepInEx\plugins\Wubarrk-Wonderland', 'BepInEx\plugins\WLStoreTest', 'BepInEx\patchers', 'BepInEx\config') { New-Item -ItemType Directory -Force "$Prof\$d" | Out-Null }
Copy-Item "$Pack\BepInEx\core" "$Prof\BepInEx\" -Recurse
Copy-Item "$Pack\BepInEx\config\BepInEx.cfg" "$Prof\BepInEx\config\"
Copy-Item $Dll, "$Mod\bin\Release\net472\Wonderland.pdb" "$Prof\BepInEx\plugins\Wubarrk-Wonderland\"
Copy-Item $Drv "$Prof\BepInEx\plugins\WLStoreTest\"
if ($Afh) { New-Item -ItemType Directory -Force "$Prof\BepInEx\plugins\Wubarrk-AwayFromHome" | Out-Null; Copy-Item $Afh "$Prof\BepInEx\plugins\Wubarrk-AwayFromHome\" }

$Cfg = "$Prof\BepInEx\config\wubarrk.wonderland.cfg"
if ($OldConfig) {
  $old = "## Settings file was created by plugin Wonderland v1.13.0`n## Plugin GUID: wubarrk.wonderland`n`n[20 - Alice Link]`n`n## Let crafting and building from chests use stacks the game has marked as cheated (1.13.0 text, abridged).`n# Setting type: Boolean`n# Default value: false`nAliceLinkCraftCheated = false`n"
  [IO.File]::WriteAllText($Cfg, $old, (New-Object System.Text.UTF8Encoding($false)))
}
$RegKey = 'HKCU\Software\IronGate'
cmd /c "reg export `"$RegKey`" `"$Out\registry-before.reg`" /y >nul 2>&1"
$used = @(Get-NetUDPEndpoint -ErrorAction SilentlyContinue | ForEach-Object LocalPort)
$Port = @(2584, 2586, 2588, 2590) | Where-Object { $used -notcontains $_ -and $used -notcontains ($_ + 1) } | Select-Object -First 1
if (-not $Port) { Write-Output 'smoke: ports 2584-2591 are all in use'; exit 3 }
"date $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); Wonderland $Version sha256 $((Get-FileHash $Dll).Hash.ToLower())$(if ($Afh) { "; AwayFromHome sha256 $((Get-FileHash $Afh).Hash.ToLower())" }); port $Port" | Tee-Object "$Out\run-info.txt"

$env:SteamAppId = '892970'
$env:WLST_OUT = "$Out\driver"
$env:WLST_EXPECT_CHEATED = if ($OldConfig) { "false" } else { "true" }
. "$PSScriptRoot\stop-game.ps1"   # Stop-RigGame: the run never returns while a game it started is alive (2026-12-13)
$p = $null; $left = -1
try {
$p = Start-Process -FilePath "$Game\valheim_server.exe" -WorkingDirectory $Game -PassThru -WindowStyle Hidden -ArgumentList @(
  '--doorstop-enabled', 'true', '--doorstop-target-assembly', "`"$Prof\BepInEx\core\BepInEx.Preloader.dll`"",
  '-nographics', '-batchmode', '-name', 'WonderlandSmoke', '-port', "$Port", '-world', 'WLDedi', '-password', 'wlsmoke1234',
  '-public', '0', '-savedir', "`"$Out\saves`"", '-logFile', "`"$Out\console.log`"")
Write-Output "smoke: server pid $($p.Id), port $Port, waiting up to ${Wait}s"
$ready = $false; $t0 = Get-Date
while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt $Wait) {
  Start-Sleep -Seconds 5
  if (Select-String -Path "$Out\console.log" -Pattern 'Game server connected|Done generating locations|Opened Steam server' -Quiet -ErrorAction SilentlyContinue) {
    $ready = $true; Write-Output "smoke: server up after ~$([int]((Get-Date) - $t0).TotalSeconds) s; letting it run 60 s and waiting for the driver"
    Start-Sleep -Seconds 60
    while (-not $p.HasExited -and -not (Test-Path "$Out\driver\done.txt") -and ((Get-Date) - $t0).TotalSeconds -lt ($Wait + 120)) { Start-Sleep -Seconds 5 }
    break
  }
}
$exitedEarly = $p.HasExited
}
finally {
  # stop the server, wait for it to exit (60 s), then kill and wait out anything left from THIS rig's own server copy ($Game); never any other Valheim
  $left = Stop-RigGame $p $Game
}
foreach ($v in 'SteamAppId', 'WLST_OUT', 'WLST_EXPECT_CHEATED') { Remove-Item "Env:\$v" -ErrorAction SilentlyContinue }
cmd /c "reg export `"$RegKey`" `"$Out\registry-after.reg`" /y >nul 2>&1"
$regDiff = @(Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-after.reg") | ForEach-Object { $_.InputObject })
$regKeys = @($regDiff | Where-Object { $_ -match '^"' } | ForEach-Object { ($_ -split '=')[0].Trim('"') } | Sort-Object -Unique)
$regForeign = @($regKeys | Where-Object { $_ -notmatch '^(unity\.player_session|unity_connect\.)' })
if ($regDiff.Count -gt 0) { cmd /c "reg delete `"$RegKey`" /f >nul 2>&1"; cmd /c "reg import `"$Out\registry-before.reg`" >nul 2>&1" }
cmd /c "reg export `"$RegKey`" `"$Out\registry-restored.reg`" /y >nul 2>&1"
$regRestored = -not (Compare-Object (Get-Content "$Out\registry-before.reg") (Get-Content "$Out\registry-restored.reg"))

$log = "$Prof\BepInEx\LogOutput.log"
$L = if (Test-Path $log) { Get-Content $log -Encoding utf8 } else { @() }
Write-Output '==== Wonderland lines (BepInEx log, first 40)'
$L | Where-Object { $_ -match '\[Wonderland\]' } | Select-Object -First 40
$allErrs = @($L | Where-Object { $_ -match '\[(Error|Fatal)|Exception|NullReference' })
$errs = @($allErrs | Where-Object { $_ -match 'Wonderland' })
Write-Output "==== $($allErrs.Count) error / exception line(s), $($errs.Count) naming Wonderland"
$allErrs | Group-Object | ForEach-Object { "  $($_.Count)x $($_.Name)" } | Select-Object -First 30

$started = @($L | Where-Object { $_ -match "Starting Wonderland v$([regex]::Escape($Version))" }).Count
$initOk = @($L | Where-Object { $_ -match 'Wonderland initialized successfully' }).Count
$subFails = @($L | Where-Object { $_ -match "Error initializing subsystem|Error in subsystem '" }).Count
$patchFails = @($L | Where-Object { $_ -match 'Failed to apply Harmony patch set' })
$registry = @($L | Where-Object { $_ -match '\[ContainerRegistry\] discovered \d+ container prefab types' }).Count
$late = @($L | Where-Object { $_ -match '\[ContainerRegistry\] rebuilt after other mods' })
$stoneLate = @($late | Where-Object { $_ -match 'AFH_KeeperStone' }).Count
$afhLoaded = @($L | Where-Object { $_ -match 'AwayFromHome v[\d.]+ loaded successfully' }).Count

$why = ''
if (-not (Test-Path $log)) { $why = 'no BepInEx log: BepInEx never started' }
elseif ($exitedEarly) { $why = 'the server exited by itself before it was stopped' }
elseif (-not $ready) { $why = "the world never came up within ${Wait}s" }
$checks = @(
  @("Wonderland $Version started on a dedicated server ($started) and initialized ($initOk)", ($started -eq 1 -and $initOk -eq 1)),
  @("every subsystem initialized and ran its world-ready step ($subFails error line(s))", ($subFails -eq 0)),
  @("every Harmony patch set applied ($($patchFails.Count) failed$(if ($patchFails.Count) { ': ' + (($patchFails | Select-Object -First 2) -join ' | ') }))", ($patchFails.Count -eq 0)),
  @("the container registry was built at world-ready ($registry line(s))", ($registry -ge 1)),
  @("0 error / exception lines naming Wonderland ($($errs.Count); $($allErrs.Count - $errs.Count) other)", ($errs.Count -eq 0)),
  @("registry $RegKey exactly as before ($(if ($regKeys.Count) { "the run wrote $($regKeys -join ', '); put back" } else { 'untouched' }))", $regRestored),
  @("registry: no player setting written ($(if ($regForeign.Count) { $regForeign -join ', ' } else { 'only Unity session bookkeeping' }))", ($regForeign.Count -eq 0))
)
$want = if ($OldConfig) { 'false' } else { 'true' }
$cfgLine = @(if (Test-Path $Cfg) { Get-Content $Cfg -Encoding utf8 | Where-Object { $_ -match '^AliceLinkCraftCheated\s*=' } })
$checks += , @("config file after the run: $(if ($cfgLine.Count) { $cfgLine[0].Trim() } else { 'no AliceLinkCraftCheated line' }) ($(if ($OldConfig) { 'a 1.13.0 file kept its saved value' } else { 'a fresh file got the 1.13.1 default' }))", ($cfgLine.Count -eq 1 -and $cfgLine[0] -match "=\s*$want\s*$"))
$checks += , @("no Valheim process from this rig's own game folder is left running when the run ends ($left left)", ($left -eq 0))
$na = @()
if ($Afh) {
  $checks += , @("AwayFromHome loaded beside it ($afhLoaded)", ($afhLoaded -ge 1))
  if ($late.Count -gt 0) { $checks += , @("the late rebuild found the Keeper Stone: $($late[0])", ($stoneLate -ge 1)) }
  else { $na += "no late rebuild was needed (AwayFromHome registered before Wonderland's discovery); the stone's presence is shown by the joint test" }
} else { $na += 'no -Afh: the Keeper Stone (late container registration) is not exercised by this run' }
$checks += , @("WLStoreTest driver finished ($(if (Test-Path "$Out\driver\done.txt") { (Get-Content "$Out\driver\done.txt" -Encoding utf8) -join '; ' } else { 'no done.txt' }))", (Test-Path "$Out\driver\done.txt"))
$rows = @(if (Test-Path "$Out\driver\results.tsv") { Get-Content "$Out\driver\results.tsv" -Encoding utf8 | Select-Object -Skip 1 | Where-Object { $_ } })
$nf = 0; $nna = 0
foreach ($c in $checks) { if (-not $c[1]) { $nf++ }; Write-Output ("{0}  {1}" -f $(if ($c[1]) { 'PASS' } else { 'FAIL' }), $c[0]) }
foreach ($r in $rows) { $f = $r -split "`t"; if ($f[0] -eq 'FAIL') { $nf++ } elseif ($f[0] -ne 'PASS') { $nna++ }; Write-Output ("{0}  {1} {2} :: {3}" -f $(if ($f[0] -eq 'NA') { 'NOT ASSESSED' } else { $f[0] }), $f[1], $f[2], $f[3]) }
if (-not $why -and $nna -gt 0) { $why = "$nna driver check(s) not assessed" }
if (-not $why -and $rows.Count -lt 6) { $why = "the driver reported $($rows.Count) of 6 checks" }
foreach ($x in $na) { Write-Output "NOTE  $x" }
$n = $checks.Count + $rows.Count
$v = if ($nf -gt 0) { 'FAIL' } elseif ($why) { 'NOT ASSESSED' } else { 'PASS' }
Write-Output "==== VERDICT: $v  ($nf failed, $nna not assessed of $n checks; ready=$ready)"
if ($why) { Write-Output "     not assessed because: $why" }
Write-Output '     note: the shutdown save is not checked on Windows (the hidden server is killed); no client joined (Alice and crafting are the Alice e2e rig''s)'
Write-Output "all output: $Out"
exit $(switch ($v) { 'PASS' { 0 } 'FAIL' { 1 } default { 4 } })
