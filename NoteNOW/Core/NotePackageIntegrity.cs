using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NoteNOW
{
    /// <summary>
    /// Verifies package bytes against a required SHA-256 value before they are installed.
    /// A digest supplied by an unsigned remote manifest detects corruption but does not
    /// authenticate the publisher; signed manifests are a separate release requirement.
    /// </summary>
    internal static class NotePackageIntegrity
    {
        private static readonly Regex Sha256Pattern = new Regex(
            @"\A[0-9a-fA-F]{64}\z",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public static string NormalizeSha256(string value, string description)
        {
            if (string.IsNullOrWhiteSpace(value) || !Sha256Pattern.IsMatch(value.Trim()))
                throw new InvalidDataException(description + " must contain exactly 64 hexadecimal SHA-256 characters.");

            return value.Trim().ToUpperInvariant();
        }

        public static bool VerifyFile(string path, string expectedSha256)
        {
            string expected = NormalizeSha256(expectedSha256, "Expected SHA-256");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha256 = SHA256.Create())
            {
                byte[] digest = sha256.ComputeHash(stream);
                string actual = BitConverter.ToString(digest).Replace("-", string.Empty);
                return FixedTimeHexEquals(actual, expected);
            }
        }

        public static async Task<string> DownloadVerifiedToTempAsync(
            WebClient client,
            string url,
            string destinationPath,
            string expectedSha256)
        {
            if (client == null)
                throw new ArgumentNullException(nameof(client));

            string expected = NormalizeSha256(expectedSha256, "Package SHA-256");
            Uri uri = NoteNowEndpoints.RequireHttpsUri(url, "Package download URL");
            string directory = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
            if (string.IsNullOrEmpty(directory))
                throw new InvalidDataException("Package destination directory could not be resolved.");

            Directory.CreateDirectory(directory);
            string temporaryPath = destinationPath + "." + Guid.NewGuid().ToString("N") + ".download";

            try
            {
                await client.DownloadFileTaskAsync(uri, temporaryPath);
                if (!VerifyFile(temporaryPath, expected))
                    throw new InvalidDataException("Downloaded package SHA-256 does not match the catalog value.");

                return temporaryPath;
            }
            catch
            {
                TryDeleteFile(temporaryPath);
                throw;
            }
        }

        public static void PromoteFile(string stagedPath, string destinationPath)
        {
            if (!File.Exists(stagedPath))
                throw new FileNotFoundException("Verified staged package was not found.", stagedPath);

            string destination = Path.GetFullPath(destinationPath);
            string directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrEmpty(directory))
                throw new InvalidDataException("Package destination directory could not be resolved.");

            Directory.CreateDirectory(directory);
            string backup = destination + "." + Guid.NewGuid().ToString("N") + ".backup";
            bool hadOriginal = File.Exists(destination);

            try
            {
                if (hadOriginal)
                    File.Move(destination, backup);

                File.Move(stagedPath, destination);

                if (hadOriginal)
                    TryDeleteFile(backup);
            }
            catch
            {
                if (!File.Exists(destination) && hadOriginal && File.Exists(backup))
                    File.Move(backup, destination);
                throw;
            }
        }

        public static void ExtractAndPromoteDirectory(string verifiedZipPath, string destinationDirectory)
        {
            string destination = Path.GetFullPath(destinationDirectory);
            string parent = Path.GetDirectoryName(destination);
            if (string.IsNullOrEmpty(parent))
                throw new InvalidDataException("Package directory parent could not be resolved.");

            Directory.CreateDirectory(parent);
            string staging = destination + "." + Guid.NewGuid().ToString("N") + ".staging";
            string backup = destination + "." + Guid.NewGuid().ToString("N") + ".backup";
            bool hadOriginal = Directory.Exists(destination);

            try
            {
                SafeZipExtractor.ExtractToDirectory(verifiedZipPath, staging);

                if (hadOriginal)
                    Directory.Move(destination, backup);

                try
                {
                    Directory.Move(staging, destination);
                }
                catch
                {
                    if (!Directory.Exists(destination) && hadOriginal && Directory.Exists(backup))
                        Directory.Move(backup, destination);
                    throw;
                }

                if (hadOriginal)
                    TryDeleteDirectory(backup);
            }
            finally
            {
                if (Directory.Exists(staging))
                    TryDeleteDirectory(staging);
            }
        }

        public static void RunSelfTests()
        {
            string testRoot = Path.Combine(Path.GetTempPath(), "NoteNOW-Integrity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testRoot);

            try
            {
                string file = Path.Combine(testRoot, "abc.txt");
                File.WriteAllText(file, "abc", System.Text.Encoding.ASCII);

                const string expected = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";
                if (!VerifyFile(file, expected))
                    throw new InvalidOperationException("SHA-256 known-answer test failed.");

                if (VerifyFile(file, "0000000000000000000000000000000000000000000000000000000000000000"))
                    throw new InvalidOperationException("SHA-256 mismatch test failed.");

                ExpectInvalidDigest("not-a-digest");
                ExpectInvalidDigest(string.Empty);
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

        private static bool FixedTimeHexEquals(string left, string right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;

            int difference = 0;
            for (int i = 0; i < left.Length; i++)
                difference |= char.ToUpperInvariant(left[i]) ^ char.ToUpperInvariant(right[i]);

            return difference == 0;
        }

        private static void ExpectInvalidDigest(string value)
        {
            try
            {
                NormalizeSha256(value, "Self-test digest");
            }
            catch (InvalidDataException)
            {
                return;
            }

            throw new InvalidOperationException("Invalid SHA-256 value was not rejected.");
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }
    }
}
