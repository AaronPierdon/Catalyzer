# Builds Atlas (Release) and installs it to %LOCALAPPDATA%\Programs\Atlas with its bundled plugins, on top
# of whatever is there (settings, links and notes backups stay). Atlas's UPDATE chip runs this hidden.
# Order matters: build first (a failed build leaves the running copy alone), then close, copy, start.
# Usage: tools\install.ps1 [-NoStart] [-Log <file>]
param([switch]$NoStart, [string]$Log)
$ErrorActionPreference = 'Stop'
if ($Log) { try { Start-Transcript -Path $Log -Force | Out-Null } catch { } }
$root = Split-Path $PSScriptRoot -Parent
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Atlas'
$stage = Join-Path $root '_devSpace\publish'
$closed = $false
$old = $null
# a file can stay busy for a moment after its owner exits (antivirus, an Explorer window reading sizes): retry ~15 s
function Retry([scriptblock]$what, [string]$label) {
    for ($i = 0; ; $i++) {
        try { & $what; return }
        catch { if ($i -ge 30) { throw "$label ($_)" }; Start-Sleep -Milliseconds 500 }
    }
}
try {
# 1. build (Atlas keeps running meanwhile); the staging folder can stay locked for a moment: retry, then use a fresh one
for ($i = 0; $i -lt 10 -and (Test-Path $stage); $i++) {
    try { Remove-Item $stage -Recurse -Force -ErrorAction Stop } catch { Start-Sleep -Milliseconds 500 }
}
if (Test-Path $stage) { $stage = Join-Path $root ('_devSpace\publish-' + (Get-Date -Format 'HHmmss')); Write-Host "publish was locked: staging in $stage" }
dotnet publish "$root\src\Atlas\Atlas.csproj" -c Release -o "$stage\app" --nologo -v q
if ($LASTEXITCODE) { throw "Atlas build failed" }
# every plugin under plugins\* -> plugins\<Name without the Atlas. prefix>
foreach ($proj in Get-ChildItem "$root\plugins" -Recurse -Filter *.csproj) {
    $name = $proj.BaseName -replace '^Atlas\.', ''
    dotnet publish $proj.FullName -c Release -o "$stage\app\plugins\$name" --nologo -v q
    if ($LASTEXITCODE) { Write-Warning "plugin $name failed to build - skipped"; Remove-Item "$stage\app\plugins\$name" -Recurse -Force -ErrorAction SilentlyContinue }
    else { Remove-Item "$stage\app\plugins\$name\Atlas.Sdk.*" -ErrorAction SilentlyContinue }   # the host's Sdk is the only Sdk
}

# 2. close the running copy (and wait until it has really let go of its files)
# the Atlas agent (Atlas.exe --agent, 2.17) first: asked to stop, it finishes what it's doing (up to ~30 s), then exits
# (2.20: the app was called Catalyzer before; its agent and window are stopped the same way, then retired below)
$agentWas = $false
foreach ($n in 'Atlas', 'Catalyzer') {
    $was = $false
    try { $ev = [System.Threading.EventWaitHandle]::OpenExisting("Local\$n.AgentStop"); $was = $true; $agentWas = $true; [void]$ev.Set(); $ev.Dispose() } catch { }
    if ($was) {
        for ($i = 0; $i -lt 60; $i++) {
            $m = $null
            if (-not [System.Threading.Mutex]::TryOpenExisting("Local\$n.Agent", [ref]$m)) { break }
            $m.Dispose(); Start-Sleep -Milliseconds 500
        }
    }
}
$procs = 'Atlas', 'Catalyzer'
Get-Process $procs -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null }
Start-Sleep -Milliseconds 800
Get-Process $procs -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process $procs -ErrorAction SilentlyContinue | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
for ($i = 0; $i -lt 30 -and (Get-Process $procs -ErrorAction SilentlyContinue); $i++) { Get-Process $procs -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 500 }
$closed = $true

# 3. install on top
New-Item $dest -ItemType Directory -Force | Out-Null
# bundled plugins are replaced whole (yours live in %APPDATA%). Moved aside in one step, never deleted file by file:
# a failure leaves the old set whole, and the catch below puts it back.
Get-ChildItem $dest -Directory -Filter 'plugins.old-*' -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
if (Test-Path "$dest\plugins") {
    $old = "$dest\plugins.old-" + (Get-Date -Format 'yyyyMMddHHmmss')
    Retry { Rename-Item "$dest\plugins" (Split-Path $old -Leaf) -ErrorAction Stop } 'the old plugins are still in use'
}
Retry { Copy-Item "$stage\app\*" $dest -Recurse -Force -ErrorAction Stop } 'copying the new version'
if ($old) { Remove-Item $old -Recurse -Force -ErrorAction SilentlyContinue }   # whatever is still busy goes next time
# the principles travel with the app: NEW PROJECT builds new repos from principles\templates
Retry { if (Test-Path "$dest\principles") { Remove-Item "$dest\principles" -Recurse -Force -ErrorAction Stop }; Copy-Item "$root\principles" "$dest\principles" -Recurse -Force -ErrorAction Stop } 'copying the principles'
Copy-Item "$root\tools\uninstall.ps1" "$dest\uninstall.ps1" -Force

$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Atlas.lnk'
$sh = New-Object -ComObject WScript.Shell
$s = $sh.CreateShortcut($lnk); $s.TargetPath = "$dest\Atlas.exe"; $s.WorkingDirectory = $dest; $s.IconLocation = "$dest\Atlas.exe,0"; $s.Description = 'Project command center'; $s.Save()

$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
# 2.20: retire the copy from when the app was called Catalyzer. Its start-at-sign-in entries carry over to Atlas;
# its program folder, shortcut and Apps entry go. Settings and data move on first start (App.cs: Legacy.Migrate).
if (Get-ItemProperty $run -Name 'Catalyzer' -ErrorAction SilentlyContinue) { Set-ItemProperty $run -Name 'Atlas' -Value "`"$dest\Atlas.exe`" --autostart"; Remove-ItemProperty $run -Name 'Catalyzer' -ErrorAction SilentlyContinue }
if (Get-ItemProperty $run -Name 'Catalyzer.Agent' -ErrorAction SilentlyContinue) { Set-ItemProperty $run -Name 'Atlas.Agent' -Value "`"$dest\Atlas.exe`" --agent"; Remove-ItemProperty $run -Name 'Catalyzer.Agent' -ErrorAction SilentlyContinue }
$oldApp = Join-Path $env:LOCALAPPDATA 'Programs\Catalyzer'
if (Test-Path $oldApp) { Remove-Item $oldApp -Recurse -Force -ErrorAction SilentlyContinue; Write-Host "retired the old Catalyzer copy" }
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Catalyzer.lnk') -ErrorAction SilentlyContinue
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Catalyzer' -Recurse -ErrorAction SilentlyContinue

# keep the Run key pointing at this copy if you turned "Run at Windows start" on
if (Get-ItemProperty $run -Name Atlas -ErrorAction SilentlyContinue) { Set-ItemProperty $run -Name Atlas -Value "`"$dest\Atlas.exe`" --autostart" }

# Settings → Apps → Installed apps (per user, no admin): name, version, publisher, icon, Uninstall
$ver = (Get-Item "$dest\Atlas.exe").VersionInfo.ProductVersion -replace '\+.*', ''
$un = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Atlas'
New-Item $un -Force | Out-Null
$size = [int]((Get-ChildItem $dest -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
@{ DisplayName = 'Atlas'; DisplayVersion = "$ver"; Publisher = 'Aaron Pierdon'; InstallLocation = $dest; DisplayIcon = "$dest\Atlas.exe,0"
   UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$dest\uninstall.ps1`""; NoModify = 1; NoRepair = 1; EstimatedSize = $size }.GetEnumerator() |
   ForEach-Object { Set-ItemProperty $un -Name $_.Key -Value $_.Value }

# the agent: its Run key points at this copy; it starts again if it was running or is meant to start at sign-in
$agentAtSignIn = [bool](Get-ItemProperty $run -Name 'Atlas.Agent' -ErrorAction SilentlyContinue)
if ($agentAtSignIn) { Set-ItemProperty $run -Name 'Atlas.Agent' -Value "`"$dest\Atlas.exe`" --agent" }

Write-Host "Atlas $ver installed to $dest"
if (-not $NoStart) { Start-Process "$dest\Atlas.exe" }
if (-not $NoStart -and ($agentWas -or $agentAtSignIn)) { Start-Process "$dest\Atlas.exe" -ArgumentList '--agent' -WindowStyle Hidden }
}
catch {
    Write-Host "INSTALL FAILED: $_"
    # the old plugins were moved aside and the new ones didn't land: put the old ones back
    if ($old -and (Test-Path $old) -and -not (Test-Path "$dest\plugins\Link")) {
        try { if (Test-Path "$dest\plugins") { Remove-Item "$dest\plugins" -Recurse -Force }; Rename-Item $old 'plugins' } catch { Write-Host "couldn't restore the old plugins: $_" }
    }
    # never leave Aaron without Atlas: if we closed it, start whatever copy is there
    if ($closed -and -not $NoStart -and (Test-Path "$dest\Atlas.exe") -and -not (Get-Process Atlas -ErrorAction SilentlyContinue)) { Start-Process "$dest\Atlas.exe" }
    elseif ($closed -and -not $NoStart -and -not (Test-Path "$dest\Atlas.exe") -and (Test-Path "$env:LOCALAPPDATA\Programs\Catalyzer\Catalyzer.exe")) { Start-Process "$env:LOCALAPPDATA\Programs\Catalyzer\Catalyzer.exe" }   # the first Atlas install failed: the old copy again
    if ($Log) { try { Stop-Transcript | Out-Null } catch { } }
    exit 1
}
if ($Log) { try { Stop-Transcript | Out-Null } catch { } }
