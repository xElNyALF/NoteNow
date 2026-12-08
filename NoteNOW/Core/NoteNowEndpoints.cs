using System;

namespace NoteNOW
{
    /// <summary>
    /// Endpoints still used for temporary upstream SalsaNOW compatibility.
    /// NoteNOW does not own or control these services or their downloaded payloads.
    /// Replace these with NoteNOW-operated, integrity-verified resources before public release.
    /// </summary>
    internal static class NoteNowEndpoints
    {
        public const string BaseUrl = "https://salsanowfiles.work";

        public const string AppsManifest = BaseUrl + "/jsons/appsV2.json";
        public const string SilentAppsManifest = BaseUrl + "/jsons/silentappsV2.json";
        public const string DesktopManifest = BaseUrl + "/dev/jsons/ExplorerDesktop.json";
        public const string DefaultWallpaperImage = BaseUrl + "/ExplorerContents/Wallpaper/WallpaperWin11.jpg";
        public const string RegistryListManifest = BaseUrl + "/ExplorerContents/jsons/RegistryList.json";
        public const string RegistryFilesManifest = BaseUrl + "/ExplorerContents/jsons/RegistryFiles.json";
        public const string GameSavePathsManifest = BaseUrl + "/jsons/GameSavesPaths.json";
        public const string SteamOverlayWhitelist = BaseUrl + "/jsons/SteamOverlayWhitelist.txt";
        public const string UsGMethodExecutable = BaseUrl + "/USG/UsgMethod.exe";
        public const string SteamUiArchive = BaseUrl + "/USG/steamui.zip";
        public const string RecoveryAppsManifest = BaseUrl + "/jsons/apps.json";
        public const string ExplorerPlusPlusExecutable = BaseUrl + "/exes/Explorer%2B%2B.exe";
        public const string SystemInformerArchive = BaseUrl + "/zips/System.Informer.zip";
        public static Uri RequireHttpsUri(string value, string description)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(uri.Host) ||
                !string.IsNullOrEmpty(uri.UserInfo) ||
                !uri.IsDefaultPort)
                throw new InvalidOperationException(description + " must be an absolute HTTPS URL on the default port.");

            return uri;
        }
    }
}