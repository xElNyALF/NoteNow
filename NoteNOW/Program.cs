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
            bool enableSystemCustomization = false;
            bool allowRemoteAppLaunch = false;
            bool showHelp = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--diagnostics", StringComparison.OrdinalIgnoreCase))
                    diagnosticsMode = true;
                if (args[i].Equals("--self-test", StringComparison.OrdinalIgnoreCase))
                    selfTestMode = true;
                if (args[i].Equals("--allow-remote-app-launch", StringComparison.OrdinalIgnoreCase))
                    allowRemoteAppLaunch = true;
                if (args[i].Equals("--enable-system-customization", StringComparison.OrdinalIgnoreCase))
                    enableSystemCustomization = true;
                if (args[i].Equals("--help", StringComparison.OrdinalIgnoreCase) ||
                    args[i].Equals("-h", StringComparison.OrdinalIgnoreCase))
                    showHelp = true;

                if ((args[i] == "--apps-json" || args[i] == "-a") && i + 1 < args.Length)
                {
                    customAppsJsonPath = args[i + 1]; i++;
                }
            }

            NoteExecutionPolicy.AllowRemoteCatalogLaunch = allowRemoteAppLaunch;

            if (showHelp)
            {
                Console.WriteLine("Usage:");
                Console.WriteLine("  NoteNOW.exe --diagnostics");
                Console.WriteLine("  NoteNOW.exe --self-test");
                Console.WriteLine("  NoteNOW.exe --enable-system-customization");
                Console.WriteLine("  NoteNOW.exe --enable-system-customization --allow-remote-app-launch");
                Console.WriteLine("  Optional: --apps-json <path>");
                Console.WriteLine();
                Console.WriteLine("System customization is opt-in and requires an interactive APPLY confirmation.");
                Console.WriteLine("Remote catalog apps are not auto-launched unless explicitly opted in.");
                return;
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
                    Console.WriteLine("SELF-TEST PASSED: ZIP extraction, manifest paths, HTTPS URLs, and SHA-256 integrity.");
                    return;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("SELF-TEST FAILED: " + ex);
                    Environment.ExitCode = 1;
                    return;
                }
            }

            // A normal invocation is read-only. The complete workflow must be explicitly enabled.
            if (!enableSystemCustomization)
            {
                Console.WriteLine("NoteNOW is in safe mode. No installs, registry writes, desktop changes, or background services were started.");
                Console.WriteLine("Use --enable-system-customization only after reviewing the project and its upstream dependencies.");
                return;
            }

            // Reject unsupported environments before starting any process/overlay monitoring.
            if (!Directory.Exists(@"C:\Asgard"))
            {
                Console.WriteLine("[!] Not a GeForce NOW environment. No system changes were started. Exiting...");
                await Task.Delay(3000);
                return;
            }

            // The supported runtime is restricted to the detected GeForce NOW session.

            // Require a second, interactive confirmation before making system-level changes.
            Console.WriteLine("WARNING: this mode may change desktop settings, registry values, shortcuts, and installed files.");
            Console.WriteLine("It is intended only for a supported, disposable GeForce NOW session.");
            Console.Write("Type APPLY to continue: ");
            string confirmation = Console.ReadLine();
            if (!string.Equals(confirmation, "APPLY", StringComparison.Ordinal))
            {
                Console.WriteLine("Confirmation not received. No system customization was started.");
                return;
            }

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
                Console.Error.WriteLine("[!] Could not acquire the shared-session safety lock. Another compatible app may be running, or the lock could not be checked. No system changes were started.");
                Environment.ExitCode = 2;
                return;
            }

            await Startup();

            // Overlay stays loaded. Drop its process hooks before anything else is started.

            // Load configuration once to share settings across modules
            NoteSettings.Load();

            // Capture the current user's registry settings before any NoteNOW customization.
            if (!await AutoPersist.BackupDesktopRegistry(cts.Token, globalDirectory))
            {
                NoteLogger.Error("Initial registry backup could not be completed. System customization has been stopped.");
                return;
            }

            // Environment changes begin only after the initial backup has completed.
            BackgroundTasks.EnvironmentSetup();

            // Fire and forget non-blocking background services
            _ = BackgroundTasks.StartShortcutsSavingAsync(globalDirectory, cts.Token);

            // Legacy high-impact behaviors remain disabled:
            // - never terminate Easy Anti-Cheat or Steam processes;
            // - never close the default GFN desktop shell before a verified replacement is ready;
            // - never delete localconfig.vdf to remove Steam launch options.
            // Automatic runtime downloads are disabled until Microsoft packages are pinned to trusted release metadata.
            try
            {
                NvidiaManager.SetMaximumPerformancePowerMode();
            }
            catch (Exception ex)
            {
                NoteLogger.Warn("NVIDIA power-management preference was not changed: " + ex.Message);
            }

            Task installs = Task.WhenAll(
                DesktopInstaller.DesktopInstallAsync(globalDirectory),
                AppInstaller.AppsInstallAsync(globalDirectory, customAppsJsonPath),
                AppInstaller.AppsInstallSilentAsync(globalDirectory)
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
            catch (Exception ex)
            {
                Console.Error.WriteLine("[!] Safety lock check failed: " + ex.Message);
                return false; // fail closed when session exclusivity is unknown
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