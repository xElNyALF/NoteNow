[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PublicKeyPath,

    [Parameter(Mandatory = $true)]
    [string]$KeyId
)

$ErrorActionPreference = "Stop"

if ($KeyId -notmatch '^[A-Za-z0-9._-]{1,64}$') {
    throw "Key ID must contain 1-64 letters, digits, dots, underscores, or hyphens."
}
if (-not [System.IO.File]::Exists($PublicKeyPath)) {
    throw "Public key file does not exist: $PublicKeyPath"
}

$publicXml = [System.IO.File]::ReadAllText($PublicKeyPath)
if ($publicXml -match '<(D|P|Q|DP|DQ|InverseQ)\s*>') {
    throw "The supplied XML appears to contain private RSA key material. Provide the public-only XML file."
}

$rsa = [System.Security.Cryptography.RSACryptoServiceProvider]::new()
try {
    $rsa.PersistKeyInCsp = $false
    $rsa.FromXmlString($publicXml)
    if ($rsa.KeySize -lt 2048) {
        throw "NoteNOW catalog signing keys must be RSA-2048 or stronger."
    }
    $canonicalPublicXml = $rsa.ToXmlString($false)
}
finally {
    $rsa.Dispose()
}

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$trustPath = Join-Path $repoRoot "NoteNOW\Core\NoteManifestTrust.cs"
if (-not [System.IO.File]::Exists($trustPath)) {
    throw "NoteManifestTrust.cs was not found: $trustPath"
}

$source = [System.IO.File]::ReadAllText($trustPath)
if ($source -match 'PinnedKeyId\s*=\s*"[^"]+"' -and
    $source -notmatch 'PinnedKeyId\s*=\s*""') {
    throw "A signing key is already pinned. Review key rotation and revocation before replacing it."
}

$keyIdLiteral = $KeyId.Replace('\', '\\').Replace('"', '\"')
$publicXmlLiteral = ($canonicalPublicXml -replace '\r|\n', '').Replace('\', '\\').Replace('"', '\"')

$oldKeyId = 'private const string PinnedKeyId = "";'
$oldPublic = 'private const string PinnedPublicKeyXml = "";'
if (-not $source.Contains($oldKeyId) -or -not $source.Contains($oldPublic)) {
    throw "Trust key pin slots are missing or have already been edited. Inspect NoteManifestTrust.cs manually."
}

$updated = $source.Replace($oldKeyId, 'private const string PinnedKeyId = "' + $keyIdLiteral + '";')
$updated = $updated.Replace($oldPublic, 'private const string PinnedPublicKeyXml = "' + $publicXmlLiteral + '";')

if ($updated -eq $source) {
    throw "No change was made to NoteManifestTrust.cs."
}

$tempPath = $trustPath + "." + [Guid]::NewGuid().ToString("N") + ".tmp"
try {
    [System.IO.File]::WriteAllText($tempPath, $updated, [System.Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $tempPath -Destination $trustPath -Force
}
finally {
    try { if ([System.IO.File]::Exists($tempPath)) { [System.IO.File]::Delete($tempPath) } } catch { }
}

Write-Host "Pinned public key '$KeyId' in NoteManifestTrust.cs."
Write-Warning "Only the public key was written. Keep NoteNOW-signing-private.xml outside the repository and never commit it."
Write-Host "Review the diff, commit the key pin, then publish signed envelopes using the matching private key."
