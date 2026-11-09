# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-11-09

### Added
- **ARGUS Brand Identity**: Officially established brand name ARGUS with executable tool command `argus`.
- **Global .NET Tool Packaging**: Package configuration for `Argus.Cli` (.NET tool) with isolated execution support.
- **Foundational CLI**: Implemented `argus` CLI with `scan`, `providers`, `registry validate`, `version`, and `help` commands.
- **Project Discovery**: Automatic safe discovery of `.sln`, `.csproj`, and nested multi-project directories with target framework and reference extraction.
- **NuGet Dependency Scanner**: Deep dependency scanner supporting `project.assets.json`, direct vs. transitive classification, requested vs. resolved version extraction, and Central Package Management (`Directory.Packages.props`).
- **Roslyn AST Source Analyzer**: Source-code intelligence powered by `Microsoft.CodeAnalysis.CSharp`, identifying provider SDK instantiations, method invocations, object initializers, and HTTP client endpoint configurations with 1-based line numbers.
- **Provider Adapters**: Initial coverage for Stripe (`Stripe.net`), OpenAI (`OpenAI`, `Azure.AI.OpenAI`), and Twilio (`Twilio`).
- **Upstream Change Registry**: Curated JSON schema and validator for provider breaking changes and deprecations with official source citations.
- **Impact Correlation Engine**: Multi-dimensional correlation engine with 5 explicit confidence levels (Levels 0 to 4) and false-positive prevention.
- **Reporting Engine**: Comprehensive Terminal reporter with ANSI hierarchy and structured JSON output reporter.
- **Automated Tests**: 27 unit and end-to-end integration tests covering discovery, scanning, Roslyn analysis, registry validation, and impact matching.
