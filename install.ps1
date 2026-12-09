# Install Remote Computer ID so it starts at every logon.
#   .\install.ps1               current user  (%LOCALAPPDATA%\Programs, HKCU Run)
#   .\install.ps1 -AllUsers     every user    (Program Files, HKLM Run)  - run as admin
#   .\install.ps1 -Uninstall [-AllUsers]
# If a settings.ini sits next to this script, -AllUsers copies it to
# %ProgramData%\RemoteComputerID as the machine-wide default.
param([switch]$AllUsers, [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$name = 'RemoteComputerID'

if ($AllUsers) {
    $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $admin) { throw 'Run this from an elevated PowerShell for -AllUsers.' }
    $dir = Join-Path $env:ProgramFiles $name
    $run = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run'
} else {
    $dir = Join-Path $env:LOCALAPPDATA "Programs\$name"
    $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
}

Get-Process $name -ErrorAction SilentlyContinue | Stop-Process -Force

if ($Uninstall) {
    Remove-ItemProperty $run -Name $name -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name $name -ErrorAction SilentlyContinue
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Uninstalled from $dir"
    return
}

$src = Join-Path $PSScriptRoot "bin\$name.exe"
if (-not (Test-Path $src)) { & (Join-Path $PSScriptRoot 'build.ps1') | Out-Null }

New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item $src $dir -Force
$exe = Join-Path $dir "$name.exe"
Set-ItemProperty $run -Name $name -Value "`"$exe`""

$ini = Join-Path $PSScriptRoot 'settings.ini'
if ($AllUsers -and (Test-Path $ini)) {
    $pd = Join-Path $env:ProgramData $name
    New-Item -ItemType Directory -Force $pd | Out-Null
    Copy-Item $ini $pd -Force
}

Start-Process $exe
Write-Host "Installed to $exe (starts at logon)"
