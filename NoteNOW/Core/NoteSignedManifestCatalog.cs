using System;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Threading.Tasks;

namespace NoteNOW
{
    /// <summary>
    /// Downloads, verifies, parses, and records signed catalog manifests.
    /// The parser must fully validate the catalog before its sequence is committed.
    /// </summary>
    internal static class NoteSignedManifestCatalog
    {
        private const int MaxEnvelopeBytes = 16 * 1024 * 1024;
        private const int MaxRedirects = 5;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly NoteManifestSequenceStore SequenceStore =
            new NoteManifestSequenceStore(NoteNowPaths.ManifestSequenceStore);

        public static async Task<T> DownloadAndDeserializeAsync<T>(
            string url,
            string catalogId,
            Func<string, T> parseAndValidate) where T : class
        {
            if (parseAndValidate == null)
                throw new ArgumentNullException(nameof(parseAndValidate));

            var trustedKeys = NoteManifestTrust.GetPinnedPublicKeys();
            if (trustedKeys.Count == 0)
                throw new InvalidOperationException(
                    "No NoteNOW release signing key is pinned. Remote catalog installation is disabled until a reviewed public key is configured.");

            byte[] envelopeBytes = await DownloadEnvelopeBytesAsync(url).ConfigureAwait(false);
            string envelopeJson;
            try
            {
                envelopeJson = StrictUtf8.GetString(envelopeBytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("Signed catalog envelope is not valid UTF-8.", ex);
            }

            long minimumSequence = SequenceStore.GetMinimumSequence(catalogId);
            NoteSignedManifestVerifier.VerifiedManifest verified =
                NoteSignedManifestVerifier.Verify(envelopeJson, trustedKeys, minimumSequence);

            string payloadJson;
            try
            {
                payloadJson = StrictUtf8.GetString(verified.Payload);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("Signed catalog payload is not valid UTF-8.", ex);
            }

            // Parse and validate the complete catalog before the accepted sequence is persisted.
            T catalog = parseAndValidate(payloadJson);
            if (catalog == null)
                throw new InvalidDataException("Signed catalog parser returned an empty result.");

            SequenceStore.EnsureCanAccept(catalogId, verified);
            SequenceStore.Commit(catalogId, verified);

            NoteLogger.Info(
                "Accepted signed catalog " + catalogId +
                " sequence " + verified.Sequence +
                " using key " + verified.KeyId + ".");

            return catalog;
        }

        private static async Task<byte[]> DownloadEnvelopeBytesAsync(string url)
        {
            Uri currentUri = NoteNowEndpoints.RequireHttpsUri(url, "Signed catalog URL");

            for (int redirects = 0; ; redirects++)
            {
                var request = (HttpWebRequest)WebRequest.Create(currentUri);
                request.Method = "GET";
                request.AllowAutoRedirect = false;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                request.UserAgent = "NoteNOW";
                request.Accept = "application/json";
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
                        string message = "Signed catalog request failed with HTTP " +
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
                        if (redirects >= MaxRedirects)
                            throw new InvalidDataException("Signed catalog exceeded the redirect limit.");

                        string location = response.Headers[HttpResponseHeader.Location];
                        if (string.IsNullOrWhiteSpace(location))
                            throw new InvalidDataException("Signed catalog redirect did not include a location.");

                        currentUri = NoteNowEndpoints.RequireHttpsUri(
                            new Uri(currentUri, location).AbsoluteUri,
                            "Signed catalog redirect URL");
                        continue;
                    }

                    if (statusCode < 200 || statusCode >= 300)
                        throw new InvalidDataException("Signed catalog returned an unexpected HTTP status.");

                    NoteNowEndpoints.RequireHttpsUri(response.ResponseUri.AbsoluteUri, "Final signed catalog URL");

                    if (response.ContentLength == 0 || response.ContentLength > MaxEnvelopeBytes)
                        throw new InvalidDataException("Signed catalog envelope size is outside the permitted range.");

                    using (Stream source = response.GetResponseStream())
                    using (var buffer = new MemoryStream())
                    {
                        if (source == null)
                            throw new InvalidDataException("Signed catalog response did not contain a body.");

                        byte[] chunk = new byte[81920];
                        int bytesRead;
                        while ((bytesRead = await source.ReadAsync(chunk, 0, chunk.Length).ConfigureAwait(false)) > 0)
                        {
                            if (buffer.Length + bytesRead > MaxEnvelopeBytes)
                                throw new InvalidDataException("Signed catalog envelope exceeded the maximum permitted size.");

                            buffer.Write(chunk, 0, bytesRead);
                        }

                        if (buffer.Length == 0 ||
                            (response.ContentLength >= 0 && buffer.Length != response.ContentLength))
                            throw new InvalidDataException("Signed catalog envelope was empty or incomplete.");

                        return buffer.ToArray();
                    }
                }
            }
        }
    }
}
