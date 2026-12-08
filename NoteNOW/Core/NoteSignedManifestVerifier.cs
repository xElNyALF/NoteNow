using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace NoteNOW
{
    /// <summary>
    /// Verifies a signed manifest envelope using a public-key allowlist supplied by
    /// the application. The public key is never accepted from the downloaded envelope.
    /// </summary>
    internal static class NoteSignedManifestVerifier
    {
        private const int SupportedSchemaVersion = 1;
        private const string SupportedAlgorithm = "rsa-pkcs1-sha256";
        private const int MaxPayloadBytes = 8 * 1024 * 1024;
        private const int MaxEnvelopeCharacters = 16 * 1024 * 1024;

        public sealed class VerifiedManifest
        {
            private readonly byte[] _payload;

            internal VerifiedManifest(string keyId, long sequence, byte[] payload)
            {
                KeyId = keyId;
                Sequence = sequence;
                _payload = (byte[])payload.Clone();
            }

            public string KeyId { get; private set; }
            public long Sequence { get; private set; }
            public byte[] Payload
            {
                get { return (byte[])_payload.Clone(); }
            }
        }

        public static VerifiedManifest Verify(
            string envelopeJson,
            IDictionary<string, string> trustedPublicKeys,
            long minimumSequence)
        {
            if (string.IsNullOrWhiteSpace(envelopeJson))
                throw new InvalidDataException("Signed manifest envelope is empty.");
            if (envelopeJson.Length > MaxEnvelopeCharacters)
                throw new InvalidDataException("Signed manifest envelope exceeds the permitted size.");

            if (trustedPublicKeys == null || trustedPublicKeys.Count == 0)
                throw new InvalidOperationException("No trusted NoteNOW manifest public keys are configured.");

            JObject envelope;
            try
            {
                envelope = JObject.Parse(
                    envelopeJson,
                    new JsonLoadSettings
                    {
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    });
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("Signed manifest envelope is not valid JSON.", ex);
            }

            int schemaVersion = ReadRequiredInt(envelope, "schemaVersion");
            if (schemaVersion != SupportedSchemaVersion)
                throw new InvalidDataException("Signed manifest schema version is not supported.");

            string algorithm = ReadRequiredString(envelope, "algorithm");
            if (!string.Equals(algorithm, SupportedAlgorithm, StringComparison.Ordinal))
                throw new InvalidDataException("Signed manifest signature algorithm is not supported.");

            string keyId = ReadRequiredString(envelope, "keyId");
            if (keyId.Length > 64)
                throw new InvalidDataException("Signed manifest key ID is too long.");

            long sequence = ReadRequiredLong(envelope, "sequence");
            if (sequence <= 0 || sequence < minimumSequence)
                throw new InvalidDataException("Signed manifest sequence is invalid or older than the trusted minimum.");

            string payloadBase64 = ReadRequiredString(envelope, "payload");
            string signatureBase64 = ReadRequiredString(envelope, "signature");

            string publicKeyXml;
            if (!trustedPublicKeys.TryGetValue(keyId, out publicKeyXml) || string.IsNullOrWhiteSpace(publicKeyXml))
                throw new CryptographicException("Signed manifest key ID is not trusted.");

            byte[] payload;
            byte[] signature;
            try
            {
                payload = Convert.FromBase64String(payloadBase64);
                signature = Convert.FromBase64String(signatureBase64);
            }
            catch (FormatException ex)
            {
                throw new InvalidDataException("Signed manifest payload or signature is not valid Base64.", ex);
            }

            if (payload.Length == 0 || payload.Length > MaxPayloadBytes)
                throw new InvalidDataException("Signed manifest payload size is outside the permitted range.");

            if (signature.Length < 256 || signature.Length > 512)
                throw new InvalidDataException("Signed manifest signature must correspond to an RSA-2048 to RSA-4096 key.");

            bool validSignature;
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(publicKeyXml);
                    if (rsa.KeySize < 2048 || signature.Length != rsa.KeySize / 8)
                        throw new CryptographicException("Trusted manifest key must be RSA-2048 or stronger and match the signature size.");

                    validSignature = rsa.VerifyData(
                        payload,
                        CryptoConfig.MapNameToOID("SHA256"),
                        signature);
                }
            }
            catch (CryptographicException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new CryptographicException("Could not verify signed manifest with the trusted key.", ex);
            }

            if (!validSignature)
                throw new CryptographicException("Signed manifest signature verification failed.");

            return new VerifiedManifest(keyId, sequence, payload);
        }

        private static string ReadRequiredString(JObject value, string propertyName)
        {
            JToken token = value[propertyName];
            if (token == null || token.Type != JTokenType.String)
                throw new InvalidDataException("Signed manifest field is missing or invalid: " + propertyName + ".");

            string result = (string)token;
            if (string.IsNullOrWhiteSpace(result))
                throw new InvalidDataException("Signed manifest field is empty: " + propertyName + ".");

            return result;
        }

        private static int ReadRequiredInt(JObject value, string propertyName)
        {
            JToken token = value[propertyName];
            int result;
            if (token == null || token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out result))
                throw new InvalidDataException("Signed manifest integer field is missing or invalid: " + propertyName + ".");

            return result;
        }

        private static long ReadRequiredLong(JObject value, string propertyName)
        {
            JToken token = value[propertyName];
            long result;
            if (token == null || token.Type != JTokenType.Integer || !long.TryParse(token.ToString(), out result))
                throw new InvalidDataException("Signed manifest sequence is missing or invalid.");

            return result;
        }

        public static void RunSelfTests()
        {
            const string payloadText = "{\"catalogVersion\":1,\"packages\":[]}";
            byte[] payload = System.Text.Encoding.UTF8.GetBytes(payloadText);

            using (var rsa = new RSACryptoServiceProvider(2048))
            {
                rsa.PersistKeyInCsp = false;
                string publicKeyXml = rsa.ToXmlString(false);
                byte[] signature = rsa.SignData(payload, CryptoConfig.MapNameToOID("SHA256"));

                var envelope = new JObject
                {
                    ["schemaVersion"] = SupportedSchemaVersion,
                    ["algorithm"] = SupportedAlgorithm,
                    ["keyId"] = "notenow-self-test",
                    ["sequence"] = 1,
                    ["payload"] = Convert.ToBase64String(payload),
                    ["signature"] = Convert.ToBase64String(signature)
                };

                var keys = new Dictionary<string, string>
                {
                    { "notenow-self-test", publicKeyXml }
                };

                VerifiedManifest verified = Verify(envelope.ToString(), keys, 0);
                string verifiedText = System.Text.Encoding.UTF8.GetString(verified.Payload);
                if (verified.Sequence != 1 || verified.KeyId != "notenow-self-test" || verifiedText != payloadText)
                    throw new InvalidOperationException("Signed manifest valid-signature self-test failed.");
                byte[] exposedPayload = verified.Payload;
                exposedPayload[0] ^= 0x01;
                if (System.Text.Encoding.UTF8.GetString(verified.Payload) != payloadText)
                    throw new InvalidOperationException("Verified manifest payload immutability self-test failed.");

                JObject tampered = (JObject)envelope.DeepClone();
                tampered["payload"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"catalogVersion\":2}"));
                ExpectRejected(() => Verify(tampered.ToString(), keys, 0));

                ExpectRejected(() => Verify(envelope.ToString(), keys, 2));

                var unknownKey = new Dictionary<string, string>();
                ExpectRejected(() => Verify(envelope.ToString(), unknownKey, 0));
            }
        }

        private static void ExpectRejected(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (
                ex is InvalidDataException ||
                ex is InvalidOperationException ||
                ex is CryptographicException)
            {
                return;
            }

            throw new InvalidOperationException("Invalid or untrusted signed manifest was not rejected.");
        }
    }
}
