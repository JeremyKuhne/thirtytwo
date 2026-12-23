param()

$ErrorActionPreference = 'Stop'
$directory = Join-Path $PSScriptRoot '..\artifacts\cpu-monitor\pawnio-0.2.11'
$directory = [IO.Path]::GetFullPath($directory)
New-Item -ItemType Directory -Path $directory -Force | Out-Null
$archive = Join-Path $directory 'modules.zip'
Invoke-WebRequest -Uri 'https://github.com/namazso/PawnIO.Modules/releases/download/0.2.11/release_0_2_11.zip' -OutFile $archive
$expected = '43608cb89bc84247fef1368a139013f7d043e17db6d6c8dfc9b46bf0905a81f4'
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
    throw 'The signed PawnIO module archive does not match the pinned release digest.'
}

$modules = Join-Path $directory 'modules'
Expand-Archive -LiteralPath $archive -DestinationPath $modules -Force
$module = @(Get-ChildItem -LiteralPath $modules -Filter 'IntelMSR.bin' -Recurse)
if ($module.Count -ne 1) {
    throw 'The pinned archive must contain exactly one IntelMSR.bin.'
}

Copy-Item -LiteralPath $module[0].FullName -Destination (Join-Path $directory 'IntelMSR.bin')
Invoke-WebRequest -Uri 'https://github.com/namazso/PawnIO.Modules/archive/refs/tags/0.2.11.zip' -OutFile (Join-Path $directory 'source.zip')
$source = Join-Path $directory 'source'
Expand-Archive -LiteralPath (Join-Path $directory 'source.zip') -DestinationPath $source -Force
$license = Join-Path $source 'PawnIO.Modules-0.2.11\COPYING'
Copy-Item -LiteralPath $license -Destination (Join-Path $directory 'COPYING')
Write-Output "Acquired the signed IntelMSR module, LGPL license, and corresponding source in $directory."
Write-Output 'No driver was installed or started.'
