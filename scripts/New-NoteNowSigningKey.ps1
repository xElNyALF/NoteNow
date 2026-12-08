[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $HOME ".notenow\signing")
)

$ErrorActionPreference = "Stop"

if (-not $IsWindows -and $PSVersionTable.PSVersion.Major -ge 6) {
    throw "This key-generation script must run on Windows."
}

$separator = [System.IO.Path]::DirectorySeparatorChar
$alternateSeparator = [System.IO.Path]::AltDirectorySeparatorChar
$trimChars = [char[]]@($separator, $alternateSeparator)
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..")).TrimEnd($trimChars)
$outputFull = [System.IO.Path]::GetFullPath($OutputDirectory).TrimEnd($trimChars)
$repoPrefix = $repoRoot + $separator

if ($outputFull.Equals([System.IO.Path]::GetPathRoot($outputFull), [StringComparison]::OrdinalIgnoreCase)) {
    throw "Signing key output directory cannot be a filesystem root."
}
if ($outputFull.Equals($repoRoot, [StringComparison]::OrdinalIgnoreCase) -or
    $outputFull.StartsWith($repoPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Signing key material must be stored outside the NoteNOW repository."
}
if (Test-Path -LiteralPath $outputFull) {
    throw "Signing key output directory already exists. Choose a new, empty directory."
}

$parentDirectory = [System.IO.Path]::GetDirectoryName($outputFull)
if (-not [string]::IsNullOrWhiteSpace($parentDirectory)) {
    New-Item -ItemType Directory -Path $parentDirectory -Force | Out-Null
}
New-Item -ItemType Directory -Path $outputFull | Out-Null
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
$privateRule = [System.Security.AccessControl.FileSystemAccessRule]::new(
    $identity,
    [System.Security.AccessControl.FileSystemRights]::FullControl,
    [System.Security.AccessControl.AccessControlType]::Allow
)
$privateAcl.AddAccessRule($privateRule)
Set-Acl -LiteralPath $privatePath -AclObject $privateAcl

Write-Host "NoteNOW RSA-3072 signing key pair created."
Write-Host "Public key:  $publicPath"
Write-Host "Private key: $privatePath"
Write-Host ""
Write-Warning "Never commit, upload to an issue, or share the private key."
Write-Host "Add the private XML as a protected GitHub Actions secret named NOTENOW_SIGNING_PRIVATE_KEY."
Write-Host "Share only the public XML when we are ready to pin the trusted key in NoteNOW."
