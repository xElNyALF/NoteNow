using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace NoteNOW
{
    /// <summary>
    /// Persists the highest accepted manifest sequence and its payload digest per catalog.
    /// A corrupt state file is a hard failure; the store never silently resets to sequence zero.
    /// </summary>
    internal sealed class NoteManifestSequenceStore
    {
        private const int MaxStateFileBytes = 1024 * 1024;
        private readonly string _statePath;
        private readonly object _sync = new object();

        private sealed class SequenceRecord
        {
            [JsonProperty("sequence")]
            public long Sequence { get; set; }

            [JsonProperty("payloadSha256")]
            public string PayloadSha256 { get; set; }
        }

        public NoteManifestSequenceStore(string statePath)
        {
            if (string.IsNullOrWhiteSpace(statePath))
                throw new ArgumentException("Manifest sequence store path is required.", nameof(statePath));

            _statePath = Path.GetFullPath(statePath);
        }

        public long GetMinimumSequence(string catalogId)
        {
            string id = ValidateCatalogId(catalogId);
            lock (_sync)
            {
                SequenceRecord record;
                Dictionary<string, SequenceRecord> state = LoadState();
                return state.TryGetValue(id, out record) ? record.Sequence : 0;
            }
        }

        public void EnsureCanAccept(string catalogId, NoteSignedManifestVerifier.VerifiedManifest manifest)
        {
            string id = ValidateCatalogId(catalogId);
            if (manifest == null)
                throw new ArgumentNullException(nameof(manifest));

            string digest = ComputePayloadSha256(manifest.Payload);
            lock (_sync)
            {
                SequenceRecord current;
                Dictionary<string, SequenceRecord> state = LoadState();
                if (!state.TryGetValue(id, out current))
                    return;

                if (manifest.Sequence < current.Sequence)
                    throw new InvalidDataException("Manifest rollback was rejected for catalog " + id + ".");

                if (manifest.Sequence == current.Sequence &&
                    !string.Equals(digest, current.PayloadSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("A different payload reused the accepted sequence for catalog " + id + ".");
            }
        }

        /// <summary>
        /// Commits a verified manifest after its payload has been parsed and accepted by its caller.
        /// Re-committing the identical sequence and payload is idempotent.
        /// </summary>
        public void Commit(string catalogId, NoteSignedManifestVerifier.VerifiedManifest manifest)
        {
            string id = ValidateCatalogId(catalogId);
            if (manifest == null)
                throw new ArgumentNullException(nameof(manifest));
            if (manifest.Sequence <= 0)
                throw new InvalidDataException("Manifest sequence must be positive.");

            string digest = ComputePayloadSha256(manifest.Payload);
            lock (_sync)
            {
                Dictionary<string, SequenceRecord> state = LoadState();
                SequenceRecord current;
                if (state.TryGetValue(id, out current))
                {
                    if (manifest.Sequence < current.Sequence)
                        throw new InvalidDataException("Manifest rollback was rejected for catalog " + id + ".");

                    if (manifest.Sequence == current.Sequence)
                    {
                        if (!string.Equals(digest, current.PayloadSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("A different payload reused the accepted sequence for catalog " + id + ".");

                        return;
                    }
                }

                state[id] = new SequenceRecord
                {
                    Sequence = manifest.Sequence,
                    PayloadSha256 = digest
                };

                WriteStateAtomically(state);
            }
        }

        private Dictionary<string, SequenceRecord> LoadState()
        {
            var state = new Dictionary<string, SequenceRecord>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(_statePath))
                return state;

            var info = new FileInfo(_statePath);
            if (info.Length <= 0 || info.Length > MaxStateFileBytes)
                throw new InvalidDataException("Manifest sequence state file has an invalid size.");

            JObject root;
            try
            {
                root = JObject.Parse(
                    File.ReadAllText(_statePath, Encoding.UTF8),
                    new JsonLoadSettings
                    {
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    });
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("Manifest sequence state file is corrupt.", ex);
            }

            foreach (JProperty property in root.Properties())
            {
                string id = ValidateCatalogId(property.Name);
                JObject record = property.Value as JObject;
                if (record == null ||
                    record["sequence"] == null ||
                    record["sequence"].Type != JTokenType.Integer ||
                    record["payloadSha256"] == null ||
                    record["payloadSha256"].Type != JTokenType.String)
                    throw new InvalidDataException("Manifest sequence state entry is invalid for catalog " + id + ".");

                long sequence;
                if (!long.TryParse(record["sequence"].ToString(), out sequence) || sequence <= 0)
                    throw new InvalidDataException("Manifest sequence state value is invalid for catalog " + id + ".");

                string digest = NotePackageIntegrity.NormalizeSha256(
                    (string)record["payloadSha256"],
                    "Stored manifest payload SHA-256");

                state.Add(id, new SequenceRecord
                {
                    Sequence = sequence,
                    PayloadSha256 = digest
                });
            }

            return state;
        }

        private void WriteStateAtomically(Dictionary<string, SequenceRecord> state)
        {
            string directory = Path.GetDirectoryName(_statePath);
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidDataException("Manifest sequence state directory could not be resolved.");

            Directory.CreateDirectory(directory);
            string stagedPath = _statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                string json = JsonConvert.SerializeObject(state, Formatting.Indented);
                File.WriteAllText(stagedPath, json, new UTF8Encoding(false));
                NotePackageIntegrity.PromoteFile(stagedPath, _statePath);
            }
            finally
            {
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
            }
        }

        private static string ValidateCatalogId(string value)
        {
            string id = NoteNowPaths.GetSafeFileName(value, "Manifest catalog ID");
            if (id.Length > 64)
                throw new InvalidDataException("Manifest catalog ID is too long.");
            return id;
        }

        private static string ComputePayloadSha256(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
                throw new InvalidDataException("Verified manifest payload is empty.");

            using (var sha256 = SHA256.Create())
            {
                byte[] digest = sha256.ComputeHash(payload);
                return BitConverter.ToString(digest).Replace("-", string.Empty);
            }
        }

        public static void RunSelfTests()
        {
            string testRoot = Path.Combine(Path.GetTempPath(), "NoteNOW-ManifestSequence-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testRoot);
            string statePath = Path.Combine(testRoot, "ManifestSequences.json");

            try
            {
                var store = new NoteManifestSequenceStore(statePath);
                var firstPayload = Encoding.UTF8.GetBytes("{\"catalog\":\"apps\",\"version\":1}");
                var first = new NoteSignedManifestVerifier.VerifiedManifest("test-key", 1, firstPayload);

                if (store.GetMinimumSequence("apps") != 0)
                    throw new InvalidOperationException("New manifest sequence store should start at zero.");

                store.EnsureCanAccept("apps", first);
                store.Commit("apps", first);

                if (store.GetMinimumSequence("apps") != 1)
                    throw new InvalidOperationException("Manifest sequence was not persisted.");

                // The exact same signed manifest may be re-read safely on subsequent launches.
                store.EnsureCanAccept("apps", first);
                store.Commit("apps", first);

                var changedPayload = Encoding.UTF8.GetBytes("{\"catalog\":\"apps\",\"version\":99}");
                var reusedSequence = new NoteSignedManifestVerifier.VerifiedManifest("test-key", 1, changedPayload);
                ExpectRejected(() => store.EnsureCanAccept("apps", reusedSequence));

                var next = new NoteSignedManifestVerifier.VerifiedManifest(
                    "test-key", 2, Encoding.UTF8.GetBytes("{\"catalog\":\"apps\",\"version\":2}"));
                store.EnsureCanAccept("apps", next);
                store.Commit("apps", next);

                var older = new NoteSignedManifestVerifier.VerifiedManifest("test-key", 1, firstPayload);
                ExpectRejected(() => store.EnsureCanAccept("apps", older));

                // A new store instance must observe the sequence persisted by the prior instance.
                var reopened = new NoteManifestSequenceStore(statePath);
                if (reopened.GetMinimumSequence("apps") != 2)
                    throw new InvalidOperationException("Manifest sequence did not survive store reopen.");

                File.WriteAllText(statePath, "{ invalid json", Encoding.UTF8);
                ExpectRejected(() => reopened.GetMinimumSequence("apps"));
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

        private static void ExpectRejected(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
            {
                return;
            }

            throw new InvalidOperationException("Manifest sequence store accepted invalid or stale state.");
        }
    }
}
