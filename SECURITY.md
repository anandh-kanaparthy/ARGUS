# Security and Privacy Policy

## Local-First Privacy Commitment

ContractGuard is engineered from the ground up to respect developer privacy and corporate intellectual property:

1. **Zero Source Code Upload**: ContractGuard analyzes your code locally using the in-process Microsoft Roslyn compiler. Your source files, architecture, and code comments never leave your machine or CI runner.
2. **Zero Secret Leakage**: ContractGuard does not read, log, or transmit secrets, API keys, `.env` files, connection strings, or authorization headers.
3. **No Unsolicited Telemetry**: ContractGuard contains zero tracking scripts, analytic beacons, or remote telemetry by default.
4. **Safe Filesystem Traversal**: ContractGuard ignores `.git`, `bin`, `obj`, `node_modules`, and does not follow symlinks outside the specified root scan target.

## Reporting a Vulnerability

If you discover a security vulnerability within ContractGuard, please do not file a public issue. Instead, report it privately to:

**security@contractguard.dev** (or open a GitHub Private Security Advisory)

Please include:
- A description of the issue and potential impact.
- Steps to reproduce or a minimal proof of concept.
- Target framework and CLI version used.

We will acknowledge receipt within 48 hours and work with you to patch and disclose the issue responsibly.
