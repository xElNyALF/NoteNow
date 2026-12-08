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

The RSA/SHA-256 verifier is now used by a common signed-catalog client. App, silent-app, desktop-shell, registry-backup, and recovery consumers all require signed envelopes. The client validates the complete payload schema before persisting the catalog sequence and payload digest. The sequence store supports safe idempotent replay and rejects rollback, sequence reuse with changed content, and corrupt local state. Windows CI runs these self-tests.

**The production public-key allowlist is still empty.** This is intentional: no production key pair has been generated and reviewed by the maintainer yet. Until a public key is pinned, remote catalog operations fail closed before downloading any upstream manifest. There is no unsigned compatibility fallback. Local app catalogs explicitly supplied by the user remain available after the same schema, HTTPS, and SHA-256 checks.

Before NoteNOW publishes general-purpose binaries, generate and pin the reviewed public key, publish envelopes signed with its matching private key, and test key rotation and revocation. Keep the private key outside the repository in a controlled release environment. The local sequence file prevents accidental rollback during ordinary upgrades, but it cannot stop a local administrator from deleting or replacing that file.

The existing upstream URLs are still placeholders for compatibility during development; they must serve the signed envelope format before a production key is enabled. Entries without valid digests fail closed, and NoteNOW never falls back to unverified downloads.

## Producing a digest

For a release artifact, calculate the hash only after the final package has been built and frozen:

    (Get-FileHash -LiteralPath .\ExampleApp.exe -Algorithm SHA256).Hash

The value must be added to a reviewed catalog entry through the release process. Do not copy a digest from an unrelated version or calculate a digest from an untrusted mirror and treat it as publisher authentication.
