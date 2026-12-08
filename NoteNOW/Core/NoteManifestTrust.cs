using System;
using System.Collections.Generic;

namespace NoteNOW
{
    /// <summary>
    /// Compiled trust anchors for NoteNOW catalog signatures.
    /// A downloaded envelope can never add or replace a trusted public key.
    /// </summary>
    internal static class NoteManifestTrust
    {
        // Set these only from a reviewed public-key file. Never put private XML here.
        private const string PinnedKeyId = "";
        private const string PinnedPublicKeyXml = "";

        public static IDictionary<string, string> GetPinnedPublicKeys()
        {
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(PinnedKeyId) &&
                !string.IsNullOrWhiteSpace(PinnedPublicKeyXml))
                keys.Add(PinnedKeyId, PinnedPublicKeyXml);

            return keys;
        }

        public static bool HasPinnedPublicKey
        {
            get
            {
                return !string.IsNullOrWhiteSpace(PinnedKeyId) &&
                       !string.IsNullOrWhiteSpace(PinnedPublicKeyXml);
            }
        }
    }
}
