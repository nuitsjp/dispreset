#requires -Version 7.3
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path -Parent $PSScriptRoot
$release = Join-Path $root 'release'
$archive = Join-Path $release 'DisPreset-win-x64.zip'
if (-not (Test-Path -LiteralPath $archive -PathType Leaf)) {
    throw "配布 ZIP が見つかりません。scripts/verify.ps1 -Package を先に実行してください。 $archive"
}

$build = New-Item -ItemType Directory -Path (Join-Path $release "installer-build-$([guid]::NewGuid())")
try {
    $payload = Join-Path $build.FullName 'payload'
    Expand-Archive -LiteralPath $archive -DestinationPath $payload
    $versionInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $payload 'DisPreset.exe'))
    if ($versionInfo.FileVersion -ne "$Version.0") {
        throw "配布 ZIP の DisPreset.exe は $($versionInfo.FileVersion) です。セットアップのバージョン $Version と一致しません。"
    }

    $bootstrap = Join-Path $build.FullName 'innosetup-6.7.4.exe'
    $uri = 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe'
    $expectedHash = 'a549929319f9120716677c685535ca4671e4b937b5fdc87e2585f32d8eb30e8c'
    Invoke-WebRequest -Uri $uri -OutFile $bootstrap
    if ((Get-FileHash -LiteralPath $bootstrap -Algorithm SHA256).Hash -ne $expectedHash) {
        throw 'Inno Setup コンパイラーの SHA-256 が一致しません。'
    }

    $compiler = Join-Path $build.FullName 'compiler'
    $process = Start-Process -FilePath $bootstrap -ArgumentList @(
        '/PORTABLE=1', '/CURRENTUSER', '/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$compiler`""
    ) -PassThru -Wait -WindowStyle Hidden
    if ($process.ExitCode -ne 0) {
        throw "Inno Setup コンパイラーの展開に失敗しました。終了コード $($process.ExitCode)"
    }

    $definition = Join-Path $root 'installer/DisPreset.iss'
    & (Join-Path $compiler 'ISCC.exe') "/DVersion=$Version" "/DPayloadDir=$payload" "/O$($build.FullName)" $definition

    $fileName = 'DisPreset-Setup-x64.exe'
    $target = Join-Path $release $fileName
    Move-Item -LiteralPath (Join-Path $build.FullName $fileName) -Destination $target -Force
    Get-Item -LiteralPath $target
}
finally {
    $buildPath = (Resolve-Path -LiteralPath $build.FullName).Path
    if ($buildPath.StartsWith("$release\installer-build-", [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $buildPath -Recurse -Force
    }
}
