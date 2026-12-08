# NoteNOW development plan

## Phase 0 — Fork preparation

- [x] Create the public fork and preserve upstream history.
- [x] Create the `notenow/phase-0` working branch.
- [x] Replace the upstream-facing README with NoteNOW project documentation.
- [ ] Record the exact upstream baseline commit.
- [x] Add Windows GitHub Actions build validation; the first Release build produced `NoteNOW.exe` successfully.
- [ ] Reproduce the build on the maintainer's workstation.
- [x] Add NoteNOW-owned install-root resolution and stop requesting the upstream directory manifest.
- [x] Add read-only `--diagnostics` preflight and verify the GFN marker before starting overlay monitors.
- [x] Inventory runtime dependencies, downloaded payloads, and external endpoints.
- [x] Remove the global accept-all TLS certificate callback.
- [x] Disable automatic crash-log uploads; fatal errors are now shown locally.
- [x] Add an initial inventory of inherited external services and download endpoints.
- [x] Centralize SalsaNOW compatibility URLs in `NoteNowEndpoints`.
- [x] Add safe ZIP extraction and validate remote manifest paths and HTTPS URLs.
- [x] Add automated ZIP/path/URL self-tests to Windows CI.
- [x] Require a SHA-256 digest for app, silent-app, and desktop-shell package entries.
- [x] Verify downloaded bytes before executable promotion or ZIP extraction.
- [x] Stage archive updates and preserve the existing directory until the replacement is ready.
- [x] Remove automatic deletion of silent-app files based on a remote catalog.
- [x] Disable recovery payload downloads and the inherited automatic .NET runtime downloader pending verified package provenance.
- [x] Add SHA-256 known-answer and mismatch self-tests to `--self-test`.
- [x] Test signing, public-key pinning, and private-key rejection in the Windows CI integration test.
- [x] Reject catalog paths that collide with reserved NoteNOW installation directories or files.
- [x] Implement a generic RSA/SHA-256 signed-manifest verifier with key-ID allowlisting and sequence-floor checks.
- [x] Add signed-manifest tests for valid signatures, tampering, unknown keys, and stale sequence values.
- [x] Add a local RSA-3072 key generator that writes outside the repository and restricts private-key ACLs.
- [x] Add an RSA/SHA-256 manifest-signing script that accepts a local key file or protected Actions secret.
- [x] Add a public-key pinning script that accepts only public RSA XML and rejects private key material.
- [x] Parse and audit the signing scripts in Windows CI.
- [x] Persist each catalog's accepted manifest sequence and payload digest atomically.
- [x] Reject older manifest sequences and changed payloads that reuse an accepted sequence.
- [x] Test state persistence, idempotent replay, rollback rejection, and corrupt state handling.


- [ ] Generate and pin the NoteNOW production public key; keep its private key outside the repository. Remote catalogs remain disabled until this is done.
- [x] Connect signed-manifest verification to app, silent-app, desktop-shell, registry-backup, and recovery catalog consumers.
- [x] Persist per-catalog manifest sequence and payload digests across application restarts.
- [x] Validate catalog schemas before committing their accepted sequence.

- [ ] Generate and pin the NoteNOW production public key; the compiled allowlist is deliberately empty until the maintainer supplies a reviewed public key.
- [ ] Publish signed catalogs with the configured key and test key rotation / revocation.
- [ ] Migrate remaining runtime catalogs and assets to NoteNOW-controlled infrastructure.

- [x] Remove inherited Steam overlay memory-hook/injection and Steam proxy-bypass modules from the active NoteNOW build.
- [x] Remove the Easy Anti-Cheat process-termination watcher.
- [x] Remove Steam launch-option detection that deleted localconfig.vdf and killed Steam.
- [x] Disable periodic closure of the default GFN desktop shell until a verified replacement is ready.
- [x] Remove the NVIDIA driver-profile restore-to-defaults call; update only the power-management mode.


- [x] Require explicit opt-in before remote application catalogs can auto-launch a process.
- [x] Make default launch read-only; system customization requires an explicit flag and typed confirmation.
- [x] Disable automatic remote `.reg` imports and recursive game-save junction operations.
- [x] Require a successful local HKCU backup before system customization.
- [ ] Build and runtime-test TLS rejection behavior after the most recent Phase 0 source changes.
- [ ] Complete the remaining network, download-integrity, and system-impact review before distributing builds.

## Phase 1 — Stabilize the inherited application

- Add structured, consistent logging.
- Replace unsafe network defaults with certificate validation and explicit endpoint policies.
- Make background tasks observable and cancellation-aware.
- Add a safe diagnostic / dry-run mode where feasible.
- Document recovery behavior and test rollback paths.

## Phase 2 — Modularize incrementally

Keep the existing .NET Framework 4.8 target initially. Extract cohesive components only after tests and dependency boundaries are understood. Avoid a framework migration during the first stabilization pass.

Proposed logical boundaries:

- Core / configuration
- Windows integration
- GeForce NOW environment detection
- Desktop integration
- Application installation
- Steam integration
- Persistence and backups
- Diagnostics and logging
- Updates
- Recovery

## Phase 3 — Packaging and public beta

- Reproducible release builds.
- Dependency and artifact integrity checks.
- Release notes and upgrade / rollback instructions.
- CI build and test workflow.
- Clear license and third-party notices.

## Working principles

1. Keep upstream history and attribution.
2. Make small commits that can be reviewed and reverted.
3. Do not change system state during ordinary local development tests.
4. Do not distribute a build while a known critical security issue remains unresolved.
5. Mark unverified behavior as unverified; do not claim compatibility without testing.
