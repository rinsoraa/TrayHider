#requires -Version 7.4
using namespace System.IO.Compression
using namespace System.Security.Cryptography

<#
.SYNOPSIS
    Build and sign both Windows x64 ZIPs locally. With -SignOnly, sign existing trusted ZIPs.
    See docs/update-packaging.md. No files are uploaded.
#>
param(
    [Parameter(Mandatory)]
    [string]$Version,
    [ValidateNotNullOrEmpty()]
    [string]$KeyDirectory = (Join-Path $env:LOCALAPPDATA 'TrayHiderSigning'),
    [ValidateNotNullOrEmpty()]
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "../dist/update-$Version"),
    [string]$Notes = '',
    [switch]$SignOnly
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/update-signing.ps1"

function New-UpdateArchive {
    param([string]$Flavor, [string]$ArchivePath, [string]$PublicKey)
    $profile = $Flavor.ToLowerInvariant() + '-win-x64'
    $publishDir = Join-Path $scratch.FullName $Flavor
    $arguments = @(
        'publish', (Join-Path $PSScriptRoot '../TrayHider.csproj'), '-r', 'win-x64', '-c', 'Release',
        "-p:PublishProfile=$profile", "-p:Version=$Version", "-p:UpdatePublicKey=$PublicKey",
        '-p:DebugType=None', '-p:DebugSymbols=false', '-o', $publishDir
    )
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw "Failed to build $Flavor." }

    $archive = [ZipFile]::Open($ArchivePath, [ZipArchiveMode]::Create)
    try {
        $exe = Join-Path $publishDir 'TrayHider.exe'
        [void][ZipFileExtensions]::CreateEntryFromFile($archive, $exe, 'TrayHider.exe', [CompressionLevel]::Optimal)
    }
    finally { $archive.Dispose() }
}

function Get-UpdateAsset {
    param([string]$ArchivePath)
    $file = [IO.File]::OpenRead($ArchivePath)
    try {
        if ($file.Length -le 0 -or $file.Length -gt 256MB) {
            throw "Invalid ZIP size: $ArchivePath"
        }
        $archive = [ZipArchive]::new($file, [ZipArchiveMode]::Read, $true)
        try {
            if ($archive.Entries.Count -ne 1 -or $archive.Entries[0].FullName -cne 'TrayHider.exe' -or
                $archive.Entries[0].Length -le 0 -or $archive.Entries[0].Length -gt 256MB) {
                throw "Expected a single TrayHider.exe at the root of $ArchivePath"
            }
            # Inspect the version resource without launching the supplied executable.
            $exe = Join-Path $scratch.FullName 'inspect.exe'
            [ZipFileExtensions]::ExtractToFile($archive.Entries[0], $exe, $true)
            $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
            if ($info.OriginalFilename -cne 'TrayHider.dll' -or $info.ProductVersion.Split('+')[0] -cne $Version) {
                throw "Expected TrayHider $Version in $ArchivePath"
            }
        }
        finally { $archive.Dispose() }

        $file.Position = 0
        return [ordered]@{
            file = [IO.Path]::GetFileName($ArchivePath)
            size = $file.Length
            sha256 = (Get-FileHash -InputStream $file -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }
    finally { $file.Dispose() }
}

$number = '(0|[1-9][0-9]{0,9})'
if ($Version -cnotmatch "\A$number\.$number\.$number(-beta\.$number)?\z") {
    throw 'Expected X.Y.Z or X.Y.Z-beta.N, without a leading v.'
}
foreach ($part in ($Version -split '\.|-beta\.')) {
    if ([long]$part -gt [int]::MaxValue) { throw 'Version number exceeds Int32.' }
}
$channel = if ($Version.Contains('-beta.')) { 'beta' } else { 'stable' }
$output = [IO.Path]::GetFullPath($OutputDirectory, $PWD.ProviderPath)
$directory = Get-UpdateKeyDirectory $KeyDirectory
if ($directory -eq $output -or (Test-Path -LiteralPath (Join-Path $output 'release.private.dpapi'))) {
    throw 'Use an output directory separate from your signing keys.'
}
foreach ($name in 'update.json', 'update.sig') {
    if (Test-Path -LiteralPath (Join-Path $output $name)) { throw "$name already exists in $output" }
}

$publicKey = [IO.File]::ReadAllText((Join-Path $directory 'release.public.txt')).Trim()
$key = Read-UpdateSigningKey $directory $publicKey
$scratch = [IO.Directory]::CreateTempSubdirectory('TrayHider-Pack-')
try {
    $assets = [ordered]@{}
    foreach ($flavor in 'Lite', 'Portable') {
        $name = "TrayHider-$Version-$flavor-win-x64.zip"
        $zip = Join-Path $output $name
        if (-not $SignOnly) {
            if (Test-Path -LiteralPath $zip) { throw "Archive already exists: $zip" }
            $zip = Join-Path $scratch.FullName $name
            New-UpdateArchive $flavor $zip $publicKey
        }
        $assets[$flavor.ToLowerInvariant()] = Get-UpdateAsset $zip
    }

    $manifest = [ordered]@{ version = $Version; channel = $channel; notes = $Notes; assets = $assets }
    $bytes = [Text.Encoding]::UTF8.GetBytes(($manifest | ConvertTo-Json -Compress -Depth 4))
    if ($bytes.Length -gt 64KB) { throw 'Manifest exceeds 64 KiB. Shorten the release notes.' }
    $signature = $key.SignData($bytes, [HashAlgorithmName]::SHA256, [DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)

    [void][IO.Directory]::CreateDirectory($output)
    if (-not $SignOnly) {
        foreach ($asset in $assets.Values) {
            [IO.File]::Move((Join-Path $scratch.FullName $asset.file), (Join-Path $output $asset.file))
        }
    }
    Write-NewFile (Join-Path $output 'update.json') $bytes
    Write-NewFile (Join-Path $output 'update.sig') ([Text.Encoding]::ASCII.GetBytes([Convert]::ToBase64String($signature)))
    Write-Output "Signed $channel $Version locally in $output"
}
finally {
    $key.Dispose()
    if ($scratch.Parent.FullName -eq [IO.DirectoryInfo]::new([IO.Path]::GetTempPath()).FullName.TrimEnd('\') -and
        $scratch.Name.StartsWith('TrayHider-Pack-')) {
        Remove-Item -LiteralPath $scratch.FullName -Recurse -Force
    }
}
