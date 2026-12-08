[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $HOME ".notenow\signing")
)

$ErrorActionPreference = "Stop"

if (-not $IsWindows -and $PSVersionTable.PSVersion.Major -ge 6) {
    throw "This key-generation script must run on Windows."
}

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$outputFull = [System.IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$repoPrefix = $repoRoot.TrimEnd('\') + '\'

if ($outputFull.Equals($repoRoot, [StringComparison]::OrdinalIgnoreCase) -or
    $outputFull.StartsWith($repoPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Signing key material must be stored outside the NoteNOW repository."
}

New-Item -ItemType Directory -Path $outputFull -Force | Out-Null
$privatePath = Join-Path $outputFull "NoteNOW-signing-private.xml"
$publicPath = Join-Path $outputFull "NoteNOW-signing-public.xml"

if ((Test-Path -LiteralPath $privatePath) -or (Test-Path -LiteralPath $publicPath)) {
    throw "Signing key files already exist. Refusing to overwrite existing key material."
}

# Restrict the directory before writing any private key bytes.
$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
$acl = [System.Security.AccessControl.DirectorySecurity]::new()
$acl.SetAccessRuleProtection($true, $false)
$acl.SetOwner($identity)
$rule = [System.Security.AccessControl.FileSystemAccessRule]::new(
    $identity,
    [System.Security.AccessControl.FileSystemRights]::FullControl,
    [System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit,
    [System.Security.AccessControl.PropagationFlags]::None,
    [System.Security.AccessControl.AccessControlType]::Allow
)
$acl.AddAccessRule($rule)
Set-Acl -LiteralPath $outputFull -AclObject $acl

$rsa = [System.Security.Cryptography.RSACryptoServiceProvider]::new(3072)
try {
    $rsa.PersistKeyInCsp = $false
    $privateXml = $rsa.ToXmlString($true)
    $publicXml = $rsa.ToXmlString($false)

    [System.IO.File]::WriteAllText($privatePath, $privateXml, [System.Text.Encoding]::ASCII)
    [System.IO.File]::WriteAllText($publicPath, $publicXml, [System.Text.Encoding]::ASCII)
}
finally {
    $rsa.Dispose()
}

# Explicitly protect the private-key file as well, rather than relying only on inheritance.
$privateAcl = Get-Acl -LiteralPath $privatePath
$privateAcl.SetAccessRuleProtection($true, $false)
$privateAcl.SetOwner($identity)
$privateAcl.AddAccessRule($rule)
Set-Acl -LiteralPath $privatePath -AclObject $privateAcl

Write-Host "NoteNOW RSA-3072 signing key pair created."
Write-Host "Public key:  $publicPath"
Write-Host "Private key: $privatePath"
Write-Host ""
Write-Warning "Never commit, upload to an issue, or share the private key."
Write-Host "Add the private XML as a protected GitHub Actions secret named NOTENOW_SIGNING_PRIVATE_KEY."
Write-Host "Share only the public XML when we are ready to pin the trusted key in NoteNOW."
