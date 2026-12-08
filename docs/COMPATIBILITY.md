# Compatibility and migration notes

## Current Phase 0 state

The executable, source namespace, project folder, settings paths, and primary install root now use the NoteNOW identity. The application still consumes upstream catalogs and some mutable payloads, so it is not yet operationally independent.

NoteNOW now resolves its own install root through `NoteNowPaths`:

- `I:\Apps\NoteNOW` when the `I:` drive is available.
- `%LOCALAPPDATA%\NoteNOW` as a local-development fallback.

Settings, Waterfox, TranslucentTB, and the PowerShell directory are resolved beneath that root. The old SalsaNOW directory is not selected automatically and is not copied or deleted.

Some application catalogs and downloadable payloads are still served by the upstream `salsanowfiles.work` infrastructure; see [EXTERNAL_RESOURCES.md](EXTERNAL_RESOURCES.md).

Application, silent-application, and desktop-shell package entries must now contain a valid `sha256` field. The download is verified before an executable is promoted or an archive is extracted. Catalogs that omit the field are rejected; there is no unverified fallback. Because the current compatibility manifests are not cryptographically signed by NoteNOW, this digest requirement is not sufficient publisher authentication for a public release.

The silent-app cleanup routine no longer deletes local files merely because they are absent from a remote catalog. Recovery-mode installers for Explorer++ and System Informer are temporarily disabled. Automatic .NET runtime downloads are also excluded from the active build.


## Disabled remote registry and save-junction behavior

Remote `.reg` file downloads/imports and the inherited cloud-save junction workflow are not active. NoteNOW exports only validated HKCU registry keys into local backups before customization. It does not delete user save directories or replace them with junctions in this alpha.

## Disabled inherited Steam components

The active NoteNOW project no longer compiles the inherited Steam overlay memory-hook/injection module or the legacy Steam proxy-bypass / binary-replacement modules. NoteNOW does not patch another process's memory or replace Steam's installed UI files. Steam should be launched through its normal supported launcher.

Remote catalog auto-launch is disabled by default; see the README for the explicit per-run opt-in flag.

The default invocation is safe mode. The full customization workflow is gated by `--enable-system-customization` and a typed `APPLY` confirmation.

## Important

Until these locations and remote manifests are migrated and tested, do **not** run NoteNOW and SalsaNOW side-by-side in the same session. They can refer to the same settings, installation folders, registry state, Steam files, and background processes.

The existing single-instance mutex intentionally retains its legacy name during this transition. It is a temporary compatibility guard, not the final NoteNOW identity.

## Migration requirements

Before a NoteNOW build is considered independently installable:

1. [x] Define a NoteNOW-owned data root. Document and test migration separately.
2. Decide which existing SalsaNOW files may be imported and how backups are made.
3. Move settings, logs, app manifests, and install paths to NoteNOW-controlled configuration.
4. Audit every downloaded executable, archive, and script before enabling installation.
5. Remove any dependency on upstream-hosted mutable manifests unless the user explicitly opts into an upstream compatibility source.
6. Test upgrade, rollback, and coexistence behavior in an isolated environment.

Until then, Phase 0 builds are for development and validation only.
