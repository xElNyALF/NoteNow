$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$sourceRoot = Join-Path $repoRoot "NoteNOW"
$projectPath = Join-Path $sourceRoot "NoteNOW.csproj"

if (-not (Test-Path -LiteralPath $sourceRoot -PathType Container)) {
    throw "NoteNOW source directory was not found: $sourceRoot"
}
if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
    throw "NoteNOW project file was not found: $projectPath"
}

$rules = @(
    @{
        Name = "accept-all TLS certificate callback"
        Pattern = 'ServerCertificateValidationCallback\s*(?:\+=|=)[\s\S]{0,240}=>\s*true'
    },
    @{
        Name = "automatic crash-log upload endpoint"
        Pattern = 'https?://paste\.rs'
    },
    @{
        Name = "legacy SalsaNOW install root"
        Pattern = 'I:\\Apps\\SalsaNOW'
    },
    @{
        Name = "legacy directory manifest"
        Pattern = 'directory\.json'
    },
    @{
        Name = "legacy settings filename"
        Pattern = 'SalsaNOWSettings\.json'
    },
    @{
        Name = "legacy internal service type"
        Pattern = '\b(?:SalsaLogger|SalsaSettings|SalsaNOWSettingsApply)\b'
    }
)

$violations = [System.Collections.Generic.List[string]]::new()
$sourceFiles = Get-ChildItem -LiteralPath $sourceRoot -Filter "*.cs" -File -Recurse

foreach ($file in $sourceFiles) {
    $content = Get-Content -LiteralPath $file.FullName -Raw

    foreach ($rule in $rules) {
        if ($content -match $rule.Pattern) {
            $violations.Add("$($rule.Name): $($file.FullName)")
        }
    }

    if ($file.Name -ne "NoteNowEndpoints.cs" -and $content -match 'salsanowfiles\.work') {
        $violations.Add("Upstream endpoint is outside NoteNowEndpoints.cs: $($file.FullName)")
    }
}

$programPath = Join-Path $sourceRoot "Program.cs"
$program = Get-Content -LiteralPath $programPath -Raw
$diagnosticsIndex = $program.IndexOf('"--diagnostics"', [StringComparison]::Ordinal)
$environmentGuardIndex = $program.IndexOf('if (!Directory.Exists(@"C:\Asgard"))', [StringComparison]::Ordinal)
$overlayStartIndex = $program.IndexOf("SteamDetach.RemoveSteamEnvironments();", [StringComparison]::Ordinal)

if ($diagnosticsIndex -lt 0 -or $environmentGuardIndex -lt 0 -or $overlayStartIndex -lt 0) {
    $violations.Add("Startup preflight is missing diagnostics or environment-guard code.")
}
elseif (-not ($diagnosticsIndex -lt $environmentGuardIndex -and $environmentGuardIndex -lt $overlayStartIndex)) {
    $violations.Add("Diagnostics and GeForce NOW environment checks must precede Steam overlay monitoring.")
}

$zipExtractorPath = Join-Path $sourceRoot "Core\SafeZipExtractor.cs"
if (-not (Test-Path -LiteralPath $zipExtractorPath -PathType Leaf)) {
    $violations.Add("SafeZipExtractor.cs is missing.")
}
foreach ($file in $sourceFiles) {
    $content = Get-Content -LiteralPath $file.FullName -Raw
    if ($content -match 'ZipFile\.ExtractToDirectory') {
        $violations.Add("Direct ZIP extraction bypasses SafeZipExtractor: $($file.FullName)")
    }
}
$appInstallerPath = Join-Path $sourceRoot "InstallTasks\AppInstaller.cs"
$desktopInstallerPath = Join-Path $sourceRoot "InstallTasks\DesktopInstaller.cs"
foreach ($path in @($appInstallerPath, $desktopInstallerPath)) {
    $content = Get-Content -LiteralPath $path -Raw
    if ($content -notmatch 'GetSafeFileName' -or $content -notmatch 'RequireHttpsUri') {
        $violations.Add("Manifest path / HTTPS validation is missing in $path")
    }
}

$project = Get-Content -LiteralPath $projectPath -Raw
if ($project -notmatch '<RootNamespace>NoteNOW</RootNamespace>') {
    $violations.Add("RootNamespace must be NoteNOW.")
}
if ($project -notmatch '<AssemblyName>NoteNOW</AssemblyName>') {
    $violations.Add("AssemblyName must be NoteNOW.")
}

if ($violations.Count -gt 0) {
    $details = "NoteNOW source safety checks failed:" + [Environment]::NewLine + " - " +
        ($violations -join ([Environment]::NewLine + " - "))
    Write-Error $details
    exit 1
}

Write-Host "NoteNOW source safety checks passed ($($sourceFiles.Count) C# files checked)." -ForegroundColor Green
