# Contributing to ContractGuard

Thank you for your interest in contributing to ContractGuard!

## Code of Conduct

We are committed to providing a welcoming and inclusive community. Be respectful and constructive in all interactions.

## How to Contribute

### 1. Adding a New Upstream Provider Change

To add a verified upstream API breaking change or deprecation:
1. Navigate to `registry/changes/<provider>.json`.
2. Ensure your entry conforms to the schema with mandatory fields:
   - `changeId`: Unique identifier (e.g. `STRIPE-2024-003`).
   - `provider`: Provider name in lowercase.
   - `affectedSymbol`: Exact SDK method, class, or endpoint.
   - `affectedVersionRange`: Valid NuGet SemVer range (e.g. `< 44.0.0` or `[1.0.0, 2.0.0)`).
   - `sourceUrl`: Official documentation or changelog URL.
   - `status`: Must be `Verified` with official source citations.
3. Validate your changes using:
   ```powershell
   dotnet run --project src/ContractGuard.Cli -- registry validate registry/changes
   ```

### 2. Development Setup
1. Prerequisites: .NET 8.0 SDK.
2. Build solution:
   ```powershell
   dotnet build
   ```
3. Run tests:
   ```powershell
   dotnet test
   ```

### 3. Submitting Pull Requests
- Keep PRs focused on a single feature or bug fix.
- Ensure all tests pass with zero warnings (`0 Warning(s), 0 Error(s)`).
- Include unit tests for new functionality.
