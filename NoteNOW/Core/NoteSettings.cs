using System;

namespace NoteNOW
{
    internal static class NoteSettings
    {
        public static bool SkipSeelenUiExecution { get; private set; }
        public static bool BingWallpaperEnabled { get; private set; }
        public static bool SteamSilentLaunch { get; private set; }
        public static bool SteamInput { get; private set; }
        public static bool SalsaSteam { get; private set; }

        public static void Load()
        {
            bool steamSilent;
            bool bingWallpaper;
            bool steamInput;
            bool salsaSteam;
            if (!NoteSettingsApply.TryReadHostFlags(out steamSilent, out bingWallpaper, out steamInput, out salsaSteam))
                return;

            SteamSilentLaunch = steamSilent;
            BingWallpaperEnabled = bingWallpaper;
            SteamInput = steamInput;
            SalsaSteam = salsaSteam;

            // Always say which Steam this launch uses, so a log shows whether the toggle was read.
            if (salsaSteam)
                NoteLogger.Info("64-bit Steam (SalsaSteam) enabled from NoteNOWSettings.json.");
            else
                NoteLogger.Info("64-bit Steam (SalsaSteam) is off in NoteNOWSettings.json (salsaSteam missing or false). Using the original Steam.");

            if (steamSilent)
                NoteLogger.Info("Steam silent launch enabled from NoteNOWSettings.json.");
            if (steamInput)
                NoteLogger.Info("Steam Input left enabled from NoteNOWSettings.json.");
            if (bingWallpaper)
                NoteLogger.Info("Bing wallpaper of the day enabled from NoteNOWSettings.json.");
        }
    }
}
