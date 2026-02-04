# Build va cai dat ung dung dong bo file chay tren taskbar (system tray).
# Sau khi chay: chuot phai vao icon tray -> Chon folder dong bo, Dong bo ngay, Thoat.

param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$InstallDir = "$env:LOCALAPPDATA\SyncToServerTray",
    [switch]$AddToStartup,
    [switch]$CreateDesktopShortcut
)

$ErrorActionPreference = "Stop"
$ProjectDir = $PSScriptRoot
$PublishDir = Join-Path $ProjectDir "publish"

Write-Host "=== SyncToServer Tray - Build & Install ===" -ForegroundColor Green
Write-Host ""

# Build va publish
Write-Host "Dang build SyncToServerTray..." -ForegroundColor Cyan
Push-Location $ProjectDir
try {
    dotnet publish `
        -c $Configuration `
        -r $Runtime `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:PublishTrimmed=false `
        -o $PublishDir

    if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

    # Copy appsettings.json tu syncToServer vao thu muc publish
    $appSettingsSrc = Join-Path $ProjectDir "..\syncToServer\appsettings.json"
    $appSettingsDst = Join-Path $PublishDir "appsettings.json"
    if (Test-Path $appSettingsSrc) {
        Copy-Item $appSettingsSrc $appSettingsDst -Force
        Write-Host "Da copy appsettings.json vao thu muc publish." -ForegroundColor Gray
    }
}
finally {
    Pop-Location
}

# Tao thu muc cai dat va copy file
Write-Host "Dang cai dat vao: $InstallDir" -ForegroundColor Cyan
if (-not (Test-Path $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}
# Tat ung dung dang chay (tranh loi file dang duoc su dung)
$running = Get-Process -Name "SyncToServerTray" -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Dang tat SyncToServerTray dang chay..." -ForegroundColor Yellow
    $running | Stop-Process -Force
    Start-Sleep -Seconds 2
}
Get-ChildItem $PublishDir -File | Copy-Item -Destination $InstallDir -Force
Write-Host "Da copy file vao thu muc cai dat." -ForegroundColor Green

$ExePath = Join-Path $InstallDir "SyncToServerTray.exe"

# Shortcut Start Menu (ten file ASCII de tranh loi encoding)
$WshShell = New-Object -ComObject WScript.Shell
$StartMenu = [Environment]::GetFolderPath("StartMenu")
$ShortcutPath = Join-Path $StartMenu "Programs\SyncToServerTray.lnk"
$shortcut = $WshShell.CreateShortcut($ShortcutPath)
$shortcut.TargetPath = $ExePath
$shortcut.WorkingDirectory = $InstallDir
$shortcut.Description = "Dong bo file len server - chay o taskbar"
$shortcut.Save()
[System.Runtime.Interopservices.Marshal]::ReleaseComObject($WshShell) | Out-Null
Write-Host "Da tao shortcut trong Start Menu: $ShortcutPath" -ForegroundColor Green

if ($CreateDesktopShortcut) {
    $Desktop = [Environment]::GetFolderPath("Desktop")
    $DesktopShortcut = Join-Path $Desktop "SyncToServerTray.lnk"
    $WshShell2 = New-Object -ComObject WScript.Shell
    $sc = $WshShell2.CreateShortcut($DesktopShortcut)
    $sc.TargetPath = $ExePath
    $sc.WorkingDirectory = $InstallDir
    $sc.Description = "Dong bo file len server"
    $sc.Save()
    [System.Runtime.Interopservices.Marshal]::ReleaseComObject($WshShell2) | Out-Null
    Write-Host "Da tao shortcut tren Desktop." -ForegroundColor Green
}

if ($AddToStartup) {
    $StartupFolder = [Environment]::GetFolderPath("Startup")
    $StartupShortcut = Join-Path $StartupFolder "SyncToServerTray.lnk"
    $WshShell3 = New-Object -ComObject WScript.Shell
    $su = $WshShell3.CreateShortcut($StartupShortcut)
    $su.TargetPath = $ExePath
    $su.WorkingDirectory = $InstallDir
    $su.Description = "Dong bo file - chay khi dang nhap Windows"
    $su.Save()
    [System.Runtime.Interopservices.Marshal]::ReleaseComObject($WshShell3) | Out-Null
    Write-Host "Da them vao Startup (chay khi dang nhap)." -ForegroundColor Green
}

Write-Host ""
Write-Host "Cai dat xong." -ForegroundColor Green
Write-Host "  - Chay ung dung: $ExePath" -ForegroundColor White
Write-Host "  - Hoac mo tu Start Menu: SyncToServerTray" -ForegroundColor White
Write-Host "  - Chuot phai vao icon o taskbar: Chon folder dong bo, Dong bo ngay, Thoat" -ForegroundColor White
Write-Host ""
Write-Host "Chay ngay? (Y/N): " -NoNewline
$run = Read-Host
if ($run -eq "Y" -or $run -eq "y") {
    Start-Process $ExePath -WorkingDirectory $InstallDir
}
