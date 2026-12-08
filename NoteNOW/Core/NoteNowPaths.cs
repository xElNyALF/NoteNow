using System;
using System.IO;
using System.Linq;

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
        public static string ManifestSequenceStore => Path.Combine(Root, "State", "ManifestSequences.json");
        public static string WaterfoxExecutable => Path.Combine(Root, "Waterfox", "waterfox.exe");
        public static string TranslucentTbDirectory => Path.Combine(Root, "Zxplorer", "TranslucentTB");
        public static string TranslucentTbExecutable => Path.Combine(TranslucentTbDirectory, "TranslucentTB.exe");
        public static string TranslucentTbSettings => Path.Combine(TranslucentTbDirectory, "settings.json");
        public static string PowerShellDirectory => Path.Combine(Root, "SilentApps", "PowerShell");

        public static string GetSafeFileName(string value, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "." || value == ".." ||
                !string.Equals(value, value.Trim(), StringComparison.Ordinal) ||
                value.EndsWith(".", StringComparison.Ordinal) ||
                value.EndsWith(" ", StringComparison.Ordinal) ||
                value.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 ||
                value.Any(ch => ch < 32 || Path.GetInvalidFileNameChars().Contains(ch)))
                throw new InvalidDataException(fieldName + " is not a safe Windows file name.");

            string deviceName = value.Split('.')[0];
            if (IsReservedDeviceName(deviceName))
                throw new InvalidDataException(fieldName + " uses a reserved Windows device name.");

            return value;
        }

        private static readonly string[] ReservedInstallEntries =
        {
            "State",
            "SilentApps",
            "DesktopWallpaper",
            "RegistryBackups",
            "Zxplorer",
            "Waterfox",
            "Shortcuts",
            "Backup Shortcuts",
            "NoteNOWSettings.json",
            "NoteNOW.exe",
            "NoteNOW.exe.sha256",
            "NoteNOW.log"
        };

        public static string GetSafeInstallDirectoryPath(string installRoot, string directoryName, string fieldName)
        {
            string safeName = GetSafeFileName(directoryName, fieldName);
            if (ReservedInstallEntries.Contains(safeName, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException(fieldName + " conflicts with a NoteNOW-managed installation entry.");

            return GetSafeChildPath(installRoot, safeName, fieldName);
        }

        public static string GetSafeInstallRootFilePath(string installRoot, string fileName, string fieldName)
        {
            string safeName = GetSafeFileName(fileName, fieldName);
            if (ReservedInstallEntries.Contains(safeName, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException(fieldName + " conflicts with a NoteNOW-managed installation entry.");

            return GetSafeChildPath(installRoot, safeName, fieldName);
        }

        public static string GetSafeChildPath(string parentDirectory, string relativePath, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(parentDirectory) || string.IsNullOrWhiteSpace(relativePath))
                throw new InvalidDataException(fieldName + " path is missing.");

            string normalized = relativePath.Replace('\\', '/');
            if (Path.IsPathRooted(relativePath) || normalized.StartsWith("/", StringComparison.Ordinal) ||
                normalized.IndexOf(':') >= 0)
                throw new InvalidDataException(fieldName + " must be a relative path.");

            string[] segments = normalized.Split('/');
            foreach (string segment in segments)
                GetSafeFileName(segment, fieldName);

            string root = Path.GetFullPath(parentDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string rootPrefix = root + Path.DirectorySeparatorChar;
            string candidate = Path.GetFullPath(Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar)));

            if (!candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(fieldName + " escapes its permitted directory.");

            return candidate;
        }

        private static bool IsReservedDeviceName(string name)
        {
            if (name.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("NUL", StringComparison.OrdinalIgnoreCase))
                return true;

            for (int i = 1; i <= 9; i++)
            {
                if (name.Equals("COM" + i, StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("LPT" + i, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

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