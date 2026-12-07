# Compatibility and migration notes

## Current Phase 0 state

The executable identity is being changed to `NoteNOW.exe`, but the inherited runtime layout has **not** yet been isolated from SalsaNOW.

The current source still contains legacy locations and identifiers such as:

- `I:\Apps\SalsaNOW\SalsaNOWSettings.json`
- `I:\Apps\SalsaNOW\Waterfox\waterfox.exe`
- `I:\Apps\SalsaNOW\Zxplorer\TranslucentTB\`
- `I:\Apps\SalsaNOW\SalsaSteam\steamapps\`
- Runtime manifests and payloads hosted under `salsanowfiles.work`

Some installation paths are also obtained dynamically from a remote directory manifest.

## Important

Until these locations and remote manifests are migrated and tested, do **not** run NoteNOW and SalsaNOW side-by-side in the same session. They can refer to the same settings, installation folders, registry state, Steam files, and background processes.

The existing single-instance mutex intentionally retains its legacy name during this transition. It is a temporary compatibility guard, not the final NoteNOW identity.

## Migration requirements

Before a NoteNOW build is considered independently installable:

1. Define a NoteNOW-owned data root and a documented migration strategy.
2. Decide which existing SalsaNOW files may be imported and how backups are made.
3. Move settings, logs, app manifests, and install paths to NoteNOW-controlled configuration.
4. Audit every downloaded executable, archive, and script before enabling installation.
5. Remove any dependency on upstream-hosted mutable manifests unless the user explicitly opts into an upstream compatibility source.
6. Test upgrade, rollback, and coexistence behavior in an isolated environment.

Until then, Phase 0 builds are for development and validation only.
