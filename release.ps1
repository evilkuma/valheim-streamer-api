# release.ps1 — собирает архив релиза без установки в игру.
# Результат: Release\ValheimStreamerApi-<версия>.zip
#   BepInEx\plugins\valheim-streamer-api\ValheimStreamerApi.dll
#   README.md, CHANGELOG.md, LICENSE (рядом, для справки)
param(
    [string]$ValheimPath = "C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server"
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

$version = ([xml](Get-Content "$root\src\ValheimStreamerApi.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$plugin = Select-String -Path "$root\src\ValheimStreamerApiPlugin.cs" -Pattern 'Version = "([^"]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value }
if ($version -ne $plugin) { throw "Версия в csproj ($version) и в плагине ($plugin) различается" }

Write-Host "=== Release $version ===" -ForegroundColor Green
$env:VALHEIM_INSTALL = $ValheimPath
Push-Location "$root\src"
try {
    dotnet build -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Сборка не удалась" }
} finally { Pop-Location }

$stage = Join-Path $root "Release\stage"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$pluginDir = Join-Path $stage "BepInEx\plugins\valheim-streamer-api"
New-Item -ItemType Directory -Path $pluginDir -Force | Out-Null
Copy-Item "$root\Build\ValheimStreamerApi.dll" $pluginDir
Copy-Item "$root\README.md", "$root\CHANGELOG.md", "$root\LICENSE" $stage

$zip = Join-Path $root "Release\ValheimStreamerApi-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
# Compress-Archive в PowerShell 5.1 пишет пути с «\» — часть архиваторов считает их частью имени.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, "Create")
try {
    Get-ChildItem $stage -Recurse -File | ForEach-Object {
        $entry = $_.FullName.Substring($stage.Length + 1).Replace("\", "/")
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $entry, "Optimal")
    }
} finally { $archive.Dispose() }
Remove-Item $stage -Recurse -Force

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
Write-Host "Архив: $zip" -ForegroundColor Cyan
Write-Host "SHA-256: $hash"
