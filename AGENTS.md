# AGENTS.md

This file provides guidance to any coding agents when working with code in this repository. `CLAUDE.md` is a symlink to this file, so both names
resolve to the same guidance.

## Building the Solution

```bash
# Standard build
dotnet build
dotnet build -c Release

# Build with warnings as errors (CI validation)
dotnet build -warnaserror
```

### Running Tests

```bash
# Run all tests
dotnet test -c Release

# Run specific test by name
dotnet test -c Release --filter DisplayName="TestName"

# Run tests in a specific project
dotnet test path/to/project.csproj -c Release
```

## Code Quality

```bash
# Format check
dotnet format --verify-no-changes
```

## Documentation

```bash
# Generate API documentation
dotnet docfx metadata ./docs/docfx.json --warningsAsErrors
dotnet docfx build ./docs/docfx.json --warningsAsErrors
```

## Key Architectural Concepts

- **Actor Model**: Message-driven, hierarchical supervision, location transparency
- **Fault Tolerance**: Supervision strategies, let-it-crash philosophy
- **Distribution**: Remote actors, clustering, sharding
- **Reactive Streams**: Backpressure-aware stream processing
- **Event Sourcing**: Persistence with journals and snapshots

## Code Style and Conventions

### C# Style

- Allman style braces (opening brace on new line)
- 4 spaces indentation, no tabs
- Private fields prefixed with underscore `_fieldName`; PascalCase for public/protected members
- Use `var` when the type is apparent
- No `this.` qualifier unless necessary
- Sort `using` statements with `System.*` first
- XML doc comments on public APIs
- Default to `sealed` classes and records
- Enable `#nullable enable` in new/modified files
- Never use `async void`, `.Result`, or `.Wait()` — these cause deadlocks
- Always pass `CancellationToken` through async call chains
- Always keep one type in each file, with the file name matching the type name
- Manage all NuGet package versions centrally in `Directory.Packages.props`

### API Design

- Extend-only design - don't modify existing public APIs
- Preserve wire format compatibility for serialization
- Include unit tests with all changes

### Test Naming

- Use `DisplayName` attribute for descriptive test names
- Follow pattern: `Should_ExpectedBehavior_When_Condition`

### General Conventions

- Keep pull requests small and focused (< 300 lines when possible)
- Fix warnings instead of suppressing them
- Treat `TBD` comments as action items to be resolved
- Benchmark performance-critical changes with BenchmarkDotNet
- Avoid adding new dependencies without a license/security check

## Issue tracker

Issues live in GitHub Issues. Use the `gh` command-line interface. See `docs/agents/issue-tracker.md`.

## Triage labels

Use the five default triage labels. See `docs/agents/triage-labels.md`.

## Domain docs

Use the single-context domain layout. See `docs/agents/domain.md`.
