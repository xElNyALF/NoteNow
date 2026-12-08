[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PayloadPath,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$KeyId,

    [Parameter(Mandatory = $true)]
    [long]$Sequence,

    [string]$PrivateKeyPath
)

$ErrorActionPreference = "Stop"

if ($Sequence -lt 1) {
    throw "Sequence must be a positive integer."
}
if ($KeyId -notmatch '^[A-Za-z0-9._-]{1,64}
if (-not [System.IO.File]::Exists($PayloadPath)) {
    throw "Payload file does not exist: $PayloadPath"
}

$payloadFull = [System.IO.Path]::GetFullPath($PayloadPath)
$outputFull = [System.IO.Path]::GetFullPath($OutputPath)
if ($payloadFull.Equals($outputFull, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output envelope must not overwrite the signed payload."
}

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$repoPrefix = $repoRoot.TrimEnd('\') + '\'
if (-not [string]::IsNullOrWhiteSpace($PrivateKeyPath)) {
    $privatePathFull = [System.IO.Path]::GetFullPath($PrivateKeyPath)
    if ($privatePathFull.StartsWith($repoPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Private key files must be stored outside the NoteNOW repository."
    }
}

$privateKeyXml = $env:NOTENOW_SIGNING_PRIVATE_KEY
if (-not [string]::IsNullOrWhiteSpace($PrivateKeyPath)) {
    if (-not [System.IO.File]::Exists($PrivateKeyPath)) {
        throw "Private key file does not exist: $PrivateKeyPath"
    }
    $privateKeyXml = [System.IO.File]::ReadAllText($PrivateKeyPath)
}

if ([string]::IsNullOrWhiteSpace($privateKeyXml)) {
    throw "Provide a private key file or set NOTENOW_SIGNING_PRIVATE_KEY in the process environment."
}

$payload = [System.IO.File]::ReadAllBytes($payloadFull)
if ($payload.Length -eq 0 -or $payload.Length -gt 8MB) {
    throw "Payload must be between 1 byte and 8 MiB."
}

$rsa = [System.Security.Cryptography.RSACryptoServiceProvider]::new(3072)
try {
    $rsa.PersistKeyInCsp = $false
    $rsa.FromXmlString($privateKeyXml)
    if ($rsa.KeySize -lt 2048) {
        throw "Signing key must be at least RSA-2048."
    }

    $sha256Oid = [System.Security.Cryptography.CryptoConfig]::MapNameToOID("SHA256")
    $signature = $rsa.SignData($payload, $sha256Oid)
}
finally {
    $rsa.Dispose()
}

$envelope = [ordered]@{
    schemaVersion = 1
    algorithm = "rsa-pkcs1-sha256"
    keyId = $KeyId
    sequence = $Sequence
    payload = [Convert]::ToBase64String($payload)
    signature = [Convert]::ToBase64String($signature)
}

$outputDirectory = [System.IO.Path]::GetDirectoryName($outputFull)
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
    [System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
}

$json = ConvertTo-Json -InputObject $envelope -Depth 4
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)
[System.IO.File]::WriteAllText($outputFull, $json, $utf8NoBom)

Write-Host "Signed NoteNOW manifest written: $outputFull"
Write-Host "Key ID: $KeyId"
Write-Host "Sequence: $Sequence"
Write-Host "Payload bytes: $($payload.Length)"
Write-Warning "The signature authenticates this exact payload byte sequence. Do not edit or reformat the payload after signing."
) {
    throw "Key ID must contain 1-64 letters, digits, dots, underscores, or hyphens."
}

if (-not [System.IO.File]::Exists($PayloadPath)) {
    throw "Payload file does not exist: $PayloadPath"
}

$payloadFull = [System.IO.Path]::GetFullPath($PayloadPath)
$outputFull = [System.IO.Path]::GetFullPath($OutputPath)
if ($payloadFull.Equals($outputFull, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output envelope must not overwrite the signed payload."
}

$privateKeyXml = $env:NOTENOW_SIGNING_PRIVATE_KEY
if (-not [string]::IsNullOrWhiteSpace($PrivateKeyPath)) {
    if (-not [System.IO.File]::Exists($PrivateKeyPath)) {
        throw "Private key file does not exist: $PrivateKeyPath"
    }
    $privateKeyXml = [System.IO.File]::ReadAllText($PrivateKeyPath)
}

if ([string]::IsNullOrWhiteSpace($privateKeyXml)) {
    throw "Provide a private key file or set NOTENOW_SIGNING_PRIVATE_KEY in the process environment."
}

$payload = [System.IO.File]::ReadAllBytes($payloadFull)
if ($payload.Length -eq 0 -or $payload.Length -gt 8MB) {
    throw "Payload must be between 1 byte and 8 MiB."
}

$rsa = [System.Security.Cryptography.RSACryptoServiceProvider]::new(3072)
try {
    $rsa.PersistKeyInCsp = $false
    $rsa.FromXmlString($privateKeyXml)
    if ($rsa.KeySize -lt 2048) {
        throw "Signing key must be at least RSA-2048."
    }

    $sha256Oid = [System.Security.Cryptography.CryptoConfig]::MapNameToOID("SHA256")
    $signature = $rsa.SignData($payload, $sha256Oid)
}
finally {
    $rsa.Dispose()
}

$envelope = [ordered]@{
    schemaVersion = 1
    algorithm = "rsa-pkcs1-sha256"
    keyId = $KeyId
    sequence = $Sequence
    payload = [Convert]::ToBase64String($payload)
    signature = [Convert]::ToBase64String($signature)
}

$outputDirectory = [System.IO.Path]::GetDirectoryName($outputFull)
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
    [System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
}

$json = ConvertTo-Json -InputObject $envelope -Depth 4
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($outputFull, $json, $utf8NoBom)

Write-Host "Signed NoteNOW manifest written: $outputFull"
Write-Host "Key ID: $KeyId"
Write-Host "Sequence: $Sequence"
Write-Host "Payload bytes: $($payload.Length)"
Write-Warning "The signature authenticates this exact payload byte sequence. Do not edit or reformat the payload after signing."
