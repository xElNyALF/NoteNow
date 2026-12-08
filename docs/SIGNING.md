# NoteNOW manifest signing setup

The signed-manifest verifier is now connected to the app, silent-app, desktop-shell, registry-backup, and recovery catalog consumers. The compiled public-key allowlist is intentionally empty, so remote catalog operations fail closed until the maintainer generates a key pair, reviews the public key, pins it in NoteManifestTrust.cs, and publishes envelopes signed by the corresponding private key.

## 1. Generate a key pair locally

Run this from a Windows PowerShell session:

    ./scripts/New-NoteNowSigningKey.ps1

The script creates an RSA-3072 key pair under the current user's home directory at .notenow/signing, outside the repository. It restricts the directory and private-key file ACL to the current Windows user.

Files:
- NoteNOW-signing-public.xml: safe to share and eventually pin in the application.
- NoteNOW-signing-private.xml: secret signing material. Never commit it, attach it to an issue, or send it in chat.

Do not generate a replacement key simply because a build failed. Losing the private key means manifests signed by that key can no longer be updated.

## 2. Pin the public key in the application

After reviewing the public XML, run:

    ./scripts/Pin-NoteNowPublicKey.ps1 -PublicKeyPath "$HOME/.notenow/signing/NoteNOW-signing-public.xml" -KeyId notenow-release-2026

The script accepts public-only RSA XML, requires at least 2048 bits, and updates only the compiled `PinnedKeyId` and `PinnedPublicKeyXml` constants in `NoteNOW/Core/NoteManifestTrust.cs`. It rejects private-key XML and refuses to overwrite an existing pin. Review the source diff before committing it.

Never pass the private XML file to this script. The private key remains on the signing machine or in the protected Actions secret; it must not be copied into the application or repository.

## 3. Store the private key as an Actions secret

In the GitHub repository, open Settings → Secrets and variables → Actions → New repository secret.

Create a repository secret named:

    NOTENOW_SIGNING_PRIVATE_KEY

Paste the complete contents of the private XML file. The workflow must expose it to the signing step only. Do not add the key as a repository variable, workflow literal, or checked-in file.

After verifying the secret is stored correctly, keep an offline backup in a secure location and remove unnecessary plaintext copies from the development machine.

## 4. Create a signed manifest envelope

The payload is a separate UTF-8 JSON file. Sign the exact payload bytes; do not reformat the payload after signing.

Local example:

    ./scripts/New-NoteNowSignedManifest.ps1 -PayloadPath ./catalog/apps.json -OutputPath ./catalog/apps.signed.json -KeyId notenow-release-2026 -Sequence 1 -PrivateKeyPath "$HOME/.notenow/signing/NoteNOW-signing-private.xml"

For a CI signing step, expose the Actions secret as the process environment variable NOTENOW_SIGNING_PRIVATE_KEY and omit -PrivateKeyPath.

The envelope fields are:

| Field | Meaning |
|---|---|
| schemaVersion | Envelope schema; currently 1 |
| algorithm | Must be rsa-pkcs1-sha256 |
| keyId | Identifier looked up in the application's trusted public-key allowlist |
| sequence | Positive, increasing manifest sequence |
| payload | Base64 of the exact original JSON bytes |
| signature | Base64 RSA/SHA-256 signature over those exact bytes |

The application never trusts a public key included in the downloaded envelope. It must resolve keyId through its own pinned allowlist.

## 5. Verify the pinning boundary

The public XML can be added to the application trust store after review. The private XML must remain outside Git.

The compiled NoteManifestTrust allowlist is the only source of trusted public keys; the client does not accept a key from the downloaded envelope. The verifier rejects unknown keys and validates signatures. NoteManifestSequenceStore persists each catalog's accepted sequence and payload digest, allows idempotent re-reads of the exact same manifest, and rejects rollback or changed content reusing a sequence. The client commits the sequence only after the catalog schema parser succeeds. The full flow is exercised by CI, but remote catalogs remain disabled until the production key is pinned.

## 6. Key lifecycle

Before production use, document:
- Who controls the private key and who can access the Actions secret.
- How key rotation adds a new public key before removing the old one.
- How a compromised key is revoked.
- How the application stores and checks the highest accepted sequence to prevent rollback. The local file is not a defense against a local administrator deleting it.
- How releases are reviewed and tied to source commits and package hashes.

A valid signature proves the manifest was signed by a trusted private key. Package SHA-256 verification is still required to bind each downloaded file to the signed manifest.
