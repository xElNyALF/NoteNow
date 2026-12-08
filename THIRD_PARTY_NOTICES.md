# Third-party notices

NoteNOW is derived from SalsaNOW and retains portions of its source code and project structure.

## SalsaNOW

- Project: https://github.com/SalsaNOW/SalsaNOW
- License: PolyForm Noncommercial 1.0.0
- A copy of the inherited license is provided in the repository's LICENSE file.
- Upstream copyright and license notices must remain with the source files where they are present.
- NoteNOW is a community fork and is not affiliated with or endorsed by NVIDIA.

Changes made in NoteNOW do not relicense inherited SalsaNOW code. See LICENSE and the upstream repository before redistributing any build.

## NuGet dependencies

The current .NET Framework 4.8 project declares these NuGet packages in NoteNOW/packages.config:

| Package | Version | Project use |
|---|---:|---|
| Costura.Fody | 6.2.0 | Build-time assembly embedding |
| Fody | 6.9.3 | Build-time weaving |
| Newtonsoft.Json | 13.0.4 | JSON parsing and serialization |
| NvAPIWrapper.Net | 0.8.1.101 | NVIDIA driver API integration |
| System.IO.Compression | 4.3.0 | ZIP/archive support |
| System.IO.Compression.ZipFile | 4.3.0 | ZIP/archive support |

Package details and upstream metadata:
- https://www.nuget.org/packages/Costura.Fody/6.2.0
- https://www.nuget.org/packages/Fody/6.9.3
- https://www.nuget.org/packages/Newtonsoft.Json/13.0.4
- https://www.nuget.org/packages/NvAPIWrapper.Net/0.8.1.101
- https://www.nuget.org/packages/System.IO.Compression/4.3.0
- https://www.nuget.org/packages/System.IO.Compression.ZipFile/4.3.0

This list records declared package dependencies; it is not a substitute for a release-specific license and notice audit. Before distributing a public binary, verify the exact licenses and notices for the resolved package artifacts and any transitive dependencies.

## Downloaded applications and payloads

The inherited application catalogs can refer to third-party executables and archives. NoteNOW does not claim ownership of those packages. Their redistribution terms, publisher identity, and provenance must be reviewed individually before a package is mirrored or included in a NoteNOW release.

No third-party application payload is bundled in the current development build artifact.
