using System;

namespace NoteNOW
{
    internal static class NoteSettings
    {
        public static bool SkipSeelenUiExecution { get; private set; }
        public static bool BingWallpaperEnabled { get; private set; }

        public static void Load()
        {
            bool bingWallpaper;
            if (!NoteSettingsApply.TryReadHostFlags(out bingWallpaper))
                return;

            BingWallpaperEnabled = bingWallpaper;
            if (bingWallpaper)
                NoteLogger.Info("Bing wallpaper of the day enabled from NoteNOWSettings.json.");
        }
    }
}
