# NoteNOW manifest signing setup

The application contains a generic RSA/SHA-256 signed-manifest verifier, but the live installers do not yet consume signed envelopes. This document describes the release-key setup needed before that integration can be enabled.

## 1. Generate a key pair locally

Run this from a Windows PowerShell session:

    ./scripts/New-NoteNowSigningKey.ps1

The script creates an RSA-3072 key pair under the current user's home directory at .notenow/signing, outside the repository. It restricts the directory and private-key file ACL to the current Windows user.

Files:
- NoteNOW-signing-public.xml: safe to share and eventually pin in the application.
- NoteNOW-signing-private.xml: secret signing material. Never commit it, attach it to an issue, or send it in chat.

Do not generate a replacement key simply because a build failed. Losing the private key means manifests signed by that key can no longer be updated.

## 2. Store the private key as an Actions secret

In the GitHub repository, open Settings → Secrets and variables → Actions → New repository secret.

Create a repository secret named:

    NOTENOW_SIGNING_PRIVATE_KEY

Paste the complete contents of the private XML file. The workflow must expose it to the signing step only. Do not add the key as a repository variable, workflow literal, or checked-in file.

After verifying the secret is stored correctly, keep an offline backup in a secure location and remove unnecessary plaintext copies from the development machine.

## 3. Create a signed manifest envelope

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

## 4. Pin only the public key

The public XML can be added to the application trust store after review. The private XML must remain outside Git.

The verifier accepts a caller-supplied dictionary of key IDs and public keys and checks a sequence floor. NoteManifestSequenceStore now persists the highest accepted sequence and payload digest per catalog, allows idempotent re-reads of the exact same manifest, and rejects rollbacks or a different payload reusing the same sequence. Its self-tests cover persistence, tampering, stale sequences, and corrupt state. However, current installers are not yet wired to call the verifier and sequence store. Do not treat signed-manifest support as active until that integration is complete.

## 5. Key lifecycle

Before production use, document:
- Who controls the private key and who can access the Actions secret.
- How key rotation adds a new public key before removing the old one.
- How a compromised key is revoked.
- How the application stores and checks the highest accepted sequence to prevent rollback.
- How releases are reviewed and tied to source commits and package hashes.

A valid signature proves the manifest was signed by a trusted private key. Package SHA-256 verification is still required to bind each downloaded file to the signed manifest.
