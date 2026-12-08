# NoteNOW

**NoteNOW** is an experimental, non-commercial community fork of [SalsaNOW](https://github.com/SalsaNOW/SalsaNOW), focused on evolving its Windows / GeForce NOW session tooling under a distinct project identity.

> **Status:** Phase 0 — repository preparation. No NoteNOW release is available yet.

## Relationship to SalsaNOW

- Upstream project: [SalsaNOW/SalsaNOW](https://github.com/SalsaNOW/SalsaNOW)
- This repository is a fork and retains upstream history.
- NoteNOW is an independent community project and is not affiliated with or endorsed by NVIDIA.
- Changes derived from SalsaNOW remain subject to the upstream **PolyForm Noncommercial 1.0.0** license. See [LICENSE](LICENSE) before using, modifying, or redistributing this code.

## Project goals

1. Preserve a working baseline before making behavioral changes.
2. Audit security-sensitive startup, networking, persistence, and process-management code.
3. Separate platform integration from application logic over time.
4. Improve diagnostics, recovery, documentation, and release reliability.
5. Make changes in small, reviewable steps with tests wherever practical.

## Current technical baseline

The inherited application is a C# project targeting **.NET Framework 4.8** and built with MSBuild / NuGet. The project has been renamed to `NoteNOW.sln` / `NoteNOW.csproj`; it continues to target .NET Framework 4.8 during the initial stabilization phase.

## Development

To get a local working copy:

```powershell
git clone https://github.com/xElNyALF/NoteNow.git
cd NoteNow
git remote add upstream https://github.com/SalsaNOW/SalsaNOW.git
git fetch upstream
```

Open `NoteNOW.sln` in Visual Studio 2022 or build with MSBuild after installing the .NET Framework 4.8 Developer Pack and restoring the NuGet packages.

For now, use the `notenow/phase-0` branch for preparation work. Do not use this branch as a production release.

## Compatibility warning

NoteNOW uses its own runtime root (`I:\Apps\NoteNOW` on the GFN drive, or `%LOCALAPPDATA%\NoteNOW` as a local fallback). No SalsaNOW files are imported or deleted automatically. Some application catalogs and downloads still depend on upstream SalsaNOW infrastructure. Do not run NoteNOW alongside SalsaNOW in the same session. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Read-only diagnostics

Run `NoteNOW.exe --diagnostics` to print the application version, process architecture, GeForce NOW marker status, available drives, and NoteNOW data path. This mode does not start Steam overlay monitoring, modify files or registry values, or make network requests.

## Safe startup

Running `NoteNOW.exe` without arguments stays in safe mode and exits without changing Windows. The GeForce NOW customization workflow requires `--enable-system-customization` and a typed `APPLY` confirmation. Review the project and its upstream dependencies before opting in.

## Validation commands

- `NoteNOW.exe --diagnostics` — read-only environment report.
- `NoteNOW.exe --self-test` — temporary-file tests for safe ZIP extraction, manifest paths, HTTPS URLs, SHA-256 integrity, and RSA-signed manifest verification and persistent sequence rollback tests.
- `NoteNOW.exe --enable-system-customization` — explicitly enables the GeForce NOW customization workflow after a typed confirmation.
- `NoteNOW.exe --allow-remote-app-launch` — explicitly opts into launching apps marked for automatic launch in remote catalogs. Review their source and publisher before using this option.

The diagnostics and self-test commands exit without entering the GeForce NOW runtime workflow.

## Package integrity

Application, silent-application, and desktop-shell catalog entries must include a 64-character hexadecimal `sha256` field. NoteNOW checks downloaded bytes before installing them and stages ZIP updates before replacing existing folders. Catalog entries without a valid digest are rejected. Recovery-mode package downloads and automatic .NET runtime downloads are currently disabled.

The signed-manifest verification pipeline is now wired into app, silent-app, desktop-shell, registry-backup, and recovery catalogs. However, the compiled trusted-key allowlist is intentionally empty until the maintainer generates and reviews the NoteNOW production key pair. Remote catalog operations therefore fail closed; explicitly supplied local app catalogs remain available only when every package has a valid HTTPS URL and SHA-256 digest. Do not publish a general-purpose build until a public key is pinned and NoteNOW-controlled signed catalogs are available. See [docs/PACKAGE_CATALOG.md](docs/PACKAGE_CATALOG.md) and [docs/SIGNING.md](docs/SIGNING.md).

## Security

NoteNOW is not ready for general use or distribution. Security-sensitive inherited behavior is being reviewed before any public release. See [docs/SECURITY.md](docs/SECURITY.md).

## Roadmap

See [docs/PLAN.md](docs/PLAN.md) for the initial development phases.

## Credits and notices

NoteNOW builds on work from the SalsaNOW project and its contributors. Copyright and license notices from upstream must be preserved. The upstream license file is included unchanged in this repository.
