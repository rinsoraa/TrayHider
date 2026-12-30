#requires -Version 7.4
using namespace System.Security.Cryptography

<#
.SYNOPSIS
    Explicitly initialize a Windows account's update signing key. Never overwrites an existing key.
#>
param(
    [ValidateNotNullOrEmpty()]
    [string]$KeyDirectory = (Join-Path $env:LOCALAPPDATA 'TrayHiderSigning')
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/update-signing.ps1"

$directory = Get-UpdateKeyDirectory $KeyDirectory
$privatePath = Join-Path $directory 'release.private.dpapi'
$publicPath = Join-Path $directory 'release.public.txt'
if ((Test-Path -LiteralPath $privatePath) -or (Test-Path -LiteralPath $publicPath)) {
    throw 'Signing files already exist. Keep the existing key for future updates.'
}
[void][IO.Directory]::CreateDirectory($directory)

$key = [ECDsa]::Create([ECCurve+NamedCurves]::nistP256)
try {
    $privateBytes = $key.ExportPkcs8PrivateKey()
    try {
        $encrypted = [ProtectedData]::Protect($privateBytes, $null, [DataProtectionScope]::CurrentUser)
    }
    finally { [Array]::Clear($privateBytes) }

    $publicKey = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
    Write-NewFile $privatePath $encrypted
    Write-NewFile $publicPath ([Text.Encoding]::ASCII.GetBytes($publicKey))
    Write-Output "Created signing key for the current user. Public key: $publicPath"
}
finally { $key.Dispose() }
