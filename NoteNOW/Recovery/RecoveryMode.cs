using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NoteNOW
{
    internal class RecoveryMode
    {
        private class MenuOption
        {
            public string Text { get; }
            public Func<Task> Action { get; }

            public MenuOption(string text, Func<Task> action)
            {
                Text = text;
                Action = action;
            }
        }

        public static async Task ShowRecoveryPrompt()
        {
            Console.Clear();

            var options = new[]
            {
                new MenuOption(
                    "Factory reset (This removes only the NoteNOW installation folder.)",
                    FactoryReset),

                new MenuOption(
                    "Restore default shortcuts",
                    RestoreShortcuts),

                new MenuOption(
                    "Explorer++ (temporarily unavailable: package verification pending)",
                    InstallExplorer),

                new MenuOption(
                    "System Informer (temporarily unavailable: package verification pending)",
                    InstallSystemInformer),

                new MenuOption(
                    "Exit",
                    Exit)
            };

            int selected = 0;

            // Resize console
            int requiredWidth = Math.Min(
                options.Max(o => o.Text.Length) + 6,
                Console.LargestWindowWidth);

            int requiredHeight = Math.Min(20, Console.LargestWindowHeight);

            if (Console.BufferWidth < requiredWidth)
                Console.SetBufferSize(requiredWidth, Console.BufferHeight);

            Console.SetWindowSize(requiredWidth, requiredHeight);

            while (true)
            {
                Console.Clear();
                Console.WriteLine("Select an option (use arrows to navigate):\n");

                for (int i = 0; i < options.Length; i++)
                {
                    if (i == selected)
                    {
                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.WriteLine($"> {options[i].Text}");
                        Console.ResetColor();
                    }
                    else
                    {
                        Console.WriteLine($"  {options[i].Text}");
                    }
                }

                switch (Console.ReadKey(true).Key)
                {
                    case ConsoleKey.UpArrow:
                        selected = (selected - 1 + options.Length) % options.Length;
                        break;

                    case ConsoleKey.DownArrow:
                        selected = (selected + 1) % options.Length;
                        break;

                    case ConsoleKey.Enter:
                        Console.Clear();
                        await options[selected].Action();
                        continue;
                }
            }
        }

        static Task FactoryReset()
        {
            Console.WriteLine("Factory Reset selected.");

            string globalDirectory = NoteNowPaths.InstallRoot;
            if (!Directory.Exists(globalDirectory))
            {
                NoteLogger.Error($"NoteNOW directory '{globalDirectory}' does not exist.");
                Thread.Sleep(3000);
                return Task.CompletedTask;
            }

            try
            {
                NoteNowPaths.DeleteInstallDirectory();
            }
            catch (Exception ex)
            {
                NoteLogger.Error("Factory reset failed: " + ex.Message);
                Thread.Sleep(3000);
                return Task.CompletedTask;
            }

            Console.Clear();
            NoteProcessLauncher.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c start \"\" \"" + Process.GetCurrentProcess().MainModule.FileName + "\""
            });
            Environment.Exit(0);
            return Task.CompletedTask;
        }

        static async Task RestoreShortcuts()
        {
            Console.WriteLine("Restore shortcuts selected.");

            const string jsonUrl = NoteNowEndpoints.RecoveryAppsManifest;

            try
            {
                string globalDirectory = NoteNowPaths.InstallRoot;

                if (!Directory.Exists(globalDirectory))
                {
                    NoteLogger.Error($"NoteNOW directory '{globalDirectory}' does not exist.");
                    Thread.Sleep(3000);
                    return;
                }

                using (var wc = new WebClient())
                {
                    string json = await wc.DownloadStringTaskAsync(jsonUrl);
                    var apps = JsonConvert.DeserializeObject<List<Apps>>(json);
                    if (apps == null)
                        throw new InvalidDataException("Recovery application catalog is empty or invalid.");

                    foreach (var app in apps)
                    {
                        if (app == null)
                            throw new InvalidDataException("Recovery application catalog contains a null entry.");

                        app.name = NoteNowPaths.GetSafeFileName(app.name, "Recovery application name");
                        app.exeName = NoteNowPaths.GetSafeFileName(app.exeName, "Recovery executable name");
                        app.fileExtension = (app.fileExtension ?? string.Empty).Trim().ToLowerInvariant();
                        if (app.fileExtension != "zip" && app.fileExtension != "exe")
                            throw new InvalidDataException("Unsupported recovery application type for " + app.name + ".");

                        string desktopPath = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                            app.name + ".lnk");

                        string targetPath = app.fileExtension == "zip"
                            ? NoteNowPaths.GetSafeChildPath(
                                NoteNowPaths.GetSafeChildPath(globalDirectory, app.name, "Recovery application directory"),
                                app.exeName, "Recovery executable path")
                            : NoteNowPaths.GetSafeChildPath(globalDirectory, app.exeName, "Recovery executable path");

                        RestoreDefaultShortcut(
                            globalDirectory,
                            app.name,
                            desktopPath,
                            targetPath,
                            Path.GetDirectoryName(targetPath));
                    }

                    RestoreDefaultShortcut(
                        globalDirectory,
                        "Steam",
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Steam.lnk"),
                        @"C:\Program Files (x86)\Steam\steam.exe",
                        @"C:\Program Files (x86)\Steam");
                }

                Console.Clear();

                NoteProcessLauncher.Start(new ProcessStartInfo { FileName = "cmd.exe", Arguments = "/c start \"\" \"" + Process.GetCurrentProcess().MainModule.FileName + "\"" });
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                NoteLogger.Error(ex.ToString());
            }
        }

        private static void RestoreDefaultShortcut(
            string globalDirectory,
            string name,
            string desktopPath,
            string targetPath,
            string workDir)
        {
            string fileName = Path.GetFileName(desktopPath);
            BackgroundTasks.ClearSavedShortcut(globalDirectory, fileName);
            TryDeleteFile(desktopPath);

            if (!File.Exists(targetPath))
                return;

            AppInstaller.CreateShortcut(name, desktopPath, targetPath, workDir, false);
            BackgroundTasks.RememberDesktopShortcut(globalDirectory, desktopPath);
            ReplacePinnedShortcut(desktopPath);
            NoteLogger.Info("Restored default shortcut: " + fileName);
        }

        private static void ReplacePinnedShortcut(string desktopPath)
        {
            if (!File.Exists(desktopPath))
                return;

            string pinnedDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OpenShell",
                "Pinned");
            Directory.CreateDirectory(pinnedDir);

            string pinned = Path.Combine(pinnedDir, Path.GetFileName(desktopPath));
            TryDeleteFile(pinned);
            File.Copy(desktopPath, pinned, true);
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

        static Task InstallExplorer()
        {
            Console.WriteLine("Explorer++ installation is disabled until NoteNOW publishes a package with verified integrity metadata.");
            Thread.Sleep(3000);
            return Task.CompletedTask;
        }

        static Task InstallSystemInformer()
        {
            Console.WriteLine("System Informer installation is disabled until NoteNOW publishes a package with verified integrity metadata.");
            Thread.Sleep(3000);
            return Task.CompletedTask;
        }

        private static Task Exit()
        {
            Environment.Exit(0);
            return Task.CompletedTask; // Unreachable, but satisfies the compiler
        }
    }
}