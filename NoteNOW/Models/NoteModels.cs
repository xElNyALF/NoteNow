using System;
using System.Collections.Generic;

namespace NoteNOW
{
    public class Apps
    {
        public string name { get; set; }
        public string fileExtension { get; set; }
        public string exeName { get; set; }
        public string run { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
        public string version { get; set; } = "1.0.0";
    }

    public class SilentApps
    {
        public string name { get; set; }
        public string fileExtension { get; set; }
        public string fileName { get; set; }
        public string archive { get; set; }
        public string run { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
        public string version { get; set; } = "1.0.0";
    }

    public class DesktopInfo
    {
        public string name { get; set; }
        public string exeName { get; set; }
        public string taskbarFixer { get; set; }
        public string zipConfig { get; set; }
        public string run { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
    }

    public class BingPhotoOfTheDay
    {
        public string urlbase { get; set; }
        public string copyright { get; set; }
    }

    public class RegistryBackupConfig
    {
        public int BackupIntervalSeconds { get; set; } = 5;
        public List<RegistryEntry> RegistryKeys { get; set; } = new List<RegistryEntry>();
    }

    public class RegistryEntry
    {
        public string Key { get; set; }
        public string File { get; set; }
    }

}