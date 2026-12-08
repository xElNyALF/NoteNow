using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NoteNOW
{
    internal static class AppInstaller
    {
        // Parallel installation of user-defined apps from remote and local JSON sources
        public static async Task AppsInstallAsync(string globalDirectory, string customAppsJsonPath)
        {
            const string jsonUrl = NoteNowEndpoints.AppsManifest;
            try
            {
                List<Apps> apps;
                using (var wc = new WebClient())
                {
                    string json = await wc.DownloadStringTaskAsync(jsonUrl);
                    apps = JsonConvert.DeserializeObject<List<Apps>>(json);
                    if (apps == null)
                        throw new InvalidDataException("Application catalog is empty or invalid.");
                }

                // Load custom apps from local JSON if provided via arguments
                if (!string.IsNullOrEmpty(customAppsJsonPath) && System.IO.File.Exists(customAppsJsonPath))
                {
                    try
                    {
                        var customApps = JsonConvert.DeserializeObject<List<Apps>>(System.IO.File.ReadAllText(customAppsJsonPath));
                        if (customApps != null) apps.AddRange(customApps);
                    }
                    catch (Exception ex) { NoteLogger.Error($"Custom JSON Error: {ex.Message}"); }
                }

                // Validate catalog metadata before deriving paths or downloading anything.
                foreach (Apps item in apps)
                {
                    if (item == null)
                        throw new InvalidDataException("Application catalog contains a null entry.");

                    item.name = NoteNowPaths.GetSafeFileName(item.name, "Application name");
                    item.exeName = NoteNowPaths.GetSafeFileName(item.exeName, "Application executable name");
                    item.fileExtension = (item.fileExtension ?? string.Empty).Trim().ToLowerInvariant();
                    if (item.fileExtension != "exe" && item.fileExtension != "zip")
                        throw new InvalidDataException("Unsupported application extension for " + item.name + ".");

                    item.url = NoteNowEndpoints.RequireHttpsUri(item.url, "Application download URL").AbsoluteUri;
                    item.sha256 = NotePackageIntegrity.NormalizeSha256(item.sha256, "Application package SHA-256");
                    if (string.IsNullOrWhiteSpace(item.run))
                        item.run = "false";
                    if (!string.Equals(item.run, "true", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.run, "false", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid run flag for " + item.name + ".");
                    item.run = item.run.ToLowerInvariant();
                }


                var tasks = apps.Select(app => Task.Run(async () =>
                {
                    // Each app gets its own error so one failed download names itself and doesn't hide the others.
                    try
                    {
                    using (var webClient = new WebClient())
                    {
                        webClient.Headers.Add("Cache-Control", "no-cache");
                        webClient.Headers.Add("Pragma", "no-cache");

                        string desktopPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), app.name + ".lnk");
                        string appDir = NoteNowPaths.GetSafeChildPath(globalDirectory, app.name, "Application directory");
                        string appExePath = NoteNowPaths.GetSafeChildPath(globalDirectory, app.exeName, "Application executable path");
                        string appZipExe = NoteNowPaths.GetSafeChildPath(appDir, app.exeName, "Application archive executable path");
                        bool isZip = app.fileExtension == "zip";
                        bool isExe = app.fileExtension == "exe";

                        if (isExe)
                        {
                            NoteLogger.Info("Downloading " + app.name);
                            await DownloadAndSwapAsync(webClient, app.name, app.url, appExePath,
                                path => NotePackageIntegrity.VerifyFile(path, app.sha256));
                            EnsureDesktopShortcut(app.name, globalDirectory, desktopPath, appExePath, globalDirectory);
                            if (app.run == "true") StartCatalogApp(app.name, appExePath);
                            return;
                        }

                        if (!isZip)
                            return;

                        string versionKey = GetVersionKey(app.version) + "|" + app.sha256;
                        string versionMarkerFile = Path.Combine(appDir, ".version");
                        bool alreadyExists = Directory.Exists(appDir);
                        bool hasNewerVersion = HasRemoteUpdate(versionMarkerFile, versionKey);

                        if (!alreadyExists || hasNewerVersion)
                        {
                            if (alreadyExists && hasNewerVersion)
                                NoteLogger.Info($"Updating {app.name} to {versionKey}");
                            else
                                NoteLogger.Info("Installing " + app.name);

                            string zipPath = $"{appDir}.zip";
                            string verifiedZip = await NotePackageIntegrity.DownloadVerifiedToTempAsync(
                                webClient, app.url, zipPath, app.sha256);
                            try
                            {
                                NotePackageIntegrity.ExtractAndPromoteDirectory(verifiedZip, appDir);
                            }
                            finally
                            {
                                try { System.IO.File.Delete(verifiedZip); } catch { }
                            }

                            WriteVersionMarker(versionMarkerFile, versionKey);
                            EnsureDesktopShortcut(app.name, globalDirectory, desktopPath, appZipExe, Path.GetDirectoryName(appZipExe));
                            if (app.run == "true") StartCatalogApp(app.name, appZipExe);
                        }
                        else
                        {
                            NoteLogger.Info($"{app.name} already exists. Skipping download and respecting user desktop layout.");
                            EnsureDesktopShortcut(app.name, globalDirectory, desktopPath, appZipExe, Path.GetDirectoryName(appZipExe));
                            if (app.run == "true") NoteProcessLauncher.Start(new ProcessStartInfo { FileName = appZipExe });
                        }
                    }
                    }
                    catch (Exception ex)
                    {
                        NoteLogger.Error($"{app.name} install failed ({app.url}): {DescribeError(ex)}");
                    }
                })).ToList();

                await Task.WhenAll(tasks);
            }
            catch (Exception ex) { NoteLogger.Error($"Apps list ({jsonUrl}) failed: {DescribeError(ex)}"); }
        }

        // Downloads next to the file first and swaps it in, so a failed or blocked download never leaves a broken file.
        // If the current file is in use (running, or held open by the shell or antivirus) the current one is kept.
        // validate (optional) checks the downloaded file before it replaces anything.
        // Returns true when the new file is in place, false when the current one was kept because it's in use.
        internal static async Task<bool> DownloadAndSwapAsync(WebClient webClient, string name, string url, string exePath, Func<string, bool> validate)
        {
            if (validate == null)
                throw new InvalidOperationException("A package validator is required before installing a download.");

            string downloaded = exePath + "." + Guid.NewGuid().ToString("N") + ".download";
            try
            {
                await webClient.DownloadFileTaskAsync(NoteNowEndpoints.RequireHttpsUri(url, "Download URL"), downloaded);

                if (!validate(downloaded))
                    throw new InvalidDataException("Downloaded package failed SHA-256 verification.");

                for (int attempt = 1; ; attempt++)
                {
                    try
                    {
                        NotePackageIntegrity.PromoteFile(downloaded, exePath);
                        return true;
                    }
                    catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < 5)
                    {
                        await Task.Delay(1000);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        if (!File.Exists(exePath))
                            throw;

                        NoteLogger.Warn($"{name} is in use, kept the current {Path.GetFileName(exePath)}. It updates next launch. ({ex.Message})");
                        return false;
                    }
                }
            }
            finally
            {
                try { if (File.Exists(downloaded)) File.Delete(downloaded); } catch { }
            }
        }

        // WebClient wraps the real cause ("file in use", "404", "no space") inside a generic WebException;
        // include the inner messages and the HTTP status so the log says what actually went wrong.
        internal static string DescribeError(Exception ex)
        {
            var parts = new List<string>();
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                string message = e.Message;
                if (e is WebException web && web.Response is HttpWebResponse response)
                    message += $" (HTTP {(int)response.StatusCode} {response.StatusDescription})";
                if (!parts.Contains(message))
                    parts.Add(message);
            }
            return string.Join(" -> ", parts);
        }

        // Silent background app deployment with automated cleanup of obsolete files/folders
        public static async Task AppsInstallSilentAsync(string globalDirectory)
        {
            const string jsonUrl = NoteNowEndpoints.SilentAppsManifest;
            string silentAppsPath = Path.Combine(globalDirectory, "SilentApps");

            try
            {
                Directory.CreateDirectory(silentAppsPath);
                List<SilentApps> apps;
                using (var wc = new WebClient())
                {
                    string json = await wc.DownloadStringTaskAsync(jsonUrl);
                    apps = JsonConvert.DeserializeObject<List<SilentApps>>(json);
                    if (apps == null)
                        throw new InvalidDataException("Silent application catalog is empty or invalid.");
                }

                // Validate the complete manifest before cleanup so invalid data cannot delete existing files.
                foreach (SilentApps item in apps)
                {
                    if (item == null)
                        throw new InvalidDataException("Silent application catalog contains a null entry.");

                    item.name = NoteNowPaths.GetSafeFileName(item.name, "Silent application name");
                    item.fileName = NoteNowPaths.GetSafeFileName(item.fileName, "Silent application file name");
                    item.fileExtension = (item.fileExtension ?? string.Empty).Trim().ToLowerInvariant();
                    if (item.fileExtension != "exe" && item.fileExtension != "bat")
                        throw new InvalidDataException("Unsupported silent application extension for " + item.name + ".");
                    if (!string.Equals(item.archive, "true", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.archive, "false", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid archive flag for " + item.name + ".");
                    if (!string.Equals(item.run, "true", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.run, "false", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Invalid run flag for " + item.name + ".");

                    item.url = NoteNowEndpoints.RequireHttpsUri(item.url, "Silent application download URL").AbsoluteUri;
                    item.sha256 = NotePackageIntegrity.NormalizeSha256(item.sha256, "Silent application package SHA-256");
                    item.archive = item.archive.ToLowerInvariant();
                    item.run = item.run.ToLowerInvariant();
                }

                // NoteNOW never deletes previously installed files based on a remote catalog.
                // Obsolete packages are left untouched until a dedicated, user-confirmed cleanup flow exists.

                var tasks = apps.Select(app => Task.Run(async () =>
                {
                    using (var webClient = new WebClient())
                    {
                        webClient.Headers.Add("Cache-Control", "no-cache");
                        webClient.Headers.Add("Pragma", "no-cache");

                        string appFolder = NoteNowPaths.GetSafeChildPath(silentAppsPath, app.name, "Silent application directory");
                        string appPath = NoteNowPaths.GetSafeChildPath(silentAppsPath, app.fileName + "." + app.fileExtension, "Silent application path");
                        string appZipPath = NoteNowPaths.GetSafeChildPath(appFolder, app.fileName + "." + app.fileExtension, "Silent archive executable path");
                        string versionKey = GetVersionKey(app.version) + "|" + app.sha256;
                        bool isArchive = app.archive == "true";
                        bool isOpenShell = app.name.Equals("Open-Shell", StringComparison.OrdinalIgnoreCase);

                        string versionMarkerFile = isArchive
                            ? Path.Combine(appFolder, ".version")
                            : Path.Combine(silentAppsPath, $"{app.fileName}.version");

                        bool alreadyExists = isArchive
                            ? System.IO.File.Exists(appZipPath)
                            : System.IO.File.Exists(appPath);
                        bool hasNewerVersion = HasRemoteUpdate(versionMarkerFile, versionKey);

                        if (!isOpenShell && alreadyExists && !hasNewerVersion)
                        {
                            if (app.run == "true")
                            {
                                string runPath = isArchive ? appZipPath : appPath;
                                StartSilentApp(app.name, runPath, isArchive);
                            }
                            return;
                        }

                        if (alreadyExists && hasNewerVersion)
                            NoteLogger.Info($"Updating silent app {app.name} to {versionKey}");
                        else if (!alreadyExists)
                            NoteLogger.Info("Installing silent app " + app.name);

                        if (isArchive)
                        {
                            string zip = NoteNowPaths.GetSafeChildPath(silentAppsPath, app.name + ".zip", "Silent application archive path");
                            string verifiedZip = await NotePackageIntegrity.DownloadVerifiedToTempAsync(
                                webClient, app.url, zip, app.sha256);
                            try
                            {
                                NotePackageIntegrity.ExtractAndPromoteDirectory(verifiedZip, appFolder);
                            }
                            finally
                            {
                                try { System.IO.File.Delete(verifiedZip); } catch { }
                            }
                            WriteVersionMarker(versionMarkerFile, versionKey);

                            if (app.run == "true") StartCatalogApp(app.name, appZipPath);
                        }
                        else
                        {
                            string verifiedFile = await NotePackageIntegrity.DownloadVerifiedToTempAsync(
                                webClient, app.url, appPath, app.sha256);
                            try
                            {
                                NotePackageIntegrity.PromoteFile(verifiedFile, appPath);
                            }
                            finally
                            {
                                try { if (File.Exists(verifiedFile)) File.Delete(verifiedFile); } catch { }
                            }
                            WriteVersionMarker(versionMarkerFile, versionKey + "|" + app.sha256);

                            if (app.run == "true")
                                StartSilentApp(app.name, appPath, false);
                        }
                    }
                })).ToList();

                await Task.WhenAll(tasks);
            }
            catch (Exception ex) { NoteLogger.Error(ex.ToString()); }
        }

        private static string GetVersionKey(string version)
        {
            if (!string.IsNullOrWhiteSpace(version))
                return version.Trim();

            return "1.0.0";
        }

        private static string GetRemoteFileName(string url)
        {
            try
            {
                return Uri.UnescapeDataString(Path.GetFileName(new Uri(url).AbsolutePath));
            }
            catch
            {
                return Path.GetFileName(url ?? string.Empty);
            }
        }

        // Reads dotted versions from names like EZManifest-1.2.0.zip
        private static bool TryParseFileVersion(string fileName, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(fileName)) return false;

            var match = Regex.Match(fileName, @"\d+\.\d+(?:\.\d+){0,2}");
            if (!match.Success) return false;

            if (!Version.TryParse(match.Value, out var parsed)) return false;

            version = NormalizeVersion(parsed);
            return true;
        }

        private static Version NormalizeVersion(Version version)
        {
            return new Version(
                version.Major,
                version.Minor,
                version.Build < 0 ? 0 : version.Build,
                version.Revision < 0 ? 0 : version.Revision);
        }

        private static void StartCatalogApp(string appName, string executablePath)
        {
            if (!NoteExecutionPolicy.AllowRemoteCatalogLaunch)
            {
                NoteLogger.Warn("Not auto-launching catalog app " + appName +
                    ". Review its source, then relaunch with --allow-remote-app-launch to opt in.");
                return;
            }

            NoteProcessLauncher.Start(new ProcessStartInfo { FileName = executablePath });
        }

        private static void StartSilentApp(string appName, string path, bool useShellExecute)
        {
            if (!System.IO.File.Exists(path))
                return;

            if (!NoteExecutionPolicy.AllowRemoteCatalogLaunch)
            {
                NoteLogger.Warn("Not auto-launching silent catalog app " + appName +
                    ". Review its source, then relaunch with --allow-remote-app-launch to opt in.");
                return;
            }

            NoteProcessLauncher.Start(new ProcessStartInfo
            {
                FileName = path,
                CreateNoWindow = !useShellExecute,
                WindowStyle = useShellExecute ? ProcessWindowStyle.Normal : ProcessWindowStyle.Hidden
            });
        }

        private static readonly Version BaselineVersion = new Version(1, 0, 0, 0);

        private static bool HasRemoteUpdate(string versionMarkerFile, string versionKey)
        {
            if (string.IsNullOrWhiteSpace(versionKey))
                return false;

            if (!System.IO.File.Exists(versionMarkerFile))
                return true;

            string localText = System.IO.File.ReadAllText(versionMarkerFile).Trim();
            string remoteVersionText = versionKey.Split('|')[0];
            string localVersionText = localText.Split('|')[0];

            if (!TryParseFileVersion(remoteVersionText, out var remoteVersion))
                throw new InvalidDataException("Remote package version is invalid.");

            if (!TryParseFileVersion(localVersionText, out var localVersion))
                return true;

            // Do not permit a remote catalog to silently downgrade an installed package.
            if (remoteVersion < localVersion)
                throw new InvalidDataException("Package downgrade was rejected.");

            if (remoteVersion > localVersion)
                return true;

            // Same semantic version but different bytes is a package replacement.
            return !string.Equals(localText, versionKey, StringComparison.OrdinalIgnoreCase);
        }

        private static void WriteVersionMarker(string versionMarkerFile, string remoteFileName)
        {
            try
            {
                string directory = Path.GetDirectoryName(versionMarkerFile);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                System.IO.File.WriteAllText(versionMarkerFile, remoteFileName);
            }
            catch (Exception ex) { NoteLogger.Error($"Failed to write version marker: {ex.Message}"); }
        }

        private static void SafeDeleteDirectory(string path, int retries = 3)
        {
            if (!Directory.Exists(path)) return;

            for (int i = 0; i < retries; i++)
            {
                try
                {
                    Directory.Delete(path, true);
                    return;
                }
                catch
                {
                    System.Threading.Thread.Sleep(1000);
                }
            }
        }

        // Makes sure a desktop shortcut that is needed exists and points at the right exe, without touching good ones:
        // - On the desktop with the right path: left alone (recreating it would move the icon to a new spot).
        // - On the desktop with a different path, or unreadable: recreated with the right path.
        // - Not on the desktop but in the saved shortcuts (Shortcuts or Backup Shortcuts): left alone. Saved ones are
        //   restored by the shortcut sync, and a shortcut the user deleted stays deleted.
        // - Nowhere: created.
        // acceptedTargets lists extra paths that also count as right (e.g. the GFN real path of the Steam folder).
        public static void EnsureDesktopShortcut(string name, string globalDirectory, string desktopPath, string target, string workDir, params string[] acceptedTargets)
        {
            if (System.IO.File.Exists(desktopPath))
            {
                if (ShortcutPointsTo(desktopPath, target, acceptedTargets))
                    return;

                CreateShortcut(name, desktopPath, target, workDir, false);
                NoteLogger.Info($"{name} shortcut pointed somewhere else. Recreated it.");
                return;
            }

            if (BackgroundTasks.HasSavedShortcut(globalDirectory, Path.GetFileName(desktopPath)))
                return;

            CreateShortcut(name, desktopPath, target, workDir, false);
            NoteLogger.Info($"{name} shortcut created.");
        }

        private static bool ShortcutPointsTo(string lnkPath, string target, string[] acceptedTargets)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic lnk = shell.CreateShortcut(lnkPath);
                string current = Convert.ToString(lnk.TargetPath) ?? "";
                if (current.Length == 0)
                    return false;

                string normalized = Path.GetFullPath(current).TrimEnd('\\');
                foreach (string candidate in new[] { target }.Concat(acceptedTargets ?? new string[0]))
                {
                    if (string.Equals(normalized, Path.GetFullPath(candidate).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        // Generates Windows shortcuts. Existing icon, arguments, and hotkey are kept unless keepExisting is false.
        public static void CreateShortcut(string name, string path, string target, string workDir)
        {
            CreateShortcut(name, path, target, workDir, true);
        }

        public static void CreateShortcut(string name, string path, string target, string workDir, bool keepExisting)
        {
            string arguments = "";
            string iconLocation = "";
            string description = "";
            string hotkey = "";
            int windowStyle = 1;

            try
            {
                if (keepExisting && System.IO.File.Exists(path))
                {
                    Type readerType = Type.GetTypeFromProgID("WScript.Shell");
                    dynamic readerShell = Activator.CreateInstance(readerType);
                    dynamic existing = readerShell.CreateShortcut(path);
                    arguments = Convert.ToString(existing.Arguments) ?? "";
                    iconLocation = Convert.ToString(existing.IconLocation) ?? "";
                    description = Convert.ToString(existing.Description) ?? "";
                    hotkey = Convert.ToString(existing.Hotkey) ?? "";
                    windowStyle = Convert.ToInt32(existing.WindowStyle);
                }
            }
            catch { }

            // Attempt to remove dead/corrupt shortcut to enforce generation of a new Volume GUID
            for (int i = 0; i < 5; i++)
            {
                try 
                { 
                    if (System.IO.File.Exists(path)) System.IO.File.Delete(path); 
                    break; 
                } 
                catch { Thread.Sleep(200); }
            }

            try 
            {
                // Instantiate WScript.Shell without Interop dependencies to prevent COM thread crashes
                Type tWsh = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(tWsh);
                var lnk = shell.CreateShortcut(path);
                lnk.TargetPath = target;
                lnk.Arguments = arguments;
                lnk.WorkingDirectory = workDir;
                lnk.WindowStyle = windowStyle;
                if (!string.IsNullOrEmpty(description))
                    lnk.Description = description;
                if (!string.IsNullOrEmpty(hotkey))
                    lnk.Hotkey = hotkey;
                if (!string.IsNullOrEmpty(iconLocation))
                    lnk.IconLocation = iconLocation;
                lnk.Save();
            }
            catch (Exception ex) { NoteLogger.Error($"Shortcut creation failed for {name}: {ex.Message}"); }
        }
    }
}
