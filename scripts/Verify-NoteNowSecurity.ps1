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

$legacyUiBranding = @(
    'MessageBox\.Show\([^\r\n]*"SalsaNOW"',
    'WelcomeTitle\s*=\s*"SalsaNOW"',
    'SalsaNOWWelcome\.shown',
    'SalsaNOW-fta-'
)
foreach ($file in $sourceFiles) {
    $content = Get-Content -LiteralPath $file.FullName -Raw
    foreach ($pattern in $legacyUiBranding) {
        if ($content -match $pattern) {
            $violations.Add("Legacy SalsaNOW UI/temp-file branding remains in $($file.FullName)")
        }
    }
}

$programPath = Join-Path $sourceRoot "Program.cs"
$program = Get-Content -LiteralPath $programPath -Raw
if ($program -match 'catch\s*\{\s*return\s+true\s*;') {
    $violations.Add("The single-instance safety lock must fail closed when lock acquisition throws.")
}
if ($program -notmatch 'fail closed when session exclusivity is unknown') {
    $violations.Add("The single-instance safety lock fail-closed guard is missing.")
}
$diagnosticsIndex = $program.IndexOf('"--diagnostics"', [StringComparison]::Ordinal)
$selfTestIndex = $program.IndexOf('"--self-test"', [StringComparison]::Ordinal)
$environmentGuardIndex = $program.IndexOf('if (!Directory.Exists(@"C:\Asgard"))', [StringComparison]::Ordinal)
$launchGateIndex = $program.IndexOf('NoteExecutionPolicy.AllowRemoteCatalogLaunch = allowRemoteAppLaunch;', [StringComparison]::Ordinal)
$customizationFlagIndex = $program.IndexOf('"--enable-system-customization"', [StringComparison]::Ordinal)
$confirmationIndex = $program.IndexOf('Console.Write("Type APPLY to continue: ");', [StringComparison]::Ordinal)
$safeModeIndex = $program.IndexOf('if (!enableSystemCustomization)', [StringComparison]::Ordinal)
$startupIndex = $program.IndexOf('await Startup();', [StringComparison]::Ordinal)

if ($diagnosticsIndex -lt 0 -or $selfTestIndex -lt 0 -or $environmentGuardIndex -lt 0 -or $launchGateIndex -lt 0 -or $customizationFlagIndex -lt 0 -or $confirmationIndex -lt 0 -or $safeModeIndex -lt 0 -or $startupIndex -lt 0) {
    $violations.Add("Startup preflight, explicit launch policy, or GeForce NOW environment guard is missing.")
}
elseif (-not ($diagnosticsIndex -lt $environmentGuardIndex -and $selfTestIndex -lt $environmentGuardIndex -and $safeModeIndex -lt $environmentGuardIndex -and $customizationFlagIndex -lt $confirmationIndex -and $confirmationIndex -lt $startupIndex)) {
    $violations.Add("Safe mode, diagnostics, self-tests, and APPLY confirmation must precede system-customization startup.")
}

$blockedRuntimePatterns = @(
    @{ Name = "Steam overlay / process environment module"; Pattern = '\bSteamDetach\b' },
    @{ Name = "legacy Steam proxy manager"; Pattern = '\bSteamManager\b' },
    @{ Name = "legacy SalsaSteam launcher"; Pattern = '\bSalsaSteamLauncher\b|\bSalsaSteamRevert\b' },
    @{ Name = "process memory modification / injection API"; Pattern = '\b(?:OpenProcess|WriteProcessMemory|CreateRemoteThread|VirtualProtect|SuspendThread|ResumeThread)\s*\(' }
)
foreach ($file in $sourceFiles) {
    $content = Get-Content -LiteralPath $file.FullName -Raw
    foreach ($rule in $blockedRuntimePatterns) {
        if ($content -match $rule.Pattern) {
            $violations.Add("$($rule.Name) is present in active NoteNOW source: $($file.FullName)")
        }
    }
}

$launcherPath = Join-Path $sourceRoot "Core\NoteProcessLauncher.cs"
$executionPolicyPath = Join-Path $sourceRoot "Core\NoteExecutionPolicy.cs"
foreach ($path in @($launcherPath, $executionPolicyPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        $violations.Add("Required safe process / launch policy component is missing: $path")
    }
}
$project = Get-Content -LiteralPath $projectPath -Raw
foreach ($legacyType in @("SteamDetach", "SteamManager", "SalsaSteamLauncher", "SalsaSteamRevert")) {
    if ($project -match [regex]::Escape($legacyType)) {
        $violations.Add("Legacy Steam component is still included in the NoteNOW project: $legacyType")
    }
}
$autoPersistPath = Join-Path $sourceRoot "PersistTasks\AutoPersist.cs"
$autoPersist = Get-Content -LiteralPath $autoPersistPath -Raw
if ($autoPersist -match 'reg\.exe[\s\S]{0,120}import|Arguments\s*=\s*[^\r\n]*import') {
    $violations.Add("Automatic registry import is not permitted in the active NoteNOW persistence module.")
}
if ($autoPersist -match 'SetupGameSavesAsync|mklink\s+/J|rmdir\s+/s\s+/q') {
    $violations.Add("Unreviewed remote game-save junction operations are present in NoteNOW persistence.")
}
if ($autoPersist -notmatch 'HKEY_CURRENT_USER|HKCU') {
    $violations.Add("Registry backups must be restricted to the current user's HKCU hive.")
}
if ($autoPersist -notmatch 'GetSafeFileName' -or $autoPersist -notmatch 'GetSafeChildPath') {
    $violations.Add("Registry backup filenames and destinations must be validated.")
}
if ($program -match 'ApplyCustomRegistryFiles|SetupGameSavesAsync') {
    $violations.Add("Program startup still calls a disabled remote registry import or game-save junction module.")
}
$registryBackupIndex = $program.IndexOf('await AutoPersist.BackupDesktopRegistry', [StringComparison]::Ordinal)
$environmentChangeIndex = $program.IndexOf('BackgroundTasks.EnvironmentSetup();', [StringComparison]::Ordinal)
if ($registryBackupIndex -lt 0 -or $environmentChangeIndex -lt 0 -or $registryBackupIndex -gt $environmentChangeIndex) {
    $violations.Add("The initial HKCU registry backup must finish before environment customization.")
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

$integrityPath = Join-Path $sourceRoot "Core\NotePackageIntegrity.cs"
if (-not (Test-Path -LiteralPath $integrityPath -PathType Leaf) -or
    $project -notmatch 'Core\\NotePackageIntegrity\.cs') {
    $violations.Add("The package SHA-256 verifier must be present and included in the project.")
}
else {
    $integrity = Get-Content -LiteralPath $integrityPath -Raw
    if ($integrity -notmatch 'SHA256\.Create\(' -or
        $integrity -notmatch 'DownloadVerifiedToTempAsync' -or
        $integrity -notmatch 'ExtractAndPromoteDirectory' -or
        $integrity -notmatch 'AllowAutoRedirect\s*=\s*false' -or
        $integrity -notmatch 'MaxPackageDownloadBytes' -or
        $integrity -notmatch 'RequireHttpsUri\(response\.ResponseUri') {
        $violations.Add("The package integrity verifier is missing bounded HTTPS download, hash, redirect, or staged-extraction safeguards.")
    }
}

$signatureVerifierPath = Join-Path $sourceRoot "Core\NoteSignedManifestVerifier.cs"
if (-not (Test-Path -LiteralPath $signatureVerifierPath -PathType Leaf) -or
    $project -notmatch 'Core\\NoteSignedManifestVerifier\.cs') {
    $violations.Add("The RSA-SHA256 signed manifest verifier must be present and compiled.")
}
else {
    $signatureVerifier = Get-Content -LiteralPath $signatureVerifierPath -Raw
    $zipSafetySource = Get-Content -LiteralPath (Join-Path $sourceRoot "Core\SafeZipExtractor.cs") -Raw
    if ($signatureVerifier -notmatch 'VerifyData\(' -or
        $signatureVerifier -notmatch 'minimumSequence' -or
        $zipSafetySource -notmatch 'NoteSignedManifestVerifier\.RunSelfTests\(') {
        $violations.Add("Signed manifest verification, rollback sequence checks, and self-tests must be present.")
    }
}

$sequenceStorePath = Join-Path $sourceRoot "Core\NoteManifestSequenceStore.cs"
$zipSafetySource = Get-Content -LiteralPath (Join-Path $sourceRoot "Core\SafeZipExtractor.cs") -Raw
if (-not (Test-Path -LiteralPath $sequenceStorePath -PathType Leaf) -or
    $project -notmatch 'Core\\NoteManifestSequenceStore\.cs') {
    $violations.Add("Persistent manifest sequence state must be present and compiled.")
}
else {
    $sequenceStore = Get-Content -LiteralPath $sequenceStorePath -Raw
    if ($sequenceStore -notmatch 'EnsureCanAccept\(' -or
        $sequenceStore -notmatch 'GetMinimumSequence\(' -or
        $sequenceStore -notmatch 'WriteStateAtomically' -or
        $zipSafetySource -notmatch 'NoteManifestSequenceStore\.RunSelfTests\(') {
        $violations.Add("Manifest sequence persistence, rollback checks, and self-tests must be present.")
    }
}

$modelsPath = Join-Path $sourceRoot "Models\NoteModels.cs"
$models = Get-Content -LiteralPath $modelsPath -Raw
if (($models -split 'public string sha256 \{ get; set; \}').Count -lt 4) {
    $violations.Add("Apps, SilentApps, and DesktopInfo must expose SHA-256 package fields.")
}

if ($program -notmatch 'NotePackageIntegrity\.RunSelfTests\(' -and
    (Get-Content -LiteralPath (Join-Path $sourceRoot "Core\SafeZipExtractor.cs") -Raw) -notmatch 'NotePackageIntegrity\.RunSelfTests\(') {
    $violations.Add("The integrity verifier self-tests must be part of --self-test.")
}

if ($program -match 'DotNetInstaller\.StartDotNetInstallAsync' -or
    $project -match 'InstallTasks\\DotNetInstaller\.cs') {
    $violations.Add("The inherited automatic .NET runtime downloader must remain disabled until package provenance is verified.")
}

$recoveryPath = Join-Path $sourceRoot "Recovery\RecoveryMode.cs"
$recovery = Get-Content -LiteralPath $recoveryPath -Raw
if ($recovery -match 'DownloadFileTaskAsync') {
    $violations.Add("Recovery mode must not directly download executable or archive payloads without package integrity verification.")
}

foreach ($file in $sourceFiles) {
    $content = Get-Content -LiteralPath $file.FullName -Raw
    if ($content -match 'DownloadFileTaskAsync|\bDownloadFile\s*\(|DownloadStringTaskAsync|new\s+WebClient\s*\(') {
        $violations.Add("Uncentralized WebClient or direct download call found in NoteNOW source: $($file.FullName)")
    }

    if ($content -match 'HttpWebRequest|WebRequest\.Create\(' -and
        $file.Name -notin @("NotePackageIntegrity.cs", "NoteSignedManifestCatalog.cs")) {
        $violations.Add("HTTP request creation must stay inside the reviewed HTTPS download clients: $($file.FullName)")
    }
}

$appInstaller = Get-Content -LiteralPath $appInstallerPath -Raw
if ($appInstaller -notmatch 'NormalizeSha256\(item\.sha256' -or
    $appInstaller -notmatch 'DownloadAndSwapAsync\(app\.name, app\.url, appExePath, app\.sha256\)' -or
    $appInstaller -notmatch 'DownloadVerifiedToTempAsync') {
    $violations.Add("Application catalogs must require SHA-256 and verify all downloaded packages before installation.")
}
if ($appInstaller -notmatch 'Package downgrade was rejected' -or
    $appInstaller -notmatch 'localText, versionKey' -or
    $appInstaller -notmatch 'GetVersionKey\(app\.version\) \+ "\|" \+ app\.sha256') {
    $violations.Add("App package update checks must reject downgrades and bind installed markers to SHA-256.")
}

$desktopInstaller = Get-Content -LiteralPath $desktopInstallerPath -Raw
if ($desktopInstaller -notmatch 'NormalizeSha256\(item\.sha256' -or
    $desktopInstaller -notmatch 'DownloadVerifiedToTempAsync' -or
    $desktopInstaller -notmatch 'ExtractAndPromoteDirectory') {
    $violations.Add("Desktop shell packages must be hash-verified and staged before replacement.")
}

if ($desktopInstaller -match 'DefaultWallpaperImage|DownloadBingWallpaper|DownloadWallpaperFile|DownloadStringTaskAsync|DownloadFileTaskAsync|new\s+WebClient') {
    $violations.Add("Desktop personalization must not use inherited unverified image download paths.")
}

$catalogClientPath = Join-Path $sourceRoot "Core\NoteSignedManifestCatalog.cs"
$trustPath = Join-Path $sourceRoot "Core\NoteManifestTrust.cs"
$validatorPath = Join-Path $sourceRoot "Core\NoteCatalogValidators.cs"
foreach ($requiredPath in @($catalogClientPath, $trustPath, $validatorPath)) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        $violations.Add("Signed catalog security component is missing: $requiredPath")
    }
}
if ($project -notmatch 'Core\\NoteSignedManifestCatalog\.cs' -or
    $project -notmatch 'Core\\NoteManifestTrust\.cs' -or
    $project -notmatch 'Core\\NoteCatalogValidators\.cs') {
    $violations.Add("Signed catalog components must be compiled into NoteNOW.")
}
else {
    $catalogClient = Get-Content -LiteralPath $catalogClientPath -Raw
    $trust = Get-Content -LiteralPath $trustPath -Raw
    $validators = Get-Content -LiteralPath $validatorPath -Raw
    if ($catalogClient -notmatch 'NoteSignedManifestVerifier\.Verify\(' -or
        $catalogClient -notmatch 'SequenceStore\.Commit\(' -or
        $catalogClient -notmatch 'DownloadEnvelopeBytesAsync' -or
        $catalogClient -notmatch 'AllowAutoRedirect\s*=\s*false' -or
        $catalogClient -notmatch 'MaxEnvelopeBytes') {
        $violations.Add("Signed catalog client must verify signatures, persist sequences, and use bounded HTTPS downloads.")
    }
    if ($trust -notmatch 'PinnedKeyId' -or
        $trust -notmatch 'PinnedPublicKeyXml' -or
        $trust -notmatch 'GetPinnedPublicKeys' -or
        $trust -notmatch 'keys\.Add\(PinnedKeyId, PinnedPublicKeyXml\)') {
        $violations.Add("Catalog trust anchors must be compiled and must not trust keys from downloaded manifests.")
    }
    if ($validators -notmatch 'ParseApps\(' -or
        $validators -notmatch 'ParseSilentApps\(' -or
        $validators -notmatch 'ParseDesktopInfo\(' -or
        $validators -notmatch 'ParseRegistryBackupConfig\(' -or
        $validators -notmatch 'ParseRecoveryApps\(') {
        $violations.Add("Signed catalog schemas must be validated before their sequence is committed.")
    }
}

$catalogConsumers = @(
    @{ Path = $appInstallerPath; Required = @('NoteSignedManifestCatalog\.DownloadAndDeserializeAsync', 'NoteCatalogValidators\.ParseApps', 'NoteCatalogValidators\.ParseSilentApps') },
    @{ Path = $desktopInstallerPath; Required = @('NoteSignedManifestCatalog\.DownloadAndDeserializeAsync', 'NoteCatalogValidators\.ParseDesktopInfo') },
    @{ Path = (Join-Path $sourceRoot "PersistTasks\AutoPersist.cs"); Required = @('NoteSignedManifestCatalog\.DownloadAndDeserializeAsync', 'NoteCatalogValidators\.ParseRegistryBackupConfig') },
    @{ Path = $recoveryPath; Required = @('NoteSignedManifestCatalog\.DownloadAndDeserializeAsync', 'NoteCatalogValidators\.ParseRecoveryApps') }
)
foreach ($consumer in $catalogConsumers) {
    $content = Get-Content -LiteralPath $consumer.Path -Raw
    foreach ($pattern in $consumer.Required) {
        if ($content -notmatch $pattern) {
            $violations.Add("Signed catalog consumer integration is missing '$pattern' in $($consumer.Path)")
        }
    }
    if ($consumer.Path -notlike '*DesktopInstaller.cs' -and $content -match 'DownloadStringTaskAsync') {
        $violations.Add("Direct unsigned manifest string download remains in catalog consumer: $($consumer.Path)")
    }
}

$sequenceStoreSource = Get-Content -LiteralPath (Join-Path $sourceRoot "Core\NoteManifestSequenceStore.cs") -Raw
$zipSafetySource = Get-Content -LiteralPath (Join-Path $sourceRoot "Core\SafeZipExtractor.cs") -Raw

$pathsSource = Get-Content -LiteralPath (Join-Path $sourceRoot "Core\NoteNowPaths.cs") -Raw
if ($pathsSource -notmatch 'ReservedInstallEntries' -or
    $pathsSource -notmatch 'GetSafeInstallDirectoryPath' -or
    $pathsSource -notmatch 'GetSafeInstallRootFilePath' -or
    $zipSafetySource -notmatch 'GetSafeInstallDirectoryPath\(testRoot, "State"' -or
    $zipSafetySource -notmatch 'GetSafeInstallRootFilePath\(testRoot, "NoteNOW\.exe"') {
    $violations.Add("Reserved NoteNOW root paths must be rejected and covered by --self-test.")
}

$installPathConsumers = @(
    @{ Path = $appInstallerPath; Required = @('GetSafeInstallDirectoryPath\(globalDirectory, app\.name', 'GetSafeInstallRootFilePath\(globalDirectory, app\.exeName') },
    @{ Path = $desktopInstallerPath; Required = @('GetSafeInstallDirectoryPath\(globalDirectory, desktop\.name') },
    @{ Path = $recoveryPath; Required = @('GetSafeInstallDirectoryPath\(globalDirectory, app\.name', 'GetSafeInstallRootFilePath\(globalDirectory, app\.exeName') }
)
foreach ($consumer in $installPathConsumers) {
    $content = Get-Content -LiteralPath $consumer.Path -Raw
    foreach ($pattern in $consumer.Required) {
        if ($content -notmatch $pattern) {
            $violations.Add("Catalog installer does not protect reserved NoteNOW paths: $($consumer.Path)")
        }
    }
}

$backgroundTasksPath = Join-Path $sourceRoot "Background\BackgroundTasks.cs"
$backgroundTasks = Get-Content -LiteralPath $backgroundTasksPath -Raw
if ($backgroundTasks -match 'StartEacWatcherAsync|StartTerminateGFNExplorerShellAsync|StartBrickPreventionAsync|EasyAntiCheat|localconfig\.vdf|Process\.Kill\(' -or
    $program -match 'StartEacWatcherAsync\(|StartTerminateGFNExplorerShellAsync\(|StartBrickPreventionAsync\(') {
    $violations.Add("Legacy background tasks must not kill anti-cheat / Steam processes, delete Steam config, or close the default GFN shell.")
}

if ($backgroundTasks -notmatch 'File\.Exists\(Path\.Combine\(dotnetRoot, "dotnet\.exe"\)\)' -or
    $backgroundTasks -notmatch 'Path\.Combine\(powershellRoot, "pwsh\.exe"\)' -or
    $backgroundTasks -notmatch 'Path\.Combine\(powershellRoot, "powershell\.exe"\)' -or
    $backgroundTasks -notmatch 'string\.IsNullOrWhiteSpace\(processDotnetRoot\)' -or
    $backgroundTasks -notmatch 'string\.IsNullOrWhiteSpace\(processPowerShellRoot\)') {
    $violations.Add("Environment setup must require installed .NET / PowerShell executables and preserve existing environment roots.")
}

$nvidiaSource = Get-Content -LiteralPath (Join-Path $sourceRoot "Nvidia\NvidiaManager.cs") -Raw
if ($nvidiaSource -match 'RestoreAllDefaults|DRS_RestoreAllDefaults' -or
    $nvidiaSource -notmatch 'SetMaximumPerformancePowerMode') {
    $violations.Add("NVIDIA integration must change only the requested power-management setting and must not reset user driver profiles.")
}
if ($catalogClient -notmatch 'parseAndValidate\(payloadJson\)' -or
    $catalogClient -notmatch 'SequenceStore\.Commit\(' -or
    $zipSafetySource -notmatch 'NoteSignedManifestCatalog\.RunSelfTests\(' -or
    $zipSafetySource -notmatch 'NoteCatalogValidators\.RunSelfTests\(') {
    $violations.Add("Signed catalogs must validate their payload before committing anti-rollback sequence state and include parser tests.")
}

$keyGeneratorPath = Join-Path $repoRoot "scripts\New-NoteNowSigningKey.ps1"
$manifestSignerPath = Join-Path $repoRoot "scripts\New-NoteNowSignedManifest.ps1"
$publicKeyPinPath = Join-Path $repoRoot "scripts\Pin-NoteNowPublicKey.ps1"
$signingTestPath = Join-Path $repoRoot "scripts\Test-NoteNowSigningTools.ps1"
foreach ($scriptPath in @($keyGeneratorPath, $manifestSignerPath, $publicKeyPinPath, $signingTestPath)) {
    if (-not (Test-Path -LiteralPath $scriptPath -PathType Leaf)) {
        $violations.Add("Required manifest signing script is missing: $scriptPath")
        continue
    }

    $tokens = $null
    $parseErrors = $null
    [System.Management.Automation.Language.Parser]::ParseFile(
        $scriptPath,
        [ref]$tokens,
        [ref]$parseErrors
    ) | Out-Null

    if ($parseErrors.Count -gt 0) {
        $violations.Add("PowerShell syntax errors found in signing script: $scriptPath")
    }
}

$keyGenerator = Get-Content -LiteralPath $keyGeneratorPath -Raw
if ($keyGenerator -notmatch 'RSACryptoServiceProvider\]::new\(3072\)' -or
    $keyGenerator -notmatch 'SetAccessRuleProtection' -or
    $keyGenerator -notmatch 'Signing key material must be stored outside the NoteNOW repository') {
    $violations.Add("Signing key generation must create RSA-3072 keys outside the repository with restricted ACLs.")
}

$manifestSigner = Get-Content -LiteralPath $manifestSignerPath -Raw
if ($manifestSigner -notmatch 'SignData\(\$payload' -or
    $manifestSigner -notmatch 'NOTENOW_SIGNING_PRIVATE_KEY' -or
    $manifestSigner -notmatch 'Private key files must be stored outside the NoteNOW repository') {
    $violations.Add("Manifest signing must use the protected private-key input and preserve private-key separation.")
}

$publicKeyPin = Get-Content -LiteralPath $publicKeyPinPath -Raw
if ($publicKeyPin -notmatch 'ToXmlString\(\$false\)' -or
    $publicKeyPin -notmatch 'Private RSA key material' -or
    $publicKeyPin -notmatch 'PinnedPublicKeyXml') {
    $violations.Add("Public-key pinning must export only public XML and reject private-key material.")
}

$signingTest = Get-Content -LiteralPath $signingTestPath -Raw
if ($signingTest -notmatch 'Pin-NoteNowPublicKey\.ps1' -or
    $signingTest -notmatch 'privateKeyRejected' -or
    $signingTest -notmatch 'ci-pinned-key') {
    $violations.Add("Signing integration tests must cover public-key pinning and private-key rejection.")
}


if ($violations.Count -gt 0) {
    $details = "NoteNOW source safety checks failed:" + [Environment]::NewLine + " - " +
        ($violations -join ([Environment]::NewLine + " - "))
    Write-Error $details
    exit 1
}

Write-Host "NoteNOW source safety checks passed ($($sourceFiles.Count) C# files checked)." -ForegroundColor Green
