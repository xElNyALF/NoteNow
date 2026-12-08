$ErrorActionPreference = "Stop"

if (-not $env:RUNNER_TEMP) {
    throw "RUNNER_TEMP is required for the signing-tools integration test."
}

$testRoot = Join-Path $env:RUNNER_TEMP ("NoteNOW-Signing-Smoke-" + [Guid]::NewGuid().ToString("N"))
$keyDirectory = Join-Path $testRoot "keys"
$payloadPath = Join-Path $testRoot "manifest-payload.json"
$envelopePath = Join-Path $testRoot "manifest-envelope.json"
$privateKeyPath = Join-Path $keyDirectory "NoteNOW-signing-private.xml"
$publicKeyPath = Join-Path $keyDirectory "NoteNOW-signing-public.xml"
$previousSecret = $env:NOTENOW_SIGNING_PRIVATE_KEY

try {
    New-Item -ItemType Directory -Path $testRoot | Out-Null
    [System.IO.File]::WriteAllText(
        $payloadPath,
        '{"catalogVersion":1,"packages":[]}',
        [System.Text.UTF8Encoding]::new($false)
    )

    & (Join-Path $PSScriptRoot "New-NoteNowSigningKey.ps1") -OutputDirectory $keyDirectory
    if (-not (Test-Path -LiteralPath $privateKeyPath) -or
        -not (Test-Path -LiteralPath $publicKeyPath)) {
        throw "Signing key generator did not create both key files."
    }

    $env:NOTENOW_SIGNING_PRIVATE_KEY = [System.IO.File]::ReadAllText($privateKeyPath)
    & (Join-Path $PSScriptRoot "New-NoteNowSignedManifest.ps1") -PayloadPath $payloadPath -OutputPath $envelopePath -KeyId "ci-smoke-key" -Sequence 1

    if (-not (Test-Path -LiteralPath $envelopePath)) {
        throw "Signed manifest script did not create an envelope."
    }

    $envelope = Get-Content -LiteralPath $envelopePath -Raw | ConvertFrom-Json
    if ($envelope.schemaVersion -ne 1 -or
        $envelope.algorithm -ne "rsa-pkcs1-sha256" -or
        $envelope.keyId -ne "ci-smoke-key" -or
        $envelope.sequence -ne 1) {
        throw "Signed manifest envelope metadata is incorrect."
    }

    $publicXml = [System.IO.File]::ReadAllText($publicKeyPath)
    $payloadBytes = [Convert]::FromBase64String($envelope.payload)
    $signatureBytes = [Convert]::FromBase64String($envelope.signature)
    $rsa = [System.Security.Cryptography.RSACryptoServiceProvider]::new()
    try {
        $rsa.PersistKeyInCsp = $false
        $rsa.FromXmlString($publicXml)
        $sha256Oid = [System.Security.Cryptography.CryptoConfig]::MapNameToOID("SHA256")

        if (-not $rsa.VerifyData($payloadBytes, $sha256Oid, $signatureBytes)) {
            throw "Generated manifest signature could not be verified with its public key."
        }

        $tampered = [System.Text.Encoding]::UTF8.GetBytes('{"catalogVersion":2}')
        if ($rsa.VerifyData($tampered, $sha256Oid, $signatureBytes)) {
            throw "Tampered payload unexpectedly passed signature verification."
        }
    }
    finally {
        $rsa.Dispose()
    }

    Write-Host "NoteNOW signing-tools integration test passed." -ForegroundColor Green
}
finally {
    $env:NOTENOW_SIGNING_PRIVATE_KEY = $previousSecret
    try {
        if (Test-Path -LiteralPath $testRoot) {
            Remove-Item -LiteralPath $testRoot -Recurse -Force
        }
    }
    catch {
        Write-Warning ("Could not fully clean signing smoke-test directory: " + $_.Exception.Message)
    }
}
