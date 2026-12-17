$ErrorActionPreference = 'Stop'
$toolRoot = Join-Path $PSScriptRoot '../.local/tools/gitleaks'
if (Test-Path -LiteralPath (Join-Path $toolRoot 'bin/gitleaks.exe')) { Write-Output 'Local Gitleaks already present'; exit 0 }
New-Item -ItemType Directory -Path $toolRoot -Force | Out-Null
$base = 'https://github.com/gitleaks/gitleaks/releases/download/v8.30.1'
$archive = Join-Path $toolRoot 'archive.zip'
$checks = Join-Path $toolRoot 'checksums.txt'
Invoke-WebRequest -Uri "$base/gitleaks_8.30.1_windows_x64.zip" -OutFile $archive
Invoke-WebRequest -Uri "$base/gitleaks_8.30.1_checksums.txt" -OutFile $checks
$line = Get-Content -LiteralPath $checks | Where-Object { $_ -match ' gitleaks_8.30.1_windows_x64.zip$' }
$expected = ($line -split '\s+')[0]
if (!$expected -or (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) { throw 'Checksum mismatch' }
Expand-Archive -LiteralPath $archive -DestinationPath (Join-Path $toolRoot 'bin')
Write-Output 'Installed pinned Gitleaks locally; checksum verified, no global tools changed.'
