# Changelog

All notable NoteNOW changes are recorded here. This project is still in Phase 0; no general-purpose release is available.

## Unreleased — 2026-12-07

### Added
- NoteNOW-specific runtime paths, diagnostics, and safe startup gating.
- SHA-256 checks for application, silent-application, and desktop-shell downloads.
- Temporary staging and replacement for verified executable and ZIP packages.
- RSA/SHA-256 signed-manifest verifier and HTTPS-only signed catalog client with key-ID allowlisting.
- Persistent per-catalog manifest sequence and payload-digest state to reject rollback and sequence reuse with changed content.
- Self-tests for hash matching, signature verification, manifest tampering, unknown keys, stale sequences, corrupt sequence state, and catalog schema validation.
- Local RSA-3072 key-generation, signed-manifest creation, and public-key pinning scripts.
- Signed catalog enforcement for app, silent-app, desktop-shell, registry-backup, and recovery metadata.
- Reserved NoteNOW install-path protections for app, desktop-shell, and recovery catalogs.
- Windows CI checks for source safety, signing-script integration, public-key pinning, and catalog validation.

### Changed
- Single-instance session lock now fails closed if the lock cannot be acquired or checked.
- NoteNOW visible UI labels and temporary-file prefixes replace remaining SalsaNOW product labels.
- Package version markers now include SHA-256 and reject package downgrades.
- Build metadata no longer references the missing upstream temporary ClickOnce signing key.

### Disabled pending review
- Automatic deletion of local silent-app files based on remote catalog contents.
- Recovery-mode Explorer++ and System Informer downloads.
- Easy Anti-Cheat process termination, repeated GFN shell closure, and Steam localconfig.vdf deletion / process termination.
- NVIDIA global profile reset; only the maximum-performance power-management setting is changed, preserving other driver settings.
- Unconditional environment-path changes; NoteNOW now adds only installed .NET / PowerShell executables and preserves existing user / machine roots.
- Automatic .NET runtime downloads inherited from SalsaNOW.
- Remote registry-file imports and game-save junction operations.
- Steam overlay injection and proxy-bypass components.

### Still pending
- Generate and pin the production signing public key; the built-in allowlist currently remains empty and remote catalogs fail closed.
- Publish NoteNOW-controlled signed catalog envelopes and migrate remaining runtime assets off inherited upstream services.
- Complete runtime tests in a disposable supported session.
- Implement a tested installer, uninstaller, upgrade, and rollback flow.
- Complete the release-specific license and dependency audit.
