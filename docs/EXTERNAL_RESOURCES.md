# External resources inventory

This is a static inventory of the inherited endpoints and current NoteNOW behavior. The remaining SalsaNOW-hosted URLs are centralized in `NoteNOW/Core/NoteNowEndpoints.cs`; they are not NoteNOW-operated infrastructure. Catalog consumers now require signed envelopes and fail closed while the compiled public-key allowlist is empty.

## Upstream SalsaNOW infrastructure

The following runtime configuration and payloads are currently referenced by the inherited code:

| Resource | Purpose in inherited code |
|---|---|
| `https://salsanowfiles.work/jsons/directory.json` | **No longer used by NoteNOW.** The install root is resolved locally by `NoteNowPaths`. |
| `https://salsanowfiles.work/jsons/appsV2.json` | Signed application catalog endpoint | Requires a signed envelope and valid package hashes; remote catalog is disabled until a public key is pinned |
| `https://salsanowfiles.work/jsons/silentappsV2.json` | Signed silent-application catalog endpoint | Requires a signed envelope and valid package hashes; remote catalog is disabled until a public key is pinned |
| `https://salsanowfiles.work/dev/jsons/ExplorerDesktop.json` | Signed desktop-shell catalog endpoint | Requires a signed envelope and valid package hashes; remote catalog is disabled until a public key is pinned |
| `https://salsanowfiles.work/ExplorerContents/Wallpaper/WallpaperWin11.jpg` | Legacy default wallpaper URL | No longer downloaded by NoteNOW
| `https://salsanowfiles.work/ExplorerContents/jsons/RegistryList.json` | Signed registry-backup catalog endpoint | Requires a signed envelope; remote use fails closed until a public key is pinned
| `https://salsanowfiles.work/ExplorerContents/jsons/RegistryFiles.json` | **Removed from the active NoteNOW build.** Remote `.reg` files are no longer downloaded or imported. |
| `https://salsanowfiles.work/jsons/GameSavesPaths.json` | **Removed from the active NoteNOW build.** Remote junction creation and recursive folder deletion are disabled. |
| `https://salsanowfiles.work/jsons/SteamOverlayWhitelist.txt` | Legacy Steam overlay process whitelist | No longer consumed by active NoteNOW source |
| `https://salsanowfiles.work/USG/UsgMethod.exe` | Legacy executable URL; Steam integration downloader is excluded from the active NoteNOW build |
| `https://salsanowfiles.work/USG/steamui.zip` | Legacy archive URL; Steam integration downloader is excluded from the active NoteNOW build |
| `https://salsanowfiles.work/jsons/apps.json` | Signed recovery shortcut metadata endpoint | Requires a signed envelope; remote recovery metadata is disabled until a public key is pinned |
| `https://salsanowfiles.work/exes/Explorer%2B%2B.exe` | Legacy recovery URL; installation option is disabled pending verified package metadata |
| `https://salsanowfiles.work/zips/System.Informer.zip` | Legacy recovery URL; installation option is disabled pending verified package metadata |

**These are upstream endpoints, not NoteNOW-owned services.** NoteNOW must not imply that it controls their availability, contents, or integrity.

Package downloads use a bounded HTTPS-only transfer pipeline with a manual redirect policy and a required SHA-256 digest. The digest is authenticated only when its containing catalog envelope passes the compiled RSA/SHA-256 trust check. The trust allowlist is currently empty, so remote catalog payloads are not fetched or installed. Explicit local app catalogs remain available with valid HTTPS URLs and hashes.


## Other external services

| Domain | Purpose | Current status |
|---|---|---|
| `paste.rs` | Inherited fatal-error handler uploaded logs here automatically | Automatic upload removed from NoteNOW |
| `www.bing.com` | Optional Bing wallpaper lookup | Disabled pending a bounded and verified asset pipeline |
| `builds.dotnet.microsoft.com` | Inherited .NET runtime installer endpoint | Runtime installer source has been deleted from NoteNOW |
| `dotnetcli.azureedge.net` | Inherited .NET runtime download fallback | Runtime installer source has been deleted from NoteNOW |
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
