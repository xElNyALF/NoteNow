# External resources inventory

This is an initial static inventory from the inherited C# source. The remaining SalsaNOW-hosted URLs are centralized in `NoteNOW/Core/NoteNowEndpoints.cs`; this is still an upstream compatibility dependency, not NoteNOW-operated infrastructure.

## Upstream SalsaNOW infrastructure

The following runtime configuration and payloads are currently referenced by the inherited code:

| Resource | Purpose in inherited code |
|---|---|
| `https://salsanowfiles.work/jsons/directory.json` | **No longer used by NoteNOW.** The install root is resolved locally by `NoteNowPaths`. |
| `https://salsanowfiles.work/jsons/appsV2.json` | Main application catalog; individual download URLs come from this manifest |
| `https://salsanowfiles.work/jsons/silentappsV2.json` | Silent application catalog; individual download URLs come from this manifest |
| `https://salsanowfiles.work/dev/jsons/ExplorerDesktop.json` | Desktop shell catalog; download URLs come from this manifest |
| `https://salsanowfiles.work/ExplorerContents/Wallpaper/WallpaperWin11.jpg` | Default desktop wallpaper |
| `https://salsanowfiles.work/ExplorerContents/jsons/RegistryList.json` | Registry backup / restore definitions |
| `https://salsanowfiles.work/ExplorerContents/jsons/RegistryFiles.json` | **Removed from the active NoteNOW build.** Remote `.reg` files are no longer downloaded or imported. |
| `https://salsanowfiles.work/jsons/GameSavesPaths.json` | **Removed from the active NoteNOW build.** Remote junction creation and recursive folder deletion are disabled. |
| `https://salsanowfiles.work/jsons/SteamOverlayWhitelist.txt` | Steam overlay process whitelist |
| `https://salsanowfiles.work/USG/UsgMethod.exe` | Executable downloaded by the inherited Steam integration |
| `https://salsanowfiles.work/USG/steamui.zip` | Archive downloaded by the inherited Steam integration |
| `https://salsanowfiles.work/jsons/apps.json` | Application catalog used by inherited recovery mode |
| `https://salsanowfiles.work/exes/Explorer%2B%2B.exe` | Executable downloaded by inherited recovery mode |
| `https://salsanowfiles.work/zips/System.Informer.zip` | Archive downloaded by inherited recovery mode |

**These are upstream endpoints, not NoteNOW-owned services.** NoteNOW must not imply that it controls their availability, contents, or integrity.

## Other external services

| Domain | Purpose | Current status |
|---|---|---|
| `paste.rs` | Inherited fatal-error handler uploaded logs here automatically | Automatic upload removed from NoteNOW |
| `www.bing.com` | Optional Bing wallpaper-of-the-day lookup | Still inherited |
| `builds.dotnet.microsoft.com` | Microsoft .NET runtime metadata and downloads | Still inherited |
| `dotnetcli.azureedge.net` | Microsoft .NET runtime download fallback | Still inherited |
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
