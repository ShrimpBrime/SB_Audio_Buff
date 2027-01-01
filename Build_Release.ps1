# SPDX-License-Identifier: GPL-2.0-or-later
# Build and package the exact corresponding source, with signing explicitly opt-in.
# Run under Windows PowerShell 5.1 or newer. No elevation or installation is requested.
[CmdletBinding()]
param(
    [ValidateSet('Auto','Zig','MSVC')]
    [string]$NativeCompiler = 'Auto',
    [string]$ZigPath,
    [string]$CertificateThumbprint,
    [string]$SignToolPath,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Version = '1.0.0'
$Root = $PSScriptRoot
$SourceName = "SBAB_${Version}_Source.zip"
$Signed = -not [string]::IsNullOrWhiteSpace($CertificateThumbprint)
$Work = $null

function Resolve-Exe([string]$Path, [string]$Name) {
    if ($Path) {
        $item = Get-Item -LiteralPath $Path -ErrorAction Stop
        if ($item.PSIsContainer -or $item.Extension -ne '.exe') { throw "Not an executable: $Path" }
        return $item.FullName
    }
    $command = Get-Command $Name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $command) { throw "$Name not found. Put the tool on PATH or supply its full path." }
    return $command.Path
}

function Run-Tool([string]$Exe, [string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path -Leaf $Exe) failed (exit code $LASTEXITCODE)." }
}

function Assert-FreshBinary([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing build output: $Path" }
    if ((Get-Item -LiteralPath $Path).Length -lt 1024) { throw "Unexpectedly small output: $Path" }
    $stream = [IO.File]::OpenRead($Path)
    try {
        if ($stream.ReadByte() -ne 77 -or $stream.ReadByte() -ne 90) { throw "Not a Windows PE file: $Path" }
        if ([IO.Path]::GetExtension($Path) -eq '.dll') {
            $reader = [IO.BinaryReader]::new($stream)
            $stream.Position = 60
            $pe = $reader.ReadUInt32()
            if ($pe -gt ($stream.Length - 24)) { throw "Invalid PE header: $Path" }
            $stream.Position = $pe
            if ($reader.ReadUInt32() -ne 0x00004550 -or $reader.ReadUInt16() -ne 0x8664) {
                throw "Native plug-in is not an x64 Windows PE: $Path"
            }
            $stream.Position = $pe + 22
            if (($reader.ReadUInt16() -band 0x2000) -eq 0) { throw "Not a DLL image: $Path" }
        }
    } finally { $stream.Dispose() }
}

function Copy-FileToTree([string]$From, [string]$To, [string]$Relative) {
    $source = Join-Path $From $Relative
    $target = Join-Path $To $Relative
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $source -Destination $target
}

function Make-Zip([string]$Directory, [string]$Zip) {
    [IO.Compression.ZipFile]::CreateFromDirectory($Directory, $Zip, [IO.Compression.CompressionLevel]::Optimal, $true)
    $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        $prefix = (Split-Path -Leaf $Directory) + '/'
        $expected = @(Get-ChildItem -LiteralPath $Directory -File -Recurse | ForEach-Object {
            $prefix + $_.FullName.Substring($Directory.Length + 1).Replace('\', '/')
        } | Sort-Object)
        $actual = @($archive.Entries | Where-Object { $_.Name -ne '' } | ForEach-Object { $_.FullName.Replace('\', '/') } | Sort-Object)
        if ($actual.Count -ne $expected.Count -or @(Compare-Object $expected $actual).Count -ne 0) {
            throw "ZIP inventory verification failed: $Zip"
        }
    } finally { $archive.Dispose() }
}

try {
    if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem) {
        throw 'Run this build on a 64-bit Windows PC.'
    }
    $Zig = $null
    $nativeToolchain = ''
    if ($NativeCompiler -eq 'MSVC' -and $ZigPath) {
        throw 'Do not specify ZigPath when forcing MSVC.'
    }
    if ($NativeCompiler -ne 'MSVC') {
        if ($ZigPath -or $NativeCompiler -eq 'Zig') {
            $Zig = Resolve-Exe $ZigPath 'zig.exe'
        } else {
            $zigCommand = Get-Command 'zig.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($null -ne $zigCommand) { $Zig = $zigCommand.Path }
        }
    }
    if ($Zig) {
        $zigVersion = (& $Zig version | Out-String).Trim()
        if ($LASTEXITCODE -ne 0 -or -not $zigVersion) { throw 'Unable to read Zig version.' }
        if ($zigVersion -ne '0.14.1') { Write-Warning "Reference Zig version is 0.14.1; using $zigVersion. Test all plug-ins." }
        $nativeToolchain = "Zig $zigVersion, x86_64-windows-gnu"
        Write-Host "Native compiler: $nativeToolchain"
    } else {
        Write-Host 'Native compiler: Visual Studio C++ x64 (Zig not required).'
    }
    $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) {
        $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    }
    if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Windows .NET Framework C# compiler not found.' }
    $cscVersion = (Get-Item -LiteralPath $csc).VersionInfo.FileVersion
    $thumb = ''
    $signTool = ''
    if ($Signed) {
        $thumb = ($CertificateThumbprint -replace '[\s\u200e\u200f]', '').ToUpperInvariant()
        if ($thumb -notmatch '^[0-9A-F]{40}$') { throw 'Provide the 40-hex-digit certificate thumbprint.' }
        $certificate = Get-Item -LiteralPath ("Cert:\CurrentUser\My\" + $thumb) -ErrorAction Stop
        if (-not $certificate.HasPrivateKey) { throw 'Selected certificate does not have an accessible private key.' }
        if ($TimestampUrl -notmatch '^https?://[^\s]+$') { throw 'A valid RFC 3161 timestamp URL is required for signing.' }
        $signTool = Resolve-Exe $SignToolPath 'signtool.exe'
    } elseif ($SignToolPath) {
        throw 'SignToolPath requires an explicit CertificateThumbprint; no automatic certificate selection is used.'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    # Build from a separate, explicit snapshot. User-specific files, binaries,
    # certificates, prior dist outputs and temporary files cannot enter source.
    $list = @(Get-Content -LiteralPath (Join-Path $Root 'RELEASE_SOURCE_FILES.txt') | Where-Object { $_.Trim() -and -not $_.StartsWith('#') })
    if ($list.Count -lt 100 -or @($list | Sort-Object -Unique).Count -ne $list.Count) { throw 'Invalid release source inventory.' }
    foreach ($relative in $list) {
        if ($relative -notmatch '^[A-Za-z0-9_-]+(?:[.][A-Za-z0-9_-]+)*(?:/[A-Za-z0-9_-]+(?:[.][A-Za-z0-9_-]+)*)*$' -or
            $relative -match '\.(exe|dll|pfx|p12|cer|key|pem|wav|zip|obj|pdb)$') {
            throw "Unexpected source inventory entry: $relative"
        }
        $path = Join-Path $Root $relative
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing source inventory entry: $relative" }
    }
    $dist = Join-Path $Root 'dist'
    $null = New-Item -ItemType Directory -Path $dist -Force
    $id = (Get-Date -Format 'yyyyMMdd_HHmmss') + '_' + ([Guid]::NewGuid().ToString('N').Substring(0,8))
    $Work = Join-Path $dist ('.build_' + $id)
    $null = New-Item -ItemType Directory -Path $Work
    $snapshot = Join-Path $Work "SBAB_${Version}_Source"
    $delivery = Join-Path $Work 'deliverables'
    $portable = Join-Path $Work "SBAB_${Version}"
    foreach ($dir in @($snapshot, $delivery, $portable)) { $null = New-Item -ItemType Directory -Path $dir }
    foreach ($relative in $list) { Copy-FileToTree $Root $snapshot $relative }
    $sourceZip = Join-Path $delivery $SourceName
    Make-Zip $snapshot $sourceZip
    $sourceHash = (Get-FileHash -LiteralPath $sourceZip -Algorithm SHA256).Hash.ToLowerInvariant()

    Write-Host 'Building the three optional x64 add-ons from the corresponding source...'
    Push-Location -LiteralPath $snapshot
    try {
        if ($Zig) {
            Run-Tool $Zig @('c++','-target','x86_64-windows-gnu','-std=c++17','-O3','-shared','-s','Effects_Addon/Legacy_Source/Plugin.cpp','-o','Effects_Addon/SBABSpace.dll')
            Run-Tool $Zig @('c++','-target','x86_64-windows-gnu','-std=c++17','-O3','-shared','-s','Effects_Addon/Source/Plugin.cpp','-o','Effects_Addon/SBABSpace19.dll')
            Run-Tool $Zig @('c++','-target','x86_64-windows-gnu','-std=c++17','-O3','-shared','-s','Limiter_Addon/Source/Plugin.cpp','-ladvapi32','-o','Limiter_Addon/SBABLimiter08.dll')
        } else {
            Run-Tool (Join-Path $env:SystemRoot 'System32\cmd.exe') @('/d','/c','Build_Native_MSVC.cmd')
            $nativeInfo = Join-Path $snapshot 'Native_Build_Info.txt'
            if (-not (Test-Path -LiteralPath $nativeInfo -PathType Leaf)) { throw 'MSVC build metadata missing.' }
            $nativeToolchain = (Get-Content -LiteralPath $nativeInfo -Raw).Trim()
            if (-not $nativeToolchain) { throw 'MSVC build metadata empty.' }
        }
        Run-Tool (Join-Path $env:SystemRoot 'System32\cmd.exe') @('/d','/c','Source\Build.cmd')
    } finally { Pop-Location }

    $binaryFiles = @('SBAB.exe','Effects_Addon/SBABSpace.dll','Effects_Addon/SBABSpace19.dll','Limiter_Addon/SBABLimiter08.dll')
    foreach ($file in $binaryFiles) { Assert-FreshBinary (Join-Path $snapshot $file); Copy-FileToTree $snapshot $portable $file }
    $mainVersion = (Get-Item -LiteralPath (Join-Path $portable 'SBAB.exe')).VersionInfo.FileVersion
    if ($mainVersion -ne "$Version.0") { throw "Unexpected main executable file version: $mainVersion" }

    # Sign the staged release files only, never sources or the installed system.
    if ($Signed) {
        Write-Host 'Signing and verifying the staged EXE and three plug-ins...'
        foreach ($file in $binaryFiles) {
            $path = Join-Path $portable $file
            Run-Tool $signTool @('sign','/sha1',$thumb,'/fd','SHA256','/tr',$TimestampUrl,'/td','SHA256',$path)
            Run-Tool $signTool @('verify','/pa','/v','/tw',$path)
            $signature = Get-AuthenticodeSignature -LiteralPath $path
            if ($signature.Status -ne 'Valid' -or $null -eq $signature.SignerCertificate -or
                $signature.SignerCertificate.Thumbprint -ne $thumb -or $null -eq $signature.TimeStamperCertificate) {
                throw "Signature, signer or timestamp verification failed: $file"
            }
        }
        $state = 'Signed and timestamped; Authenticode verification passed on the build machine.'
        $portableName = "SBAB_${Version}_Portable.zip"
    } else {
        $state = 'UNSIGNED TEST BUILD - do not publish as a signed release.'
        $portableName = "SBAB_${Version}_Portable_Unsigned_Test.zip"
    }
    foreach ($file in @('LICENSE','LICENSE_NOTICE.txt','GPL-2.0-COPYING.txt','PRIVACY.txt','DISCLAIMER.txt','THIRD_PARTY_NOTICES.txt','RELEASE_NOTES.md',
                        'Effects_Addon/COPYING','Effects_Addon/README.md','Limiter_Addon/COPYING','Limiter_Addon/README.md')) {
        Copy-FileToTree $snapshot $portable $file
    }
    Copy-Item -LiteralPath (Join-Path $snapshot 'README_PORTABLE.txt') -Destination (Join-Path $portable 'README.txt')
    @(
        "SB Audio Buff $Version"
        "Build UTC: $([DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'))"
        "Application file version: $mainVersion"
        "Native compiler: $nativeToolchain for all three native plug-ins"
        "Windows .NET Framework C# compiler: $cscVersion"
        "Signature state: $state"
        "Corresponding source archive: $SourceName"
        "Corresponding source SHA-256: $sourceHash"
        'Build commands: Build_Release.ps1, Build_Native_MSVC.cmd (when using MSVC) and Source/Build.cmd in the corresponding source.'
        'This is a build record, not a statement that Windows/device acceptance testing passed.'
    ) | Set-Content -LiteralPath (Join-Path $portable 'BUILD_INFO.txt') -Encoding UTF8
    $portableZip = Join-Path $delivery $portableName
    Make-Zip $portable $portableZip
    $sums = foreach ($path in @($sourceZip, $portableZip)) {
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + (Split-Path -Leaf $path)
    }
    $sums | Set-Content -LiteralPath (Join-Path $delivery 'SHA256SUMS.txt') -Encoding ASCII
    $final = Join-Path $dist "SBAB_${Version}_$id"
    Move-Item -LiteralPath $delivery -Destination $final
    Write-Host "Build complete: $final"
    Write-Host $state
    Write-Host 'Extract the portable ZIP and complete Windows/device acceptance before publication. Keep both ZIPs together.'
} catch {
    Write-Error -ErrorAction Continue $_
    exit 1
} finally {
    if ($null -ne $Work -and (Test-Path -LiteralPath $Work -PathType Container)) {
        Remove-Item -LiteralPath $Work -Recurse -Force -ErrorAction SilentlyContinue
    }
}
