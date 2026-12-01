param([Parameter(Mandatory=$true)][string]$Fixture,[Parameter(Mandatory=$true)][string]$Package)
$ErrorActionPreference='Stop'

$temp=Join-Path $Fixture 'guard-test'
[IO.Directory]::CreateDirectory($temp)|Out-Null
$env:TEMP=$temp; $env:TMP=$temp
$game=(Get-ChildItem -LiteralPath $Fixture -Directory | Where-Object {$_.Name -like 'Game With Spaces *'} | Select-Object -First 1).FullName
if(-not $game){throw 'Missing isolated fixture game.'}
function Hashes { return ((Get-FileHash (Join-Path $game 'data\MODELS.ARC')).Hash + (Get-FileHash (Join-Path $game 'data\DATASETS.ARC')).Hash) }
$before=Hashes
# Harmless, isolated process named Hulk: no game code or game resources.
$exe=Join-Path $temp 'Hulk.exe'
Add-Type -TypeDefinition 'public static class SleepingFixture { public static void Main() { System.Threading.Thread.Sleep(60000); } }' -OutputAssembly $exe -OutputType ConsoleApplication
$p=Start-Process -FilePath $exe -PassThru -WindowStyle Hidden
try {
    $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $package 'portable-patch.ps1') -Action install -GameDir $game 2>&1 | Out-String
    if($LASTEXITCODE -eq 0 -or $output -notmatch 'Hulk.exe is running') { throw "Live process guard failed: $output" }
    if((Hashes) -ne $before) { throw 'Live process refusal modified fixture archives.' }
    Write-Output 'PASS: active named test process refused; fixture archives unchanged.'
} finally {
    # Stop only the exact harmless process created by this test.
    if(-not $p.HasExited){$p.Kill();$p.WaitForExit()};$p.Dispose()
}
$locked=[IO.File]::Open((Join-Path $game 'data\DATASETS.ARC'),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
try {
    $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $package 'portable-patch.ps1') -Action install -GameDir $game 2>&1 | Out-String
    if($LASTEXITCODE -eq 0 -or $output -notmatch 'ERROR:') { throw "Exclusive lock guard failed: $output" }
    Write-Output 'PASS: archive lock conflict refused.'
} finally { $locked.Dispose() }
if((Hashes) -ne $before) { throw 'Lock refusal modified fixture archives.' }
Write-Output 'PASS: lock refusal left both fixture archives unchanged.'
