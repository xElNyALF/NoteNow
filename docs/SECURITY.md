# Security review

NoteNOW is an experimental fork and is **not ready for production use or public binary distribution**.

## Fixed in Phase 0

The inherited startup code previously assigned a process-wide `ServicePointManager.ServerCertificateValidationCallback` that accepted every server certificate. That disabled normal TLS certificate validation for .NET networking using the callback.

The callback has been removed from `NoteNOW/Program.cs` on the `notenow/phase-0` branch. The application now relies on the default .NET / Windows certificate-chain and hostname validation behavior.

This is a source-level correction. A successful build and runtime test rejecting invalid certificates have **not yet been completed**.

## Crash-report privacy

The inherited crash handler automatically uploaded the local log history and fatal error details to `paste.rs` without first asking the user. NoteNOW now shows a local fatal-error dialog instead and does not transmit crash logs automatically.

A future support-upload feature must be explicit opt-in, show exactly what will be shared, and allow the user to review the data first.

## Remaining network and supply-chain review

The application now routes its app, silent-app, desktop-shell, registry-backup, and recovery catalogs through a common signed-manifest client. It still uses inherited external endpoints and has no production public key pinned. Before NoteNOW distributes binaries, we must:

- Inventory each outbound endpoint and its owner.
- Move project-controlled manifests to infrastructure controlled by NoteNOW, without silently relying on SalsaNOW's servers.
- Require HTTPS and normal certificate validation for every download.
- Keep signed-manifest verification and SHA-256 package verification enabled for every executable and archive payload.
- Validate archive contents and extraction destinations.
- Define safe behavior when manifests are missing, malformed, stale, or unavailable.
- Avoid sending crash logs to a third-party service without clear user notice and consent.

## System-impact review

The inherited application changes registry settings, manages processes, installs files, and configures Steam / desktop behavior. These operations need documented scopes, backups, explicit error handling, and tested recovery paths.

See [EXTERNAL_RESOURCES.md](EXTERNAL_RESOURCES.md) for the initial static endpoint inventory.

## Explicit system-customization opt-in

A normal launch is safe mode and does not start installations, registry updates, desktop changes, or background services. The full workflow requires `--enable-system-customization` and a typed `APPLY` confirmation before `Startup` or other customization tasks run. CI verifies this ordering.

## Startup preflight

The `--diagnostics` mode is read-only. The application checks for its GeForce NOW marker before starting the Steam overlay watchers, so launching it outside the supported session does not start those background monitors. CI runs a diagnostics smoke test after building.

## Manifest and archive validation

Application and desktop catalog entries are validated before a filesystem path is derived or an existing install is cleaned up. Download URLs must be absolute HTTPS URLs without user information or custom ports. ZIP extraction is centralized in `SafeZipExtractor`, which rejects path traversal, rooted paths, alternate data streams, symbolic links, duplicate destinations, and oversized archives. The CI workflow executes `--self-test` against valid and intentionally hostile archive examples.

These controls reduce common archive and path-handling risks; they do not authenticate the remote publisher or prove that downloaded binaries are safe.

## Package integrity gate

Every app, silent-app, and desktop-shell catalog entry must now provide a 64-character hexadecimal `sha256` value. NoteNOW verifies the downloaded bytes before promoting an executable or extracting an archive. ZIP packages are extracted into a staging directory and only promoted after extraction succeeds. Existing app directories are preserved until the staged replacement is ready.

The automatic cleanup pass that deleted files absent from a remote silent-app catalog has been removed. Recovery-mode downloads of Explorer++ and System Informer are disabled until they can use the same verified package pipeline. The inherited automatic .NET runtime downloader is excluded from the active build.

**Trust boundary:** a SHA-256 value from the same unsigned server as the package is not publisher authentication. It detects accidental corruption and mismatched downloads, but a compromised manifest host could replace both the package and its digest.

The RSA/SHA-256 verifier and common signed-catalog client are implemented and self-tested. The client is now wired into app, silent-app, desktop-shell, registry-backup, and recovery consumers. Catalog payloads are parsed and schema-validated before their sequence and payload digest are committed to the local anti-rollback store. The compiled `NoteManifestTrust` allowlist is intentionally empty until a production public key is reviewed and pinned. As a result, remote catalog operations fail closed today; they do not fall back to unsigned upstream JSON. Local RSA-3072 key-generation and manifest-signing scripts are available under `scripts/`, and Windows CI exercises them. No private key is stored in this repository.

Before public binary distribution, the maintainer must pin the reviewed production public key, publish signed catalog envelopes using that key, and test key rotation, revocation, persistent anti-rollback state, and release provenance. The current local sequence store is a rollback guard for normal upgrades, not protection against a local administrator deleting or replacing the state file.

Legacy catalogs without a valid `sha256` field fail closed. There is no automatic fallback to unverified downloads.


## Automated source checks

The Windows CI workflow runs `scripts/Verify-NoteNowSecurity.ps1` before compilation. It checks for regressions such as accept-all TLS callbacks, automatic paste.rs log uploads, legacy install-root references, the old directory manifest, and uncentralized SalsaNOW endpoint URLs.

These checks are guardrails, not a substitute for a full security audit or runtime testing.

## Registry and game-save operations

NoteNOW no longer downloads or imports registry files from the upstream `RegistryFiles.json` manifest. Its remaining registry persistence module exports validated HKCU keys to local backup files, does not auto-import backups, and must complete an initial export before the customization workflow proceeds. Registry-file imports from remote manifests are disabled.

The inherited game-save junction workflow was also removed from the active build because its remote path manifest could trigger recursive directory deletion followed by junction creation. It must be redesigned around a NoteNOW-owned per-path allowlist and a reversible migration before it can return.

## Disabled inherited Steam components

The active NoteNOW project excludes the inherited Steam proxy-bypass workflow, Steam-specific binary replacement, and overlay process-memory patching/injection code. The project uses a narrow process launcher that does not rewrite child environment variables or modify another process. Steam continues to be managed by its normal supported launcher. The inherited Easy Anti-Cheat termination watcher, Steam `localconfig.vdf` deletion / Steam process-kill behavior, and repeated default GFN shell closure task have also been removed. NoteNOW does not terminate anti-cheat or Steam processes and does not delete the user's Steam configuration to remove launch options. The NVIDIA NVAPI integration no longer calls `NvAPI_DRS_RestoreAllDefaults`; it changes only the global power-management mode and preserves the user's other driver profile settings. Environment setup only adds a managed path when its executable is present, and it preserves existing `DOTNET_ROOT`, `POWERSHELL_ROOT`, and `PATH` choices.

Automatic launching of catalog apps and desktop shells is disabled by default. A user must explicitly pass `--allow-remote-app-launch` after reviewing the catalog and the packages it references.

## Distribution gate

Do not publish NoteNOW binaries until TLS rejection is tested, package manifests are authenticated (not merely hashed), external downloads are integrity-verified, and high-impact system changes have been reviewed.

## Reporting

Until a dedicated security contact is configured, report suspected vulnerabilities privately to the repository owner rather than posting exploit details in public issues.
