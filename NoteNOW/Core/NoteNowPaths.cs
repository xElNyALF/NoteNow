using System;
using System.IO;

namespace NoteNOW
{
    /// <summary>
    /// Centralizes NoteNOW-owned runtime paths. Legacy SalsaNOW paths are never
    /// selected implicitly, so the fork does not overwrite the original install.
    /// </summary>
    internal static class NoteNowPaths
    {
        private static readonly string Root = ResolveInstallRoot();

        public static string InstallRoot => Root;
        public static string SettingsFile => Path.Combine(Root, "NoteNOWSettings.json");
        public static string WaterfoxExecutable => Path.Combine(Root, "Waterfox", "waterfox.exe");
        public static string TranslucentTbDirectory => Path.Combine(Root, "Zxplorer", "TranslucentTB");
        public static string TranslucentTbExecutable => Path.Combine(TranslucentTbDirectory, "TranslucentTB.exe");
        public static string TranslucentTbSettings => Path.Combine(TranslucentTbDirectory, "settings.json");
        public static string PowerShellDirectory => Path.Combine(Root, "SilentApps", "PowerShell");

        private static string ResolveInstallRoot()
        {
            // GeForce NOW session layout: keep NoteNOW separate from SalsaNOW.
            if (Directory.Exists(@"I:\"))
                return Path.GetFullPath(Path.Combine(@"I:\Apps", "NoteNOW"));

            // Local fallback supports development and diagnostics outside a GFN session.
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
                throw new InvalidOperationException("Could not resolve a writable NoteNOW data directory.");

            return Path.GetFullPath(Path.Combine(localAppData, "NoteNOW"));
        }

        public static void DeleteInstallDirectory()
        {
            string fullPath = Path.GetFullPath(Root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (!string.Equals(Path.GetFileName(fullPath), "NoteNOW", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to delete a directory that is not the NoteNOW install root.");

            if (Directory.Exists(fullPath))
                Directory.Delete(fullPath, recursive: true);
        }
    }
}