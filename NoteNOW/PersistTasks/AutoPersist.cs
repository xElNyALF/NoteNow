using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace NoteNOW
{
    internal static class AutoPersist
    {
        private sealed class ValidatedBackupEntry
        {
            public string RegistryKey { get; set; }
            public string FileName { get; set; }
        }

        /// <summary>
        /// Exports a validated set of HKCU keys before NoteNOW makes any Windows changes.
        /// Backups are never imported automatically. The periodic export loop is local-only.
        /// </summary>
        public static async Task<bool> BackupDesktopRegistry(CancellationToken token, string globalDirectory)
        {
            try
            {
                string json;
                using (var client = new WebClient())
                    json = await client.DownloadStringTaskAsync(NoteNowEndpoints.RegistryListManifest);

                RegistryBackupConfig config = JsonConvert.DeserializeObject<RegistryBackupConfig>(json);
                if (config == null || config.RegistryKeys == null || config.RegistryKeys.Count == 0)
                {
                    NoteLogger.Error("Registry backup manifest is empty. System customization will not start.");
                    return false;
                }

                if (config.RegistryKeys.Count > 64)
                    throw new InvalidDataException("Registry backup manifest contains too many entries.");

                var validated = new List<ValidatedBackupEntry>();
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (RegistryEntry entry in config.RegistryKeys)
                {
                    if (entry == null || !IsAllowedRegistryKey(entry.Key))
                        throw new InvalidDataException("Registry backup manifest contains an invalid or non-HKCU registry key.");

                    string fileName = NoteNowPaths.GetSafeFileName(entry.File, "Registry backup file");
                    if (!fileName.EndsWith(".reg", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Registry backup filenames must use the .reg extension.");

                    if (!seenKeys.Add(entry.Key) || !seenFiles.Add(fileName))
                        throw new InvalidDataException("Registry backup manifest contains duplicate keys or filenames.");

                    validated.Add(new ValidatedBackupEntry
                    {
                        RegistryKey = entry.Key.Trim(),
                        FileName = fileName
                    });
                }

                string backupDir = Path.Combine(globalDirectory, "RegistryBackups");
                Directory.CreateDirectory(backupDir);

                int backedUp = 0;
                foreach (ValidatedBackupEntry entry in validated)
                {
                    token.ThrowIfCancellationRequested();
                    if (ExportRegistryKey(entry, backupDir))
                        backedUp++;
                }

                if (backedUp == 0)
                {
                    NoteLogger.Error("No registry keys could be backed up. System customization will not start.");
                    return false;
                }

                NoteLogger.Info("Initial registry backup completed: " + backedUp + " of " + validated.Count + " keys.");
                NoteLogger.Warn("Registry backups are stored locally and are not imported automatically.");

                int interval = Math.Max(10, Math.Min(config.BackupIntervalSeconds, 3600));
                _ = Task.Run(() => RunPeriodicBackupLoopAsync(token, backupDir, validated, interval), token);

                return true;
            }
            catch (OperationCanceledException)
            {
                NoteLogger.Warn("Registry backup was cancelled before system customization.");
                return false;
            }
            catch (Exception ex)
            {
                NoteLogger.Error("Registry backup failed. System customization will not start: " + ex.Message);
                return false;
            }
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

        private static bool ExportRegistryKey(ValidatedBackupEntry entry, string backupDir)
        {
            try
            {
                string destination = NoteNowPaths.GetSafeChildPath(backupDir, entry.FileName, "Registry backup destination");
                using (Process process = NoteProcessLauncher.Start(new ProcessStartInfo
                {
                    FileName = "reg.exe",
                    Arguments = "export \"" + entry.RegistryKey + "\" \"" + destination + "\" /y",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    if (process == null || !process.WaitForExit(15000))
                    {
                        try { process?.Kill(); } catch { }
                        NoteLogger.Warn("Timed out backing up registry key: " + entry.RegistryKey);
                        return false;
                    }

                    if (process.ExitCode != 0 || !File.Exists(destination) || new FileInfo(destination).Length == 0)
                    {
                        NoteLogger.Warn("Registry key could not be backed up: " + entry.RegistryKey);
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                NoteLogger.Warn("Failed to back up registry key " + entry.RegistryKey + ": " + ex.Message);
                return false;
            }
        }

        private static async Task RunPeriodicBackupLoopAsync(
            CancellationToken token,
            string backupDir,
            IReadOnlyList<ValidatedBackupEntry> entries,
            int intervalSeconds)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), token);
                    foreach (ValidatedBackupEntry entry in entries)
                    {
                        if (token.IsCancellationRequested)
                            break;
                        ExportRegistryKey(entry, backupDir);
                    }
                }
                catch (TaskCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    NoteLogger.Error("Periodic registry backup failed: " + ex.Message);
                }
            }
        }
    }
}