$ErrorActionPreference = 'Stop'
$engine = Join-Path $PSScriptRoot '..\dist\app\engine\LogixToolbox.Engine.exe'
if (-not (Test-Path $engine)) { throw 'Published engine not found.' }
$root = Join-Path $env:TEMP ("LogixToolbox-OrganizerSmoke-" + [guid]::NewGuid().ToString('N'))
try {
    $source = Join-Path $root 'source'
    $destination = Join-Path $root 'destination'
    $archivePath = Join-Path $root 'backups.zip'
    New-Item -Path $source, $destination -ItemType Directory -Force | Out-Null
    New-Item -Path (Join-Path $source 'nested') -ItemType Directory -Force | Out-Null
    $l5x = Join-Path $source 'nested\LineA_2025-01-12.L5X'
    '<RSLogix5000Content TargetType="Controller" TargetName="PLC_Line_A" SoftwareRevision="30.00" />' |
        Set-Content -LiteralPath $l5x -Encoding utf8
    $acd = Join-Path $source 'Backup.ACD'
    [IO.File]::WriteAllBytes($acd, [byte[]](1,2,3,4,5))
    $sourceHash = (Get-FileHash -LiteralPath $acd -Algorithm SHA256).Hash
    & $engine organize-preview $source $destination 'Garden City'
    if ($LASTEXITCODE -ne 0) { throw 'Organizer folder preview failed.' }
    $unknown = Join-Path $destination 'Garden City\Unknown'
    if (Test-Path $unknown) { throw 'Preview copied PLC files unexpectedly.' }
    $reportDir = Join-Path $destination 'Garden City\_Reports'
    if (-not (Get-ChildItem $reportDir -Filter 'Inventory_*.csv')) { throw 'Inventory CSV not generated.' }
    $csv = Import-Csv (Get-ChildItem $reportDir -Filter 'Inventory_*.csv' | Select-Object -First 1).FullName
    if ($csv.Count -ne 2) { throw "Expected two PLC inventory entries, got $($csv.Count)." }
    if (($csv | Where-Object PLC -eq 'PLC_Line_A').Count -ne 1) { throw 'L5X TargetName not recognized.' }
    if (($csv | Where-Object PLC -eq 'Unknown').Count -ne 1) { throw 'Unknown ACD not grouped safely.' }
    & $engine organize-copy $source $destination 'Garden City'
    if ($LASTEXITCODE -ne 0) { throw 'Organizer copy failed.' }
    if (-not (Test-Path $unknown)) { throw 'Unknown destination folder not created.' }
    $copy = Get-ChildItem $unknown -Recurse -Filter '*.ACD' | Select-Object -First 1
    if (-not $copy -or (Get-FileHash $copy.FullName -Algorithm SHA256).Hash -ne $sourceHash) {
        throw 'ACD copied hash was incorrect.'
    }
    if ((Get-FileHash $acd -Algorithm SHA256).Hash -ne $sourceHash) { throw 'Original ACD changed.' }
    Compress-Archive -Path (Join-Path $source '*') -DestinationPath $archivePath
    & $engine organize-preview $archivePath $destination 'Cass City'
    if ($LASTEXITCODE -ne 0) { throw 'ZIP preview failed.' }
    if (-not (Get-ChildItem (Join-Path $destination 'Cass City\_Reports') -Filter 'Inventory_*.csv')) {
        throw 'ZIP preview failed to produce inventory.'
    }
    Write-Host 'Backup organizer smoke tests passed: preview, L5X identity, Unknown, copy checksum, ZIP.'
}
finally {
    if (Test-Path $root) { Remove-Item -LiteralPath $root -Force -Recurse }
}
