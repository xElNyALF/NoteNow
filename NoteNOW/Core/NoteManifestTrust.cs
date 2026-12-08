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
        private static readonly Dictionary<string, string> PinnedPublicKeys =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // Production release key is intentionally not configured yet.
                // Add the reviewed public XML here after the owner generates and
                // verifies the release key pair. Never add private key material.
            };

        public static IDictionary<string, string> GetPinnedPublicKeys()
        {
            return new Dictionary<string, string>(PinnedPublicKeys, StringComparer.Ordinal);
        }

        public static bool HasPinnedPublicKey
        {
            get { return PinnedPublicKeys.Count > 0; }
        }
    }
}
