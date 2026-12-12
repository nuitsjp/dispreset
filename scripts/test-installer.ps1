#requires -Version 7.3
param(
    [Parameter(Mandatory)]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'インストーラーの検証は GitHub ホストランナーで実行してください。'
}

$release = Join-Path (Split-Path -Parent $PSScriptRoot) 'release'
$previous = (Resolve-Path -LiteralPath (Join-Path $release 'DisPreset-Previous-x64.exe')).Path
$setup = (Resolve-Path -LiteralPath (Join-Path $release 'DisPreset-Setup-x64.exe')).Path
$install = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs/DisPreset'
$program = Join-Path $install 'DisPreset.exe'
$config = Join-Path $install 'DisPreset.exe.config'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs', 'DoNotVerify')) 'DisPreset.lnk'
$data = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'DisPreset/presets.json'
$keyPath = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{03630ADB-A74F-49BD-8591-E6FC3DAB138F}_is1'
$userKey = "HKCU:\$keyPath"
$machineKey = "HKLM:\$keyPath"
$uninstaller = Join-Path $install 'unins000.exe'
$mutexName = 'Local\DisPreset'
$runSubKey = 'Software\Microsoft\Windows\CurrentVersion\Run'
$startupValue = 'DisPreset'
$startupCommand = '"{0}" --tray' -f $program
$silent = '/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
$previousVersion = '0.0.0'

if ((Test-Path -LiteralPath @($install, $shortcut, $data, $userKey, $machineKey)) -contains $true -or
    (Get-Process -Name DisPreset -ErrorAction SilentlyContinue)) {
    throw '既存のインストールや利用者データのない環境で検証してください。'
}

$existingRunKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($runSubKey)
if ($existingRunKey) {
    try {
        if ($existingRunKey.GetValueNames() -contains $startupValue) {
            throw '既存の DisPreset 自動起動設定があるため、検証を中止しました。'
        }
    }
    finally {
        $existingRunKey.Dispose()
    }
}

function Start-Setup([string]$File, [string[]]$Options, [string]$Log, [switch]$WaitForChildren) {
    Start-Process -FilePath $File -ArgumentList ($Options + "/LOG=`"$Log`"") -PassThru -WindowStyle Hidden -Wait:$WaitForChildren
}

function Confirm-Setup([Diagnostics.Process]$Process, [string]$Log) {
    if (-not $Process.WaitForExit(60000) -or $Process.ExitCode -ne 0) {
        if (Test-Path -LiteralPath $Log) { Get-Content -LiteralPath $Log | Write-Host }
        throw "セットアップが正常に完了しませんでした。ログ $Log"
    }
}

function Confirm-Install([string]$ExpectedVersion) {
    $entry = Get-ItemProperty -LiteralPath $userKey
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($program).FileVersion
    if ($entry.DisplayVersion -ne $ExpectedVersion -or $fileVersion -ne "$ExpectedVersion.0" -or $link.TargetPath -ne $program -or
        (Test-Path -LiteralPath $machineKey) -or
        (Test-Path -LiteralPath @($program, $config, (Join-Path $install 'LICENSE'), (Join-Path $install 'README.txt'))) -contains $false) {
        throw "ユーザー単位のインストールが確認できませんでした。期待したバージョン $ExpectedVersion、登録値 $($entry.DisplayVersion)、ファイル版 $fileVersion"
    }
}

$work = New-Item -ItemType Directory -Path (Join-Path $release "installer-test-$([guid]::NewGuid())")
$freshLog = Join-Path $work.FullName 'install.log'
$updateLog = Join-Path $work.FullName 'update.log'
$uninstallLog = Join-Path $work.FullName 'uninstall.log'
New-Item -ItemType Directory -Path (Split-Path -Parent $data) -Force | Out-Null
Set-Content -LiteralPath $data -Value '[]' -Encoding utf8NoBOM
$dataHash = (Get-FileHash -LiteralPath $data).Hash
$runKey = $null
$startupRegistered = $false

try {
    Confirm-Setup (Start-Setup $previous $silent $freshLog) $freshLog
    Confirm-Install $previousVersion
    if (Get-Process -Name DisPreset -ErrorAction SilentlyContinue) {
        throw '通常のサイレントインストールが DisPreset を起動しました。'
    }
    Write-Host '新規インストールに成功しました。'

    $runKey = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($runSubKey)
    if ($runKey.GetValueNames() -contains $startupValue) {
        throw '新規インストール時に DisPreset の自動起動設定が作成されました。'
    }
    $runKey.SetValue($startupValue, $startupCommand, [Microsoft.Win32.RegistryValueKind]::String)
    $startupRegistered = $true

    $mutex = [Threading.Mutex]::new($false, $mutexName)
    try {
        $update = Start-Setup $setup ($silent + '/UPDATE') $updateLog
        $waiting = $false
        for ($attempt = 0; $attempt -lt 100 -and -not $update.HasExited; $attempt++) {
            if ((Test-Path -LiteralPath $updateLog) -and
                (Select-String -LiteralPath $updateLog -SimpleMatch 'Waiting for DisPreset to exit.' -Quiet)) {
                $waiting = $true
                break
            }
            Start-Sleep -Milliseconds 100
        }
        if (-not $waiting) {
            if (Test-Path -LiteralPath $updateLog) { Get-Content -LiteralPath $updateLog | Write-Host }
            throw 'アップデートが旧インスタンスの終了を待ちませんでした。'
        }
    }
    finally {
        $mutex.Dispose()
    }

    Confirm-Setup $update $updateLog
    Confirm-Install $Version
    $updated = Get-Process -Name DisPreset -ErrorAction SilentlyContinue | Where-Object Path -EQ $program
    if (-not $updated -or (Get-FileHash -LiteralPath $data).Hash -ne $dataHash) {
        throw '上書きインストール、自動起動、プリセットの保持を確認できませんでした。'
    }
    if ($runKey.GetValue($startupValue) -cne $startupCommand) {
        throw '上書きインストールでサインイン時の自動起動設定が変わりました。'
    }
    Write-Host '上書きインストール、再起動、自動起動設定の保持に成功しました。'

    $updated | ForEach-Object {
        Stop-Process -InputObject $_
        $_.WaitForExit()
    }
    $tray = [Diagnostics.Process]::Start($program, '--tray')
    if (-not $tray.WaitForInputIdle(15000)) {
        throw 'サインイン時の起動が完了しませんでした。'
    }
    for ($attempt = 0; $attempt -lt 10; $attempt++) {
        $tray.Refresh()
        if ($tray.HasExited -or $tray.MainWindowHandle -ne [IntPtr]::Zero) {
            throw 'サインイン時の起動で、ウィンドウを表示せず常駐することを確認できませんでした。'
        }
        Start-Sleep -Milliseconds 100
    }
    Write-Host 'サインイン時の起動引数で、ウィンドウを表示せず常駐しました。'
}
finally {
    try {
        Get-Process -Name DisPreset -ErrorAction SilentlyContinue | Where-Object Path -EQ $program | ForEach-Object {
            Stop-Process -InputObject $_
            $_.WaitForExit()
        }
        if (Test-Path -LiteralPath $uninstaller) {
            # Inno Setup の親が終了しても、子プロセスが自動起動設定の削除を続けている。
            Confirm-Setup (Start-Setup $uninstaller $silent $uninstallLog -WaitForChildren) $uninstallLog
            if ($startupRegistered -and $runKey.GetValueNames() -contains $startupValue) {
                Get-Content -LiteralPath $uninstallLog | Write-Host
                throw 'アンインストール後にサインイン時の自動起動設定が残っています。'
            }
        }
    }
    finally {
        if ($runKey) {
            $remainingCommand = $runKey.GetValue($startupValue, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if ($startupRegistered -and $remainingCommand -is [string] -and $remainingCommand -ceq $startupCommand) {
                $runKey.DeleteValue($startupValue, $false)
            }
            $runKey.Dispose()
        }
    }
}

if ((Test-Path -LiteralPath @($program, $shortcut, $userKey)) -contains $true -or
    (Get-FileHash -LiteralPath $data).Hash -ne $dataHash) {
    throw 'アプリケーションの削除またはプリセットの保持を確認できませんでした。'
}
Write-Host 'アンインストール後はプリセットが保持され、自動起動設定は削除されました。'
Remove-Item -LiteralPath $data
