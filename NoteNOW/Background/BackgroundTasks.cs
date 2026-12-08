using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NoteNOW
{
    internal static class BackgroundTasks
    {
        // Saves a desktop shortcut into Shortcuts only when its contents changed.
        // test.lnk is stored as test.lnk.bak, and test.url as test.url.bak.
        public static async Task StartShortcutsSavingAsync(string globalDirectory, CancellationToken token)
        {
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string startMenuPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs");
            string shortcutsDir = Path.Combine(globalDirectory, "Shortcuts");
            string backupDir = Path.Combine(globalDirectory, "Backup Shortcuts");

            Directory.CreateDirectory(shortcutsDir);
            Directory.CreateDirectory(backupDir);
            Directory.CreateDirectory(startMenuPath);

            try
            {
                RenameSavedShortcutsToBak(shortcutsDir);
                RenameSavedShortcutsToBak(backupDir);
                RestoreBakShortcuts(shortcutsDir, desktopPath);
                NormalizeDesktopShortcuts(desktopPath);
                NoteLogger.Info("Initial Desktop shortcut sync completed.");
            }
            catch (Exception ex) { NoteLogger.Error($"Initial shortcut sync failed: {ex.Message}"); }

            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(1000, token);

                    try
                    {
                        NormalizeDesktopShortcuts(desktopPath);
                        SyncModifiedShortcuts(desktopPath, startMenuPath, shortcutsDir, backupDir);
                    }
                    catch (Exception ex)
                    {
                        NoteLogger.Error("Shortcut sync failed: " + ex.Message);
                    }
                }
            }
            catch (TaskCanceledException) { }
        }

        public static bool HasSavedShortcut(string globalDirectory, string fileName)
        {
            if (string.IsNullOrEmpty(globalDirectory) || string.IsNullOrEmpty(fileName))
                return false;

            string bakName = fileName + ".bak";
            if (File.Exists(Path.Combine(globalDirectory, "Shortcuts", fileName)))
                return true;
            if (File.Exists(Path.Combine(globalDirectory, "Shortcuts", bakName)))
                return true;
            if (File.Exists(Path.Combine(globalDirectory, "Backup Shortcuts", fileName)))
                return true;
            if (File.Exists(Path.Combine(globalDirectory, "Backup Shortcuts", bakName)))
                return true;

            return false;
        }

        public static void ClearSavedShortcut(string globalDirectory, string fileName)
        {
            if (string.IsNullOrEmpty(globalDirectory) || string.IsNullOrEmpty(fileName))
                return;

            string bakName = fileName + ".bak";
            TryDeleteFile(Path.Combine(globalDirectory, "Shortcuts", fileName));
            TryDeleteFile(Path.Combine(globalDirectory, "Shortcuts", bakName));
            TryDeleteFile(Path.Combine(globalDirectory, "Backup Shortcuts", fileName));
            TryDeleteFile(Path.Combine(globalDirectory, "Backup Shortcuts", bakName));
        }

        public static void RememberDesktopShortcut(string globalDirectory, string desktopPath)
        {
            if (string.IsNullOrEmpty(globalDirectory) || string.IsNullOrEmpty(desktopPath) || !File.Exists(desktopPath))
                return;

            string fileName = Path.GetFileName(desktopPath);
            ClearSavedShortcut(globalDirectory, fileName);

            string shortcutsDir = Path.Combine(globalDirectory, "Shortcuts");
            Directory.CreateDirectory(shortcutsDir);
            File.Copy(desktopPath, Path.Combine(shortcutsDir, fileName + ".bak"), true);
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return;

                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
            catch
            {
            }
        }

        private static readonly string[] ShortcutGlobs = { "*.lnk", "*.url" };
        private static readonly byte[] ShortcutClsid =
        {
            0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46
        };

        private static void RenameSavedShortcutsToBak(string directory)
        {
            if (!Directory.Exists(directory))
                return;

            foreach (string glob in ShortcutGlobs)
            {
                foreach (string file in Directory.GetFiles(directory, glob, SearchOption.TopDirectoryOnly))
                {
                    if (file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string bak = file + ".bak";
                    if (File.Exists(bak))
                        continue;

                    File.Move(file, bak);
                }
            }
        }

        private static void RestoreBakShortcuts(string shortcutsDir, string desktopPath)
        {
            foreach (string bak in Directory.GetFiles(shortcutsDir, "*.bak", SearchOption.TopDirectoryOnly))
            {
                string name = ShortcutNameFromBak(bak);
                if (name == null)
                    continue;

                byte[] bytes = ReadShortcutBytes(bak);
                if (bytes == null)
                    continue;

                PlaceLiveShortcut(desktopPath, name, bytes);
            }
        }

        private static void NormalizeDesktopShortcuts(string desktopPath)
        {
            if (!Directory.Exists(desktopPath))
                return;

            foreach (string file in Directory.GetFiles(desktopPath))
            {
                string liveName = ShortcutNameFromBak(file);
                if (liveName == null)
                    continue;

                byte[] bytes = ReadShortcutBytes(file);
                if (bytes != null)
                    PlaceLiveShortcut(desktopPath, liveName, bytes);

                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                catch (Exception ex)
                {
                    NoteLogger.Error("Shortcut copy failed for " + Path.GetFileName(file) + ": " + ex.Message);
                }
            }
        }

        private static void PlaceLiveShortcut(string folder, string liveName, byte[] bytes)
        {
            if (string.IsNullOrEmpty(liveName) || bytes == null)
                return;

            if (liveName.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                liveName = ShortcutNameFromBak(liveName);
            if (liveName == null)
                return;

            string dest = Path.Combine(folder, liveName);
            if (SameShortcutFile(dest, bytes))
                return;

            WriteShortcutFile(dest, bytes);
        }

        private static void SyncModifiedShortcuts(string desktopPath, string startMenuPath, string shortcutsDir, string backupDir)
        {
            var onDesktop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (Directory.Exists(desktopPath))
            {
                foreach (string glob in ShortcutGlobs)
                {
                    foreach (string file in Directory.GetFiles(desktopPath, glob, SearchOption.TopDirectoryOnly))
                    {
                        string name = Path.GetFileName(file);
                        if (name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                            continue;

                        onDesktop.Add(name);
                        string bak = Path.Combine(shortcutsDir, name + ".bak");
                        byte[] bytes = ReadShortcutBytes(file);
                        if (bytes == null)
                        {
                            byte[] saved = ReadShortcutBytes(bak);
                            if (saved != null)
                            {
                                PlaceLiveShortcut(desktopPath, name, saved);
                                NoteLogger.Info("Restored shortcut: " + name);
                            }
                            continue;
                        }

                        if (!SameShortcutFile(bak, bytes))
                        {
                            WriteShortcutFile(bak, bytes);
                            NoteLogger.Info("Saved modified shortcut: " + name + ".bak");
                        }

                        string startMenu = Path.Combine(startMenuPath, name);
                        if (!SameShortcutFile(startMenu, bytes))
                            WriteShortcutFile(startMenu, bytes);

                        string backupBak = Path.Combine(backupDir, name + ".bak");
                        if (File.Exists(backupBak))
                        {
                            File.SetAttributes(backupBak, FileAttributes.Normal);
                            File.Delete(backupBak);
                        }
                    }
                }
            }

            if (!Directory.Exists(desktopPath))
                return;

            foreach (string bak in Directory.GetFiles(shortcutsDir, "*.bak", SearchOption.TopDirectoryOnly))
            {
                string name = ShortcutNameFromBak(bak);
                if (name == null || onDesktop.Contains(name))
                    continue;

                string backupBak = Path.Combine(backupDir, name + ".bak");
                File.SetAttributes(bak, FileAttributes.Normal);
                if (File.Exists(backupBak))
                {
                    File.Delete(bak);
                }
                else
                {
                    File.Move(bak, backupBak);
                    NoteLogger.Info("Moved deleted shortcut to long-term backup: " + name + ".bak");
                }
            }
        }

        private static string ShortcutNameFromBak(string bakPath)
        {
            string name = Path.GetFileName(bakPath);
            if (name.Length <= 4 || !name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                return null;

            string shortcut = name.Substring(0, name.Length - 4);
            if (shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                || shortcut.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                return shortcut;

            return null;
        }

        private static byte[] ReadShortcutBytes(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return null;

                byte[] bytes = File.ReadAllBytes(path);
                if (!IsShortcutBytesValid(path, bytes))
                    return null;
                return bytes;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsShortcutBytesValid(string name, byte[] bytes)
        {
            if (bytes == null || bytes.Length < 20)
                return false;

            if (name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".url.bak", StringComparison.OrdinalIgnoreCase))
            {
                string text = System.Text.Encoding.ASCII.GetString(bytes);
                return text.IndexOf("URL=", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (!name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                && !name.EndsWith(".lnk.bak", StringComparison.OrdinalIgnoreCase))
                return false;

            if (BitConverter.ToUInt32(bytes, 0) != 0x4C)
                return false;

            for (int i = 0; i < ShortcutClsid.Length; i++)
            {
                if (bytes[4 + i] != ShortcutClsid[i])
                    return false;
            }

            return true;
        }

        private static bool SameShortcutFile(string path, byte[] bytes)
        {
            byte[] existing = ReadShortcutBytes(path);
            return existing != null && BytesEqual(existing, bytes);
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                    return false;
            }

            return true;
        }

        private static void WriteShortcutFile(string dest, byte[] bytes)
        {
            try
            {
                string destDirectory = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(destDirectory))
                    Directory.CreateDirectory(destDirectory);

                string temp = dest + ".tmp";
                File.WriteAllBytes(temp, bytes);

                if (File.Exists(dest))
                {
                    File.SetAttributes(dest, FileAttributes.Normal);
                    File.Replace(temp, dest, null);
                }
                else
                {
                    File.Move(temp, dest);
                }
            }
            catch (Exception ex)
            {
                NoteLogger.Error("Shortcut copy failed for " + Path.GetFileName(dest) + ": " + ex.Message);
            }
        }

        public static void EnvironmentSetup()
        {
            try
            {
                string dotnetRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Microsoft",
                    "dotnet");
                string powershellRoot = NoteNowPaths.PowerShellDirectory;

                bool hasDotnet = File.Exists(Path.Combine(dotnetRoot, "dotnet.exe"));
                bool hasPowerShell =
                    File.Exists(Path.Combine(powershellRoot, "pwsh.exe")) ||
                    File.Exists(Path.Combine(powershellRoot, "powershell.exe"));
                string processDotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? string.Empty;
                string processPowerShellRoot = Environment.GetEnvironmentVariable("POWERSHELL_ROOT") ?? string.Empty;
                if (!hasDotnet && !hasPowerShell)
                {
                    NoteLogger.Info("Environment setup skipped: no NoteNOW-managed .NET or PowerShell directory exists.");
                    return;
                }

                bool registryChanged = false;
                bool useDotnetRoot = false;
                bool usePowerShellRoot = false;
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Environment"))
                {
                    if (key == null)
                    {
                        NoteLogger.Error("Could not open HKCU\\Environment.");
                        return;
                    }

                    string registryDotnetRoot = key.GetValue("DOTNET_ROOT", null) as string ?? string.Empty;
                    string registryPowerShellRoot = key.GetValue("POWERSHELL_ROOT", null) as string ?? string.Empty;

                    // Preserve machine, user, and process-level choices. Only fill missing
                    // values when the NoteNOW-managed directory exists and no different root is set.
                    useDotnetRoot = hasDotnet &&
                        (string.IsNullOrWhiteSpace(registryDotnetRoot) || string.Equals(registryDotnetRoot, dotnetRoot, StringComparison.OrdinalIgnoreCase)) &&
                        (string.IsNullOrWhiteSpace(processDotnetRoot) || string.Equals(processDotnetRoot, dotnetRoot, StringComparison.OrdinalIgnoreCase));
                    usePowerShellRoot = hasPowerShell &&
                        (string.IsNullOrWhiteSpace(registryPowerShellRoot) || string.Equals(registryPowerShellRoot, powershellRoot, StringComparison.OrdinalIgnoreCase)) &&
                        (string.IsNullOrWhiteSpace(processPowerShellRoot) || string.Equals(processPowerShellRoot, powershellRoot, StringComparison.OrdinalIgnoreCase));

                    if (useDotnetRoot && string.IsNullOrWhiteSpace(registryDotnetRoot))
                    {
                        key.SetValue("DOTNET_ROOT", dotnetRoot, RegistryValueKind.String);
                        registryChanged = true;
                    }

                    if (usePowerShellRoot && string.IsNullOrWhiteSpace(registryPowerShellRoot))
                    {
                        key.SetValue("POWERSHELL_ROOT", powershellRoot, RegistryValueKind.String);
                        registryChanged = true;
                    }

                    string path = key.GetValue("Path", "") as string ?? string.Empty;
                    string updatedPath = path;
                    if (useDotnetRoot)
                        updatedPath = AddPathIfMissing(updatedPath, dotnetRoot);
                    if (usePowerShellRoot)
                        updatedPath = AddPathIfMissing(updatedPath, powershellRoot);

                    if (!string.Equals(path, updatedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        key.SetValue("Path", updatedPath, RegistryValueKind.ExpandString);
                        registryChanged = true;
                    }

                    if (registryChanged)
                        key.Flush();
                }

                if (useDotnetRoot && string.IsNullOrWhiteSpace(processDotnetRoot))
                    Environment.SetEnvironmentVariable("DOTNET_ROOT", dotnetRoot);
                if (usePowerShellRoot && string.IsNullOrWhiteSpace(processPowerShellRoot))
                    Environment.SetEnvironmentVariable("POWERSHELL_ROOT", powershellRoot);

                string currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                string updatedCurrentPath = currentPath;
                if (useDotnetRoot)
                    updatedCurrentPath = AddPathIfMissing(updatedCurrentPath, dotnetRoot);
                if (usePowerShellRoot)
                    updatedCurrentPath = AddPathIfMissing(updatedCurrentPath, powershellRoot);
                if (!string.Equals(currentPath, updatedCurrentPath, StringComparison.OrdinalIgnoreCase))
                    Environment.SetEnvironmentVariable("PATH", updatedCurrentPath);

                if (registryChanged)
                {
                    IntPtr result;
                    NativeMethods.SendMessageTimeout(
                        (IntPtr)NativeMethods.HWND_BROADCAST,
                        NativeMethods.WM_SETTINGCHANGE,
                        IntPtr.Zero,
                        "Environment",
                        NativeMethods.SMTO_ABORTIFHUNG,
                        5000,
                        out result);
                    NoteLogger.Info("Available NoteNOW environment paths were registered.");
                }
                else
                    NoteLogger.Info("No environment changes were required.");

                using (RegistryKey verify = Registry.CurrentUser.OpenSubKey("Environment"))
                {
                    if (verify != null)
                    {
                        NoteLogger.Info("DOTNET_ROOT = " + verify.GetValue("DOTNET_ROOT", ""));
                        NoteLogger.Info("POWERSHELL_ROOT = " + verify.GetValue("POWERSHELL_ROOT", ""));
                    }
                }
            }
            catch (Exception ex)
            {
                NoteLogger.Error("Environment setup failed: " + ex.Message);
                NoteLogger.Error(ex.StackTrace ?? "");
            }
        }

        private static string AddPathIfMissing(string currentPath, string directory)
        {
            if (string.IsNullOrWhiteSpace(currentPath))
                return directory;

            if (ContainsPath(currentPath, directory))
                return currentPath;

            return currentPath.TrimEnd(';') + ";" + directory;
        }

        private static bool ContainsPath(string path, string directory)
        {
            return path
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(p => string.Equals(
                    p.TrimEnd('\\'),
                    directory.TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase));
        }

    }
}
