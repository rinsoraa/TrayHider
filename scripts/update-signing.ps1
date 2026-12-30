using namespace System.Security.Cryptography

# Shared by new-update-key.ps1 and package-update.ps1. Never put the key in a checkout.
function Get-UpdateKeyDirectory {
    param([string]$Path)
    if (-not $IsWindows) { throw 'Signing requires Windows CurrentUser DPAPI.' }
    $directory = [IO.DirectoryInfo]::new([IO.Path]::GetFullPath($Path, $PWD.ProviderPath))
    $repository = [IO.Directory]::GetParent($PSScriptRoot)
    for ($parent = $directory; $parent; $parent = $parent.Parent) {
        if ($parent.FullName -eq $repository.FullName -or
            (Test-Path -LiteralPath (Join-Path $parent.FullName '.git'))) {
            throw 'Choose a signing key directory outside any Git checkout.'
        }
        if ($parent.Exists -and $parent.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            throw 'Use a physical directory for signing keys, without junctions or symlinks.'
        }
    }
    return $directory.FullName
}

function Write-NewFile {
    param([string]$Path, [byte[]]$Bytes)
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try { $stream.Write($Bytes, 0, $Bytes.Length) }
    finally { $stream.Dispose() }
}

function Read-UpdateSigningKey {
    param([string]$Directory, [string]$PublicKey)
    $encrypted = [IO.File]::ReadAllBytes((Join-Path $Directory 'release.private.dpapi'))
    $bytes = [ProtectedData]::Unprotect($encrypted, $null, [DataProtectionScope]::CurrentUser)
    try {
        $cngKey = [CngKey]::Import($bytes, [CngKeyBlobFormat]::Pkcs8PrivateBlob)
        try { $key = [ECDsaCng]::new($cngKey) }
        finally { $cngKey.Dispose() }
    }
    finally { [Array]::Clear($bytes) }

    if ($key.ExportParameters($false).Curve.Oid.Value -ne [ECCurve+NamedCurves]::nistP256.Oid.Value -or
        [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) -cne $PublicKey) {
        $key.Dispose()
        throw 'The signing files must be a matching P-256 key pair.'
    }
    return $key
}
