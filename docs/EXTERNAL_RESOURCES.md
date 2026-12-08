# External resources inventory

This is an initial static inventory from the inherited C# source. The remaining SalsaNOW-hosted URLs are centralized in `NoteNOW/Core/NoteNowEndpoints.cs`; this is still an upstream compatibility dependency, not NoteNOW-operated infrastructure.

## Upstream SalsaNOW infrastructure

The following runtime configuration and payloads are currently referenced by the inherited code:

| Resource | Purpose in inherited code |
|---|---|
| `https://salsanowfiles.work/jsons/directory.json` | **No longer used by NoteNOW.** The install root is resolved locally by `NoteNowPaths`. |
| `https://salsanowfiles.work/jsons/appsV2.json` | Main application catalog; package entries now require a valid `sha256` field before download/install can proceed |
| `https://salsanowfiles.work/jsons/silentappsV2.json` | Silent application catalog; package entries now require a valid `sha256` field; automatic deletion of obsolete files was removed |
| `https://salsanowfiles.work/dev/jsons/ExplorerDesktop.json` | Desktop shell catalog; packages require a valid `sha256` field and are staged before replacement |
| `https://salsanowfiles.work/ExplorerContents/Wallpaper/WallpaperWin11.jpg` | Legacy default wallpaper URL | No longer downloaded by NoteNOW
| `https://salsanowfiles.work/ExplorerContents/jsons/RegistryList.json` | Signed registry-backup catalog endpoint | Requires a signed envelope; remote use fails closed until a public key is pinned
| `https://salsanowfiles.work/ExplorerContents/jsons/RegistryFiles.json` | **Removed from the active NoteNOW build.** Remote `.reg` files are no longer downloaded or imported. |
| `https://salsanowfiles.work/jsons/GameSavesPaths.json` | **Removed from the active NoteNOW build.** Remote junction creation and recursive folder deletion are disabled. |
| `https://salsanowfiles.work/jsons/SteamOverlayWhitelist.txt` | Steam overlay process whitelist |
| `https://salsanowfiles.work/USG/UsgMethod.exe` | Legacy executable URL; Steam integration downloader is excluded from the active NoteNOW build |
| `https://salsanowfiles.work/USG/steamui.zip` | Legacy archive URL; Steam integration downloader is excluded from the active NoteNOW build |
| `https://salsanowfiles.work/jsons/apps.json` | Recovery shortcut metadata only; path/name fields are validated; no packages are downloaded by recovery shortcut restore |
| `https://salsanowfiles.work/exes/Explorer%2B%2B.exe` | Legacy recovery URL; installation option is disabled pending verified package metadata |
| `https://salsanowfiles.work/zips/System.Informer.zip` | Legacy recovery URL; installation option is disabled pending verified package metadata |

**These are upstream endpoints, not NoteNOW-owned services.** NoteNOW must not imply that it controls their availability, contents, or integrity.

Package download paths in the app, silent-app, and desktop installers now require a catalog-provided SHA-256 digest and verify the bytes before use. This is only a corruption/mismatch check while the catalog is unsigned; it is not publisher authentication. Entries missing a valid digest are rejected.


## Other external services

| Domain | Purpose | Current status |
|---|---|---|
| `paste.rs` | Inherited fatal-error handler uploaded logs here automatically | Automatic upload removed from NoteNOW |
| `www.bing.com` | Optional Bing wallpaper lookup | Disabled pending a bounded and verified asset pipeline |
| `builds.dotnet.microsoft.com` | Legacy Microsoft .NET runtime metadata / download code | Automatic runtime installer is excluded from the active build |
| `dotnetcli.azureedge.net` | Legacy Microsoft .NET runtime download fallback | Automatic runtime installer is excluded from the active build |
| `api.nuget.org` | Build-time NuGet package restore | Build-time dependency |

## Release requirements

Before publishing NoteNOW binaries:

1. Decide which services NoteNOW will operate itself and which will remain optional third-party integrations.
2. Remove accidental reliance on SalsaNOW-hosted mutable manifests, or clearly expose an explicit compatibility mode.
3. Verify manifests and downloaded files using authenticated hashes or signed metadata.
4. Validate archive contents and ensure extraction cannot write outside the intended directory.
5. Document any third-party data transfer and ask for consent before sending user data.
6. Keep build-time dependencies separate from runtime dependencies.

The presence of HTTPS alone does not prove that a downloaded executable or archive is authentic.
