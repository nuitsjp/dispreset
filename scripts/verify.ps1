#requires -Version 7.3
param([switch]$Package, [switch]$NoPhysicalDisplays, [string]$Version)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    python scripts/doc_check.py .
    dotnet tool restore
    dotnet restore DisPreset.slnx --locked-mode
    dotnet format whitespace DisPreset.slnx --verify-no-changes --no-restore
    dotnet xstyler -c Settings.XamlStyler -d app -r -l Minimal --passive
    $properties = @()
    if ($Version) { $properties += "-p:Version=$Version" }
    dotnet build DisPreset.slnx -c Release --no-restore @properties
    & ./tests/unit/bin/Release/net481/DisPreset.UnitTests.exe
    $options = @()
    if ($NoPhysicalDisplays) { $options += '--no-physical-displays' }
    & ./tests/e2e/bin/Release/net481/DisPreset.E2eTests.exe @options

    if ($Package) {
        New-Item -ItemType Directory -Path release -Force | Out-Null
        $guide = (Get-Content -Raw README.md -Encoding utf8).Split('## 開発環境')[0]
        $guide.Trim().Replace('**', '').Replace('`', '') | Set-Content app/bin/Release/net481/README.txt -Encoding utf8BOM
        $files = 'app/bin/Release/net481/DisPreset.exe', 'app/bin/Release/net481/DisPreset.exe.config', 'LICENSE', 'app/bin/Release/net481/README.txt'
        Compress-Archive -LiteralPath $files -DestinationPath 'release/DisPreset-win-x64.zip' -Force
        Get-Item -LiteralPath 'release/DisPreset-win-x64.zip'
    }
}
finally {
    Pop-Location
}
