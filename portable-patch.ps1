param(
    [ValidateSet('menu','status','install','restore')][string]$Action = 'menu',
    [string]$GameDir = ''
)
$ErrorActionPreference = 'Stop'
try {
    if (-not [Environment]::Is64BitProcess) { throw 'Please run with 64-bit Windows PowerShell.' }
    # Keep compilation scratch files beside the extracted patch, not in the user profile.
    $runtime = Join-Path $PSScriptRoot '.runtime'
    [IO.Directory]::CreateDirectory($runtime) | Out-Null
    $env:TEMP = $runtime
    $env:TMP = $runtime
    if (-not ('HeelPatch' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'PortablePatch.cs') }
    $definition = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'patch-data.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $models = New-Object 'System.Collections.Generic.List[HeelModel]'
    foreach ($row in $definition.models) {
        $model = New-Object HeelModel
        $model.Name = $row.name
        $model.Id = [Convert]::ToUInt32($row.id,16)
        $model.OriginalHash = $row.originalSha256
        $model.FixedHash = $row.fixedSha256
        $edits = New-Object 'System.Collections.Generic.List[HeelEdit]'
        foreach ($item in $row.edits) {
            $edit = New-Object HeelEdit
            $edit.Offset = $item.offset
            $edit.Before = [Convert]::FromBase64String($item.before)
            $edit.After = [Convert]::FromBase64String($item.after)
            $edits.Add($edit)
        }
        $model.Edits = $edits.ToArray()
        $models.Add($model)
    }
    if (-not $GameDir) {
        if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'Hulk.exe')) { $GameDir = $PSScriptRoot }
        else { $GameDir = (Read-Host 'Enter game folder (the folder containing Hulk.exe)').Trim().Trim('"') }
    }
    if ($Action -eq 'menu') {
        Write-Host 'Hulk 2008 - Left heel model repair 1.0.1'
        Write-Host '1. Install repair'
        Write-Host '2. Check current status (read-only)'
        Write-Host '3. Restore original model weights'
        Write-Host '0. Exit'
        switch (Read-Host 'Choose') {
            '1' { $Action = 'install' }
            '2' { $Action = 'status' }
            '3' { $Action = 'restore' }
            default { exit 0 }
        }
        if ($Action -ne 'status') {
            Write-Host 'Close Hulk.exe. Full archive backups will be saved inside the game folder.'
            if ((Read-Host 'Type YES to continue') -cne 'YES') { Write-Host 'Cancelled.'; exit 0 }
        }
    }
    [HeelPatch]::Run($Action,$GameDir,$models.ToArray()) | Write-Host
    exit 0
} catch {
    Write-Host ('ERROR: ' + $_.Exception.ToString()) -ForegroundColor Red
    exit 1
}
