#Requires -Version 7
<#
.SYNOPSIS
  Builds out\NotWin-Setup.exe: one file that installs NotWin on any Windows 11 PC with a double-click.
  Run from a normal (NOT elevated) PowerShell 7. Needs the .NET 10 SDK.
.DESCRIPTION
  1. Publishes NotWin, its file explorer, its drag helper and its watchdog self-contained for win-x64 (no .NET needed on the PC).
  2. Packs the sparse package (notifications) UNSIGNED.
  3. Zips both and appends the zip to NotWin.Setup.exe (one trimmed single file), see src\NotWin.Setup\Payload.cs.
  Nothing is signed here: setup signs NotWin on each PC with a certificate made for that PC (PerPcSigner.cs).

  A release signed by a publisher is built in two stages (.github\workflows\build.yml): -Stage Payload, sign NotWin's own
  files in out\setup\payload, -Stage Package, sign out\NotWin-Setup.exe. Setup then keeps those signatures.
.PARAMETER Stage
  All (default): the whole unsigned installer. Payload: only the files to sign. Package: the installer from a signed
  payload; stops if any of NotWin's own files is not validly signed.
.PARAMETER Publisher
  The package publisher. Windows only registers the package if this equals the subject of the certificate that signs it.
.PARAMETER AllowAdmin
  For build servers, whose only user is an administrator.
#>
[CmdletBinding()]
param(
    [ValidateSet('All', 'Payload', 'Package')][string]$Stage = 'All',
    [string]$Publisher = 'CN=NotWin Dev',
    [switch]$AllowAdmin
)
$ErrorActionPreference = 'Stop'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $AllowAdmin -and ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error 'make-setup.ps1 must run WITHOUT administrator rights (a normal terminal).'
    exit 1
}

$repo    = Split-Path -Parent $PSScriptRoot
$work    = Join-Path $repo 'out/setup'
$payload = Join-Path $work 'payload'
$app     = Join-Path $payload 'app'
$zip     = Join-Path $work 'payload.zip'
$output  = Join-Path $repo 'out/NotWin-Setup.exe'

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue)?.Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet/dotnet.exe' }
function Invoke-Native([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe failed (exit $LASTEXITCODE): $($arguments -join ' ')" }
}

# Copies a manifest with the package publisher filled in; both manifests must name the same one.
function Copy-WithPublisher([string]$from, [string]$to) {
    $text = [IO.File]::ReadAllText($from)
    $default = 'ublisher="CN=NotWin Dev"'
    if (-not $text.Contains($default)) { throw "$from does not name the default publisher." }
    [IO.File]::WriteAllText($to, $text.Replace($default, 'ublisher="' + [Security.SecurityElement]::Escape($Publisher) + '"'))
}

$setupBin = Join-Path $work 'bin'
$stub = Join-Path $setupBin 'NotWin.Setup.exe'

if ($Stage -ne 'Package') {
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force $app | Out-Null
$uiManifest = Join-Path $work 'app.uiaccess.manifest'
Copy-WithPublisher (Join-Path $repo 'src/NotWin/app.uiaccess.manifest') $uiManifest

# 1. Self-contained app. The drag helper goes first so the shell's own publish wins any shared file.
$rid = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', $app)
Invoke-Native $dotnet (@('publish', (Join-Path $repo 'src/NotWin.DragHelper')) + $rid)
# So do the programs of their own: they bring a NotWin.exe without uiAccess, which the shell's own publish below replaces.
foreach ($program in 'Files', 'Calculator', 'Notepad', 'Tasks', 'Photos', 'SetupCard') {
    Invoke-Native $dotnet (@('publish', (Join-Path $repo "src/NotWin.$program")) + $rid)
}
foreach ($stale in 'src/NotWin/obj/Release', 'src/NotWin/bin/Release') {
    $path = Join-Path $repo $stale
    if (Test-Path $path) { Remove-Item $path -Recurse -Force }
}
Invoke-Native $dotnet (@('publish', (Join-Path $repo 'src/NotWin'), '-p:UiAccess=true', "-p:UiAccessManifest=$uiManifest") + $rid)
if (-not ([IO.File]::ReadAllText((Join-Path $app 'NotWin.exe'), [Text.Encoding]::UTF8) -match 'uiAccess="true"')) {
    throw 'NotWin.exe was built without uiAccess="true" in its manifest.'
}
try {
    Invoke-Native $dotnet (@('publish', (Join-Path $repo 'src/NotWin.Watchdog')) + $rid)
} catch {
    Write-Warning "Native AOT publish of the watchdog failed (no C++ build tools?). Publishing it self-contained instead."
    Invoke-Native $dotnet (@('publish', (Join-Path $repo 'src/NotWin.Watchdog'), '-p:PublishAot=false') + $rid)
}
$wallOut = Join-Path $app 'Wallpapers'
New-Item -ItemType Directory -Force $wallOut | Out-Null
Copy-Item (Join-Path $repo 'wallpapers/*.png'), (Join-Path $repo 'wallpapers/*_preview.jpg') $wallOut -Force
Copy-Item (Join-Path $repo 'src/NotWin/Theme/Fonts/OFL-*.txt') $app -Force
Copy-Item (Join-Path $repo 'LICENSE') (Join-Path $app 'LICENSE.txt') -Force
Copy-Item (Join-Path $repo 'THIRD-PARTY-NOTICES.md') $app -Force
Get-ChildItem $app -Recurse -Filter *.pdb | Remove-Item -Force

# 2. Unsigned sparse package (makeappx from the Microsoft.Windows.SDK.BuildTools NuGet package).
Invoke-Native $dotnet @('restore', (Join-Path $repo 'build/tools/tools.csproj'), '--verbosity', 'quiet')
$pkgRoot = ((& $dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', '').Trim()
$makeappx = Get-ChildItem (Join-Path $pkgRoot 'microsoft.windows.sdk.buildtools') -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.Directory.Name -eq 'x64' } | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeappx) { throw 'makeappx.exe (x64) not found in the NuGet cache.' }
$pkg = Join-Path $work 'package'
New-Item -ItemType Directory (Join-Path $pkg 'Assets') -Force | Out-Null
Copy-WithPublisher (Join-Path $repo 'src/NotWin/Package/AppxManifest.xml') (Join-Path $pkg 'AppxManifest.xml')
Copy-Item (Join-Path $repo 'src/NotWin/Package/Assets/logo.png') (Join-Path $pkg 'Assets')
Invoke-Native $makeappx.FullName @('pack', '/nv', '/o', '/d', $pkg, '/p', (Join-Path $payload 'NotWin.msix'))

# 3. The setup exe, still without the app inside. One trimmed, compressed single file: runs on a PC without .NET. Its bundle is found from the exe's start, so the zip
# appended after it does not disturb it.
Invoke-Native $dotnet @('publish', (Join-Path $repo 'src/NotWin.Setup'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '-p:PublishSingleFile=true', '-p:PublishTrimmed=true', '-p:EnableCompressionInSingleFile=true', '-o', $setupBin)
} # end of the payload stage

if ($Stage -eq 'Payload') {
    # Setup normally cuts the uninstaller out of the setup file, which would lose a signature: ship one to sign instead.
    Copy-Item $stub (Join-Path $app 'uninstall.exe')
    Write-Host "Built the payload in $payload. Sign app\NotWin*.exe, app\NotWin*.dll, app\uninstall.exe and NotWin.msix, then run -Stage Package."
    return
}

if ($Stage -eq 'Package') {
    if (-not (Test-Path $stub)) { throw 'No payload to package: run -Stage Payload first.' }
    $own = @(Get-ChildItem $app -File | Where-Object { $_.Name -like 'NotWin*' -and $_.Extension -in '.exe', '.dll' }) +
           @(Get-Item (Join-Path $app 'uninstall.exe'), (Join-Path $payload 'NotWin.msix'))
    $bad = @($own | Where-Object { (Get-AuthenticodeSignature $_.FullName).Status -ne 'Valid' })
    if ($bad.Count -gt 0) { throw "Not validly signed: $($bad.Name -join ', ')" }
    Write-Host "$($own.Count) files are validly signed."
}

# 4. Zip and append to the setup exe.
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $zip) { Remove-Item $zip -Force }
[IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
$out = [IO.File]::Create($output)
try {
    foreach ($part in $stub, $zip) { $in = [IO.File]::OpenRead($part); try { $in.CopyTo($out) } finally { $in.Dispose() } }
    $footer = [byte[]]::new(16)
    [BitConverter]::GetBytes([int64](Get-Item $zip).Length).CopyTo($footer, 0)   # little-endian on x64
    [Text.Encoding]::ASCII.GetBytes('NWSETUP1').CopyTo($footer, 8)
    $out.Write($footer, 0, 16)
} finally { $out.Dispose() }

# The work folder holds a NotWin.Setup.exe without the app inside; double-clicked by mistake it can only say "damaged"
# (user 2026-11-27). Only out\NotWin-Setup.exe is the installer, so the rest goes.
Remove-Item $work -Recurse -Force

$mb = [math]::Round((Get-Item $output).Length / 1MB, 1)
Write-Host "Built $output ($mb MB). Double-click it on any Windows 11 PC to install NotWin."
