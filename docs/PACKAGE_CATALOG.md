# NoteNOW package catalog and integrity format

## Required package fields

The existing app catalog models retain their current JSON property names. Every downloadable package entry must now include:

- url: an absolute HTTPS URL on the default port.
- sha256: the SHA-256 digest of the exact downloaded file, encoded as 64 hexadecimal characters.
- version: a stable package version. The version and digest together identify the installed package.

The required digest applies to:

| Catalog model | Package type | Digest checked before |
|---|---|---|
| Apps | EXE | Replacing the installed executable |
| Apps | ZIP | Extracting and replacing the package directory |
| SilentApps | EXE / BAT | Replacing the installed file |
| SilentApps | ZIP | Extracting and replacing the package directory |
| DesktopInfo | ZIP | Extracting and replacing the desktop-shell directory |

Example shape (the hash value below is a placeholder, not a usable digest):

    [
      {
        "name": "ExampleApp",
        "fileExtension": "exe",
        "exeName": "ExampleApp.exe",
        "run": "false",
        "url": "https://downloads.example.invalid/ExampleApp.exe",
        "version": "1.0.0",
        "sha256": "<64 hexadecimal characters>"
      }
    ]

## Installation behavior

1. NoteNOW validates catalog fields and rejects missing or malformed SHA-256 values.
2. The package is downloaded to a uniquely named temporary file.
3. NoteNOW computes SHA-256 and compares it to the catalog value.
4. A mismatch deletes the temporary download and aborts that package.
5. Verified EXE files are promoted while retaining the previous file if replacement fails.
6. Verified ZIP files are extracted into a staging directory. The current installation is moved aside only after extraction succeeds; it is restored if promotion fails.
7. Silent-app cleanup no longer deletes local files simply because they are missing from a remote manifest.

The --self-test command includes a SHA-256 known-answer test (abc), a mismatch test, and invalid-digest tests.

## Important trust limitation

A digest received from the same unsigned server as the package is **not** proof of publisher identity. It detects a partial/corrupt download and a package that does not match the value in the catalog. It does not protect against a compromised catalog host that changes both values.

A generic RSA/SHA-256 signed-manifest verifier now exists in NoteNOW.Core as NoteSignedManifestVerifier. It verifies an envelope using an application-supplied public-key allowlist, rejects unknown key IDs, checks a sequence floor, and has self-tests for valid signatures, payload tampering, unknown keys, and stale sequence values. NoteManifestSequenceStore also persists each catalog's accepted sequence and payload digest, supports safe idempotent replay, and rejects rollback, sequence reuse with changed content, and corrupt local state.

**It is not connected to the active installers yet, and no production public key is configured.** The current compatibility installers still read unsigned upstream manifests and use their SHA-256 fields for byte-integrity checks. Therefore this is an implementation building block, not a completed trust chain.

Before NoteNOW publishes general-purpose binaries, the package catalog must be cryptographically authenticated. The signing private key must be stored outside the repository in a controlled release environment. Key rotation, revocation, persistent anti-rollback state, and release provenance must be integrated and tested before enabling that trust path.

Until signed manifests are wired into every installer and a real public key is pinned, legacy compatibility catalogs remain an upstream dependency and are not suitable as a trusted public package source. Entries without valid digests fail closed; NoteNOW does not fall back to unverified downloads.

## Producing a digest

For a release artifact, calculate the hash only after the final package has been built and frozen:

    (Get-FileHash -LiteralPath .\ExampleApp.exe -Algorithm SHA256).Hash

The value must be added to a reviewed catalog entry through the release process. Do not copy a digest from an unrelated version or calculate a digest from an untrusted mirror and treat it as publisher authentication.
