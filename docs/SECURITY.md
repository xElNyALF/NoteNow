# Security review

NoteNOW is an experimental fork and is **not ready for production use or public binary distribution**.

## Known issue inherited from the current upstream baseline

The startup code in `SalsaNOW/Program.cs` assigns a process-wide `ServicePointManager.ServerCertificateValidationCallback` that accepts every server certificate. This disables normal TLS certificate validation for .NET networking that uses this callback.

### Required remediation

- Remove the accept-all certificate callback.
- Identify every outbound HTTP(S) endpoint and the component that consumes it.
- Keep normal Windows/.NET certificate-chain and hostname validation enabled.
- Do not replace certificate validation with a hard-coded allow-all callback.
- If certificate pinning is ever needed, define a narrowly scoped policy, document rotation, and test failure behavior.
- Add tests or a controlled diagnostic proving that invalid certificates are rejected.

## Distribution gate

Do not publish NoteNOW binaries until the inherited networking behavior and other high-impact system changes have been reviewed and tested.

## Reporting

Until a dedicated security contact is configured, report suspected vulnerabilities privately to the repository owner rather than posting exploit details in public issues.
