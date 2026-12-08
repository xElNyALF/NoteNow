using System;
using System.IO;
using System.Net;
using System.Net.Cache;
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
        private const long MaxPackageDownloadBytes = 4L * 1024L * 1024L * 1024L;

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

            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaxPackageDownloadBytes)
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
            string url,
            string destinationPath,
            string expectedSha256)
        {
            string expected = NormalizeSha256(expectedSha256, "Package SHA-256");
            Uri uri = NoteNowEndpoints.RequireHttpsUri(url, "Package download URL");
            string directory = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
            if (string.IsNullOrEmpty(directory))
                throw new InvalidDataException("Package destination directory could not be resolved.");

            Directory.CreateDirectory(directory);
            string temporaryPath = destinationPath + "." + Guid.NewGuid().ToString("N") + ".download";

            try
            {
                await DownloadHttpsFileAsync(uri, temporaryPath);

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

        private static async Task DownloadHttpsFileAsync(Uri initialUri, string destinationPath)
        {
            Uri currentUri = NoteNowEndpoints.RequireHttpsUri(initialUri.AbsoluteUri, "Package download URL");

            for (int redirects = 0; ; redirects++)
            {
                var request = (HttpWebRequest)WebRequest.Create(currentUri);
                request.Method = "GET";
                request.AllowAutoRedirect = false;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                request.UserAgent = "NoteNOW";
                request.CachePolicy = new HttpRequestCachePolicy(HttpRequestCacheLevel.NoCacheNoStore);

                HttpWebResponse response;
                try
                {
                    response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false);
                }
                catch (WebException ex)
                {
                    var errorResponse = ex.Response as HttpWebResponse;
                    if (errorResponse != null)
                    {
                        string message = "Package download failed with HTTP " +
                            (int)errorResponse.StatusCode + " " + errorResponse.StatusDescription + ".";
                        errorResponse.Dispose();
                        throw new WebException(message, ex);
                    }

                    throw;
                }

                using (response)
                {
                    int statusCode = (int)response.StatusCode;
                    if (statusCode == 301 || statusCode == 302 || statusCode == 303 ||
                        statusCode == 307 || statusCode == 308)
                    {
                        if (redirects >= 5)
                            throw new InvalidDataException("Package download exceeded the redirect limit.");

                        string location = response.Headers[HttpResponseHeader.Location];
                        if (string.IsNullOrWhiteSpace(location))
                            throw new InvalidDataException("Package download redirect did not include a location.");

                        currentUri = NoteNowEndpoints.RequireHttpsUri(
                            new Uri(currentUri, location).AbsoluteUri,
                            "Package redirect URL");
                        continue;
                    }

                    if (statusCode < 200 || statusCode >= 300)
                        throw new InvalidDataException("Package download returned an unexpected HTTP status.");

                    NoteNowEndpoints.RequireHttpsUri(response.ResponseUri.AbsoluteUri, "Final package download URL");

                    if (response.ContentLength == 0 || response.ContentLength > MaxPackageDownloadBytes)
                        throw new InvalidDataException("Package download size is outside the permitted range.");

                    using (Stream source = response.GetResponseStream())
                    using (var target = new FileStream(
                        destinationPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None,
                        81920,
                        FileOptions.SequentialScan))
                    {
                        if (source == null)
                            throw new InvalidDataException("Package download response did not contain a body.");

                        byte[] buffer = new byte[81920];
                        long totalBytes = 0;
                        int bytesRead;
                        while ((bytesRead = await source.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                        {
                            totalBytes += bytesRead;
                            if (totalBytes > MaxPackageDownloadBytes)
                                throw new InvalidDataException("Package download exceeded the maximum permitted size.");

                            await target.WriteAsync(buffer, 0, bytesRead).ConfigureAwait(false);
                        }

                        if (totalBytes <= 0 ||
                            (response.ContentLength >= 0 && totalBytes != response.ContentLength))
                            throw new InvalidDataException("Package download was empty or incomplete.");
                    }

                    return;
                }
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
