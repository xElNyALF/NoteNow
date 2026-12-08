using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace NoteNOW
{
    internal class Program
    {
        private static string CurrentVersion()
        {
            var info = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                typeof(Program).Assembly,
                typeof(AssemblyInformationalVersionAttribute));
            if (info != null && info.InformationalVersion.Length > 0)
                return info.InformationalVersion;

            Version version = typeof(Program).Assembly.GetName().Version;
            return version.ToString(3);
        }

        private static string globalDirectory = "";
        private static string currentPath = Directory.GetCurrentDirectory();
        private static readonly CancellationTokenSource cts = new CancellationTokenSource();
        private static string customAppsJsonPath = null;

        [STAThread]
        static async Task Main(string[] args)
        {
            string noteNowTitle = "NoteNOW V" + CurrentVersion();

            Console.Title = noteNowTitle;

            bool diagnosticsMode = false;
            bool selfTestMode = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--diagnostics", StringComparison.OrdinalIgnoreCase))
                    diagnosticsMode = true;
                if (args[i].Equals("--self-test", StringComparison.OrdinalIgnoreCase))
                    selfTestMode = true;

                if ((args[i] == "--apps-json" || args[i] == "-a") && i + 1 < args.Length)
                {
                    customAppsJsonPath = args[i + 1]; i++;
                }
            }

            Console.WriteLine(noteNowTitle);
            Console.WriteLine("Non-commercial community fork of SalsaNOW. Not an official NVIDIA product.");
            Console.WriteLine("");

            // Read-only preflight: no overlay hooks, downloads, registry changes, or background workers.
            if (diagnosticsMode)
            {
                RunDiagnostics();
                return;
            }

            if (selfTestMode)
            {
                try
                {
                    SafeZipExtractor.RunSelfTests();
                    Console.WriteLine("SELF-TEST PASSED: ZIP extraction and manifest path validation.");
                    return;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("SELF-TEST FAILED: " + ex);
                    Environment.ExitCode = 1;
                    return;
                }
            }

            // Reject unsupported environments before starting any process/overlay monitoring.
            if (!Directory.Exists(@"C:\Asgard"))
            {
                Console.WriteLine("[!] Not a GeForce NOW environment. No system changes were started. Exiting...");
                await Task.Delay(3000);
                return;
            }

            // This remains mandatory inside the supported GeForce NOW session.
            // Do not alter the environment inherited by Steam or SalsaSteam.
            SteamDetach.RemoveSteamEnvironments();

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
            // Keep the platform's normal TLS certificate-chain and hostname validation enabled.
            ServicePointManager.DefaultConnectionLimit = 32;
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.UseNagleAlgorithm = false;

            // Recovery mode prompt
            const string text = "Press DEL key for recovery mode";
            DateTime start = DateTime.Now;
            DateTime end = start.AddSeconds(1.5);

            while (DateTime.Now < end)
            {
                if (Console.KeyAvailable)
                {
                    var key = Console.ReadKey(true);

                    if (key.Key == ConsoleKey.Delete)
                    {
                        // Clear the prompt line
                        Console.Write("\r" + new string(' ', Console.BufferWidth - 1) + "\r");

                        Console.WriteLine("Recovery mode selected.");
                        await RecoveryMode.ShowRecoveryPrompt();
                        return;
                    }
                }

                int dots = Math.Min((int)(DateTime.Now - start).TotalSeconds + 1, 3);

                Console.Write($"\r{text}{new string('.', dots)}");

                Thread.Sleep(10);
            }

            // Clear the prompt line before continuing
            Console.Write("\r" + new string(' ', Console.BufferWidth - 1) + "\r");

            // Keep the legacy mutex name during migration so NoteNOW and SalsaNOW cannot
            // accidentally manage the same Steam and desktop session at the same time.
            if (!TryAcquireSingleInstance())
            {
                Console.WriteLine("[!] NoteNOW is already running. Exiting...");
                await Task.Delay(3000); Environment.Exit(0);
            }

            await Startup();

            // Overlay stays loaded. Drop its process hooks before anything else is started.
            SteamDetach.DisarmOverlay();

            // Load configuration once to share settings across modules
            NoteSettings.Load();

            _ = Task.Run(() => BackgroundTasks.EnvironmentSetup());

            // Apply registry changes and backup desktop registry
            _ = AutoPersist.BackupDesktopRegistry(cts.Token, globalDirectory);
            _ = AutoPersist.ApplyCustomRegistryFiles(globalDirectory);
            _ = AutoPersist.SetupGameSavesAsync(globalDirectory);

            // Fire and forget non-blocking background services
            _ = BackgroundTasks.StartShortcutsSavingAsync(globalDirectory, cts.Token);
            _ = BackgroundTasks.StartTerminateGFNExplorerShellAsync(cts.Token);
            _ = BackgroundTasks.StartEacWatcherAsync(cts.Token);
            _ = BackgroundTasks.StartBrickPreventionAsync(cts.Token);
            _ = DotNetInstaller.StartDotNetInstallAsync(cts.Token);
            _ = Task.Run(() => NvidiaManager.EnableRTX());

            Task installs = Task.WhenAll(
                DesktopInstaller.DesktopInstallAsync(globalDirectory),
                AppInstaller.AppsInstallAsync(globalDirectory, customAppsJsonPath),
                AppInstaller.AppsInstallSilentAsync(globalDirectory),
                StartSteamAsync(globalDirectory)
            );

            await installs;
            await FinalBackgroundTasks.FinalTasks(globalDirectory, cts.Token);
            await JumpIntoAction.StartAsync();

            try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (TaskCanceledException) { }
        }

        private static void RunDiagnostics()
        {
            Console.WriteLine("READ-ONLY DIAGNOSTICS");
            Console.WriteLine("--------------------");
            Console.WriteLine("Version: " + CurrentVersion());
            Console.WriteLine("Process architecture: " + (Environment.Is64BitProcess ? "x64" : "x86"));
            Console.WriteLine("Runtime: " + Environment.Version);
            Console.WriteLine("GFN marker (C:\\Asgard): " + (Directory.Exists(@"C:\Asgard") ? "Detected" : "Not detected"));
            Console.WriteLine("I: drive: " + (Directory.Exists(@"I:") ? "Available" : "Not available"));
            Console.WriteLine("Local AppData: " + Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            Console.WriteLine("Executable: " + Assembly.GetExecutingAssembly().Location);

            try
            {
                Console.WriteLine("NoteNOW data directory: " + NoteNowPaths.InstallRoot);
            }
            catch (Exception ex)
            {
                Console.WriteLine("NoteNOW data directory: unavailable (" + ex.Message + ")");
            }

            Console.WriteLine();
            Console.WriteLine("Diagnostics completed. No files, registry values, processes, or overlay hooks were changed.");
            Console.WriteLine("No network requests were made.");
        }

        // SalsaSteamStartup.exe is installed and its desktop shortcut is made on every launch.
        // salsaSteam off (default): points Steam registry entries back at the original Steam if they still name
        // SalsaSteam, leaves SalsaSteam games where they are, then starts normal Steam the usual way
        // (UsgMethod.exe, steamui.zip). SalsaSteamStartup is not started.
        // salsaSteam on: none of that. SalsaSteam's games and registry are left alone and SalsaSteamLauncher
        // starts SalsaSteamStartup.exe, which launches 64-bit SalsaSteam.
        static async Task StartSteamAsync(string globalDirectory)
        {
            if (NoteSettings.SalsaSteam)
            {
                await SalsaSteamLauncher.RunAsync(globalDirectory);
                return;
            }

            await Task.WhenAll(
                SalsaSteamLauncher.InstallAsync(globalDirectory),
                StartOriginalSteamAsync(globalDirectory));
        }

        static async Task StartOriginalSteamAsync(string globalDirectory)
        {
            await SalsaSteamRevert.RunAsync();
            await SteamManager.ShutdownServerAsync(globalDirectory);
        }

        // Held for the whole run; the legacy mutex name also detects an active SalsaNOW process.
        private const string InstanceMutexName = @"Local\SalsaNOW.SingleInstance";
        private static Mutex instanceMutex;

        static bool TryAcquireSingleInstance()
        {
            try
            {
                instanceMutex = new Mutex(false, InstanceMutexName);
                return instanceMutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                return true; // the previous SalsaNOW crashed without releasing it; this run owns it now
            }
            catch
            {
                return true; // can't check: run normally rather than never starting
            }
        }

        static Task Startup()
        {
            try
            {
                globalDirectory = NoteNowPaths.InstallRoot;
                Directory.CreateDirectory(globalDirectory);

                // Initialize local logging after resolving the NoteNOW-owned root.
                NoteLogger.Initialize(globalDirectory);
                SteamDetach.LogDisarmResult();
                NoteLogger.Info($"NoteNOW data directory ready: {globalDirectory}");
            }
            catch (Exception ex)
            {
                NoteLogger.ShowFatalError(ex.Message);
                Environment.Exit(0);
            }

            return Task.CompletedTask;
        }
    }
}