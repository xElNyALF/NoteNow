# Changelog

All notable NoteNOW changes are recorded here. This project is still in Phase 0; no general-purpose release is available.

## Unreleased — 2026-12-07

### Added
- NoteNOW-specific runtime paths, diagnostics, and safe startup gating.
- SHA-256 checks for application, silent-application, and desktop-shell downloads.
- Temporary staging and replacement for verified executable and ZIP packages.
- RSA/SHA-256 signed-manifest verifier with key-ID allowlisting and sequence-floor checks.
- Persistent per-catalog manifest sequence and payload-digest state to reject rollback and sequence reuse with changed content.
- Self-tests for hash matching, signature verification, manifest tampering, unknown keys, stale sequences, and corrupt state files.
- Local RSA-3072 key-generation and signed-manifest creation scripts.
- Windows CI checks for source safety and PowerShell signing-script syntax.

### Changed
- Single-instance session lock now fails closed if the lock cannot be acquired or checked.
- NoteNOW visible UI labels and temporary-file prefixes replace remaining SalsaNOW product labels.
- Package version markers now include SHA-256 and reject package downgrades.
- Build metadata no longer references the missing upstream temporary ClickOnce signing key.

### Disabled pending review
- Automatic deletion of local silent-app files based on remote catalog contents.
- Recovery-mode Explorer++ and System Informer downloads.
- Automatic .NET runtime downloads inherited from SalsaNOW.
- Remote registry-file imports and game-save junction operations.
- Steam overlay injection and proxy-bypass components.

### Still pending
- Pin a production signing public key and integrate signed manifests into all installers.
- Persist the highest accepted manifest sequence across restarts.
- Replace upstream mutable catalogs with NoteNOW-controlled, reviewed catalogs.
- Complete runtime tests in a disposable supported session.
- Implement a tested installer, uninstaller, upgrade, and rollback flow.
- Complete the release-specific license and dependency audit.
