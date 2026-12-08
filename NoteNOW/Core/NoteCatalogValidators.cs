using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NoteNOW
{
    /// <summary>
    /// Strict schema validation for signed catalogs. Validation runs before a manifest
    /// sequence is committed, so a signed but malformed catalog cannot consume a release sequence.
    /// </summary>
    internal static class NoteCatalogValidators
    {
        public static List<Apps> ParseApps(string json)
        {
            List<Apps> apps = DeserializeList<Apps>(json, "Application catalog");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var executables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Apps item in apps)
            {
                if (item == null)
                    throw new InvalidDataException("Application catalog contains a null entry.");

                item.name = NoteNowPaths.GetSafeFileName(item.name, "Application name");
                item.exeName = NoteNowPaths.GetSafeFileName(item.exeName, "Application executable name");
                if (!names.Add(item.name) || !executables.Add(item.exeName))
                    throw new InvalidDataException("Application catalog contains duplicate names or executable paths.");

                item.fileExtension = (item.fileExtension ?? string.Empty).Trim().ToLowerInvariant();
                if (item.fileExtension != "exe" && item.fileExtension != "zip")
                    throw new InvalidDataException("Unsupported application extension for " + item.name + ".");

                // Match every root-level path the installer computes before committing
                // the signed catalog sequence, regardless of package extension.
                NoteNowPaths.GetSafeInstallDirectoryPath(NoteNowPaths.InstallRoot, item.name, "Application directory");
                NoteNowPaths.GetSafeInstallRootFilePath(NoteNowPaths.InstallRoot, item.exeName, "Application executable path");

                item.url = NoteNowEndpoints.RequireHttpsUri(item.url, "Application download URL").AbsoluteUri;
                item.sha256 = NotePackageIntegrity.NormalizeSha256(item.sha256, "Application package SHA-256");
                item.run = NormalizeBoolean(item.run, "Application run flag", "false");
                ValidateVersion(item.version, item.name);
            }

            return apps;
        }

        public static List<SilentApps> ParseSilentApps(string json)
        {
            List<SilentApps> apps = DeserializeList<SilentApps>(json, "Silent application catalog");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (SilentApps item in apps)
            {
                if (item == null)
                    throw new InvalidDataException("Silent application catalog contains a null entry.");

                item.name = NoteNowPaths.GetSafeFileName(item.name, "Silent application name");
                item.fileName = NoteNowPaths.GetSafeFileName(item.fileName, "Silent application file name");
                if (!names.Add(item.name))
                    throw new InvalidDataException("Silent application catalog contains duplicate names.");

                item.fileExtension = (item.fileExtension ?? string.Empty).Trim().ToLowerInvariant();
                if (item.fileExtension != "exe" && item.fileExtension != "bat")
                    throw new InvalidDataException("Unsupported silent application extension for " + item.name + ".");
                if (!files.Add(item.fileName + "." + item.fileExtension))
                    throw new InvalidDataException("Silent application catalog contains duplicate files.");

                item.archive = NormalizeBoolean(item.archive, "Silent application archive flag", null);
                item.run = NormalizeBoolean(item.run, "Silent application run flag", null);
                item.url = NoteNowEndpoints.RequireHttpsUri(item.url, "Silent application download URL").AbsoluteUri;
                item.sha256 = NotePackageIntegrity.NormalizeSha256(item.sha256, "Silent application package SHA-256");
                ValidateVersion(item.version, item.name);
            }

            return apps;
        }

        public static List<DesktopInfo> ParseDesktopInfo(string json)
        {
            List<DesktopInfo> desktops = DeserializeList<DesktopInfo>(json, "Desktop catalog");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DesktopInfo item in desktops)
            {
                if (item == null)
                    throw new InvalidDataException("Desktop catalog contains a null entry.");

                item.name = NoteNowPaths.GetSafeFileName(item.name, "Desktop name");
                item.exeName = NoteNowPaths.GetSafeFileName(item.exeName, "Desktop executable name");
                if (!names.Add(item.name))
                    throw new InvalidDataException("Desktop catalog contains duplicate desktop names.");

                NoteNowPaths.GetSafeInstallDirectoryPath(NoteNowPaths.InstallRoot, item.name, "Desktop directory");
                item.url = NoteNowEndpoints.RequireHttpsUri(item.url, "Desktop download URL").AbsoluteUri;
                item.sha256 = NotePackageIntegrity.NormalizeSha256(item.sha256, "Desktop package SHA-256");
                item.run = NormalizeBoolean(item.run, "Desktop run flag", "false");
            }

            return desktops;
        }

        public static List<Apps> ParseRecoveryApps(string json)
        {
            List<Apps> apps = DeserializeList<Apps>(json, "Recovery application catalog");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Apps item in apps)
            {
                if (item == null)
                    throw new InvalidDataException("Recovery application catalog contains a null entry.");

                item.name = NoteNowPaths.GetSafeFileName(item.name, "Recovery application name");
                item.exeName = NoteNowPaths.GetSafeFileName(item.exeName, "Recovery executable name");
                item.fileExtension = (item.fileExtension ?? string.Empty).Trim().ToLowerInvariant();
                if (item.fileExtension != "zip" && item.fileExtension != "exe")
                    throw new InvalidDataException("Unsupported recovery application type for " + item.name + ".");
                if (!names.Add(item.name))
                    throw new InvalidDataException("Recovery application catalog contains duplicate names.");

                if (item.fileExtension == "zip")
                    NoteNowPaths.GetSafeInstallDirectoryPath(NoteNowPaths.InstallRoot, item.name, "Recovery application directory");
                else
                    NoteNowPaths.GetSafeInstallRootFilePath(NoteNowPaths.InstallRoot, item.exeName, "Recovery executable path");
            }

            return apps;
        }

        public static RegistryBackupConfig ParseRegistryBackupConfig(string json)
        {
            RegistryBackupConfig config;
            try
            {
                config = JsonConvert.DeserializeObject<RegistryBackupConfig>(json);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("Registry backup catalog is not valid JSON.", ex);
            }

            if (config == null || config.RegistryKeys == null || config.RegistryKeys.Count == 0)
                throw new InvalidDataException("Registry backup catalog is empty.");
            if (config.RegistryKeys.Count > 64)
                throw new InvalidDataException("Registry backup catalog contains too many entries.");

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RegistryEntry entry in config.RegistryKeys)
            {
                if (entry == null || !IsAllowedRegistryKey(entry.Key))
                    throw new InvalidDataException("Registry backup catalog contains an invalid or non-HKCU registry key.");

                string fileName = NoteNowPaths.GetSafeFileName(entry.File, "Registry backup file");
                if (!fileName.EndsWith(".reg", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Registry backup filenames must use the .reg extension.");

                if (!seenKeys.Add(entry.Key.Trim()) || !seenFiles.Add(fileName))
                    throw new InvalidDataException("Registry backup catalog contains duplicate keys or filenames.");

                entry.Key = entry.Key.Trim();
                entry.File = fileName;
            }

            config.BackupIntervalSeconds = Math.Max(10, Math.Min(config.BackupIntervalSeconds, 3600));
            return config;
        }

        public static void RunSelfTests()
        {
            const string validHash = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";
            string validApp =
                "[{\"name\":\"Example\",\"fileExtension\":\"exe\",\"exeName\":\"Example.exe\"," +
                "\"run\":\"false\",\"url\":\"https://example.com/Example.exe\",\"version\":\"1.0.0\"," +
                "\"sha256\":\"" + validHash + "\"}]";

            List<Apps> apps = ParseApps(validApp);
            if (apps.Count != 1 || apps[0].name != "Example" || apps[0].sha256 != validHash)
                throw new InvalidOperationException("Application catalog validator self-test failed.");

            ExpectRejected(() => ParseApps(validApp.Replace("\"Example.exe\"", "\"../Example.exe\"")));
            ExpectRejected(() => ParseApps(validApp.Replace(validHash, "missing")));
            ExpectRejected(() => ParseApps(validApp.Replace("\"name\":\"Example\"", "\"name\":\"Example\",\"unused\":\"x\"")
                .Replace("}]",
                    ",{\"name\":\"Example\",\"fileExtension\":\"exe\",\"exeName\":\"Other.exe\",\"run\":\"false\",\"url\":\"https://example.com/Other.exe\",\"version\":\"1.0.0\",\"sha256\":\"" + validHash + "\"}]")));

            string registryJson =
                "{\"BackupIntervalSeconds\":30,\"RegistryKeys\":[{\"Key\":\"HKCU\\\\Software\\\\NoteNOW\",\"File\":\"NoteNOW.reg\"}]}";
            RegistryBackupConfig registry = ParseRegistryBackupConfig(registryJson);
            if (registry.RegistryKeys.Count != 1 || registry.BackupIntervalSeconds != 30)
                throw new InvalidOperationException("Registry catalog validator self-test failed.");

            ExpectRejected(() => ParseRegistryBackupConfig(
                registryJson.Replace("HKCU", "HKLM")));
            ExpectRejected(() => ParseRegistryBackupConfig(
                registryJson.Replace("NoteNOW.reg", "../escape.reg")));

            string desktopJson =
                "[{\"name\":\"Shell\",\"exeName\":\"Shell.exe\",\"run\":\"false\"," +
                "\"url\":\"https://example.com/Shell.zip\",\"sha256\":\"" + validHash + "\"}]";
            if (ParseDesktopInfo(desktopJson).Count != 1)
                throw new InvalidOperationException("Desktop catalog validator self-test failed.");

            ExpectRejected(() => ParseDesktopInfo(desktopJson.Replace("https://", "http://")));
        }

        private static void ExpectRejected(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
            {
                return;
            }

            throw new InvalidOperationException("Catalog validator accepted invalid metadata.");
        }

        private static List<T> DeserializeList<T>(string json, string description)
        {
            List<T> value;
            try
            {
                value = JsonConvert.DeserializeObject<List<T>>(json);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException(description + " is not valid JSON.", ex);
            }

            if (value == null || value.Count == 0)
                throw new InvalidDataException(description + " is empty.");

            return value;
        }

        private static string NormalizeBoolean(string value, string field, string defaultValue)
        {
            if (string.IsNullOrWhiteSpace(value) && defaultValue != null)
                value = defaultValue;

            if (!string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid " + field + ".");

            return value.ToLowerInvariant();
        }

        private static void ValidateVersion(string version, string appName)
        {
            string value = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim();
            Version parsed;
            if (!Version.TryParse(value, out parsed) || parsed.Major < 0 || parsed.Minor < 0)
                throw new InvalidDataException("Invalid package version for " + appName + ".");
        }

        private static bool IsAllowedRegistryKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;

            string normalized = key.Trim();
            if (normalized.IndexOfAny(new[] { '"', '\r', '\n', '\0', '&', '|', '<', '>' }) >= 0)
                return false;

            return normalized.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) ||
                   normalized.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase);
        }
    }
}
