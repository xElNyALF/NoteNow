using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace NoteNOW
{
    /// <summary>
    /// Extracts ZIP archives while rejecting traversal, rooted paths, NTFS alternate
    /// data streams, symbolic links, duplicate destinations, and unreasonable archive sizes.
    /// </summary>
    internal static class SafeZipExtractor
    {
        private const int MaxEntries = 100000;
        private const long MaxEntryBytes = 1073741824L;
        private const long MaxTotalBytes = 4294967296L;

        private sealed class PlannedEntry
        {
            public ZipArchiveEntry Entry { get; set; }
            public string Destination { get; set; }
            public bool IsDirectory { get; set; }
        }

        public static void ExtractToDirectory(string zipPath, string destinationDirectory)
        {
            if (string.IsNullOrWhiteSpace(zipPath))
                throw new ArgumentException("ZIP path is required.", nameof(zipPath));
            if (string.IsNullOrWhiteSpace(destinationDirectory))
                throw new ArgumentException("Destination directory is required.", nameof(destinationDirectory));
            if (!File.Exists(zipPath))
                throw new FileNotFoundException("ZIP archive was not found.", zipPath);

            string root = Path.GetFullPath(destinationDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (root.Length == 0)
                throw new InvalidDataException("A filesystem root cannot be an extraction destination.");

            string rootPrefix = root + Path.DirectorySeparatorChar;
            var planned = new List<PlannedEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0;

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                if (archive.Entries.Count > MaxEntries)
                    throw new InvalidDataException("ZIP archive contains too many entries.");

                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string rawName = entry.FullName ?? string.Empty;
                    if (rawName.Length == 0 || rawName.IndexOf('\0') >= 0)
                        throw new InvalidDataException("ZIP archive contains an empty or invalid entry name.");

                    string normalized = rawName.Replace('\\', '/');
                    if (normalized.StartsWith("/", StringComparison.Ordinal) ||
                        Path.IsPathRooted(rawName) || normalized.IndexOf(':') >= 0)
                        throw new InvalidDataException("ZIP entry uses a rooted path or alternate data stream: " + rawName);

                    bool isDirectory = normalized.EndsWith("/", StringComparison.Ordinal) ||
                        string.IsNullOrEmpty(entry.Name) ||
                        (entry.ExternalAttributes & (int)FileAttributes.Directory) != 0;
                    string relative = isDirectory ? normalized.TrimEnd('/') : normalized;

                    if (relative.Length == 0)
                        throw new InvalidDataException("ZIP entry resolves to the destination root.");

                    foreach (string segment in relative.Split('/'))
                    {
                        if (segment.Length == 0 || segment == "." || segment == ".." ||
                            segment.EndsWith(".", StringComparison.Ordinal) ||
                            segment.EndsWith(" ", StringComparison.Ordinal) ||
                            segment.Any(ch => ch < 32 || Path.GetInvalidFileNameChars().Contains(ch)) ||
                            IsReservedWindowsDeviceName(segment.Split('.')[0]))
                            throw new InvalidDataException("ZIP entry contains an unsafe path segment: " + rawName);
                    }

                    int unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
                    if (unixMode == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("ZIP symbolic links and reparse points are not accepted: " + rawName);

                    if (!isDirectory)
                    {
                        if (entry.Length < 0 || entry.Length > MaxEntryBytes)
                            throw new InvalidDataException("ZIP entry exceeds the permitted size: " + rawName);
                        checked { totalBytes += entry.Length; }
                        if (totalBytes > MaxTotalBytes)
                            throw new InvalidDataException("ZIP archive exceeds the permitted expanded size.");
                    }

                    string destination = Path.GetFullPath(Path.Combine(
                        root, relative.Replace('/', Path.DirectorySeparatorChar)));
                    if (!destination.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("ZIP entry escapes the extraction directory: " + rawName);

                    if (!seen.Add(destination.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
                        throw new InvalidDataException("ZIP archive contains duplicate destinations: " + rawName);

                    planned.Add(new PlannedEntry
                    {
                        Entry = entry,
                        Destination = destination,
                        IsDirectory = isDirectory
                    });
                }

                // Validate the whole archive before writing its first entry.
                Directory.CreateDirectory(root);

                foreach (PlannedEntry item in planned)
                {
                    if (item.IsDirectory)
                    {
                        Directory.CreateDirectory(item.Destination);
                        continue;
                    }

                    string parent = Path.GetDirectoryName(item.Destination);
                    bool parentIsRoot = string.Equals(parent, root, StringComparison.OrdinalIgnoreCase);
                    if (string.IsNullOrEmpty(parent) ||
                        (!parentIsRoot && !parent.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("ZIP entry has an invalid parent directory.");

                    Directory.CreateDirectory(parent);
                    if (Directory.Exists(item.Destination))
                        throw new IOException("A directory already exists at a ZIP file destination.");

                    using (Stream source = item.Entry.Open())
                    using (var target = new FileStream(item.Destination, FileMode.Create, FileAccess.Write, FileShare.None))
                        source.CopyTo(target);
                }
            }
        }

        public static void RunSelfTests()
        {
            string testRoot = Path.Combine(Path.GetTempPath(), "NoteNOW-ZipSafety-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testRoot);

            try
            {
                string validZip = Path.Combine(testRoot, "valid.zip");
                CreateTestArchive(validZip, new[] { new KeyValuePair<string, string>("nested/data.txt", "NoteNOW safe extraction test") });

                string validDestination = Path.Combine(testRoot, "valid");
                ExtractToDirectory(validZip, validDestination);
                string extracted = File.ReadAllText(Path.Combine(validDestination, "nested", "data.txt"));
                if (extracted != "NoteNOW safe extraction test")
                    throw new InvalidOperationException("Valid ZIP extraction self-test failed.");

                string traversalZip = Path.Combine(testRoot, "traversal.zip");
                CreateTestArchive(traversalZip, new[] { new KeyValuePair<string, string>("../escape.txt", "must not be written") });
                string traversalDestination = Path.Combine(testRoot, "traversal");
                ExpectRejected(traversalZip, traversalDestination);
                if (File.Exists(Path.Combine(testRoot, "escape.txt")))
                    throw new InvalidOperationException("ZIP traversal self-test wrote outside its destination.");

                string absoluteZip = Path.Combine(testRoot, "absolute.zip");
                CreateTestArchive(absoluteZip, new[] { new KeyValuePair<string, string>("C:/escape.txt", "must not be written") });
                ExpectRejected(absoluteZip, Path.Combine(testRoot, "absolute"));

                string duplicateZip = Path.Combine(testRoot, "duplicate.zip");
                CreateTestArchive(duplicateZip, new[]
                {
                    new KeyValuePair<string, string>("duplicate.txt", "first"),
                    new KeyValuePair<string, string>("duplicate.txt", "second")
                });
                ExpectRejected(duplicateZip, Path.Combine(testRoot, "duplicate"));

                string symlinkZip = Path.Combine(testRoot, "symlink.zip");
                using (var stream = new FileStream(symlinkZip, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry link = archive.CreateEntry("link");
                    link.ExternalAttributes = unchecked((int)0xA0000000) | (int)FileAttributes.ReparsePoint;
                    using (Stream writer = link.Open())
                    {
                        byte[] target = System.Text.Encoding.UTF8.GetBytes("target");
                        writer.Write(target, 0, target.Length);
                    }
                }
                ExpectRejected(symlinkZip, Path.Combine(testRoot, "symlink"));

                NoteNowPaths.GetSafeFileName("safe-name.exe", "self-test");
                ExpectPathRejected(() => NoteNowPaths.GetSafeFileName("..", "self-test"));
                ExpectPathRejected(() => NoteNowPaths.GetSafeChildPath(testRoot, "../escape", "self-test"));
                ExpectPathRejected(() => NoteNowPaths.GetSafeInstallDirectoryPath(testRoot, "State", "self-test"));
                ExpectPathRejected(() => NoteNowPaths.GetSafeInstallDirectoryPath(testRoot, "SilentApps", "self-test"));
                ExpectPathRejected(() => NoteNowPaths.GetSafeInstallRootFilePath(testRoot, "NoteNOW.exe", "self-test"));
                ExpectPathRejected(() => NoteNowPaths.GetSafeInstallRootFilePath(testRoot, "NoteNOWSettings.json", "self-test"));
                NoteNowEndpoints.RequireHttpsUri("https://example.com/package.zip", "self-test");
                ExpectPathRejected(() => NoteNowEndpoints.RequireHttpsUri("http://example.com/package.zip", "self-test"));
                NotePackageIntegrity.RunSelfTests();
                NoteSignedManifestVerifier.RunSelfTests();
                NoteManifestSequenceStore.RunSelfTests();
                NoteSignedManifestCatalog.RunSelfTests();
                NoteCatalogValidators.RunSelfTests();
            }
            finally
            {
                try
                {
                    if (Directory.Exists(testRoot))
                        Directory.Delete(testRoot, true);
                }
                catch { }
            }
        }

        private static void CreateTestArchive(string path, IEnumerable<KeyValuePair<string, string>> entries)
        {
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (KeyValuePair<string, string> item in entries)
                {
                    ZipArchiveEntry entry = archive.CreateEntry(item.Key);
                    using (Stream writer = entry.Open())
                    {
                        byte[] content = System.Text.Encoding.UTF8.GetBytes(item.Value);
                        writer.Write(content, 0, content.Length);
                    }
                }
            }
        }

        private static void ExpectRejected(string zipPath, string destination)
        {
            try
            {
                ExtractToDirectory(zipPath, destination);
            }
            catch (InvalidDataException)
            {
                return;
            }

            throw new InvalidOperationException("Unsafe ZIP was not rejected: " + Path.GetFileName(zipPath));
        }

        private static void ExpectPathRejected(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
            {
                return;
            }

            throw new InvalidOperationException("Unsafe path or URL was not rejected.");
        }

        private static bool IsReservedWindowsDeviceName(string name)
        {
            if (name.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("NUL", StringComparison.OrdinalIgnoreCase))
                return true;

            for (int i = 1; i <= 9; i++)
            {
                if (name.Equals("COM" + i, StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("LPT" + i, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}