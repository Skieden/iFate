# Testing Guide

## Test Classes

1. Core unit tests (default)
   - Scope: deterministic logic in `iFate.Core` and runtime-free service behavior.
   - Requirement: must run in local dev and CI without Dalamud runtime assemblies.
   - Examples: `SightingsQueueProcessorTests`.

2. Runtime integration tests (explicitly gated)
   - Scope: behavior that needs live Dalamud assembly/runtime resolution.
   - Requirement: must be explicitly marked and skipped by default when the host cannot load Dalamud.
   - Current example: `DpapiAndQueueTests.FlushFailure_Requeues_WhenDalamudRuntimeAvailable`.

## Guardrails

- CI runs `scripts/check-runtime-test-coupling.ps1` before tests.
- Any new direct `Dalamud` references under `Tests/` fail CI unless they are in the dedicated gated integration file with the required skip marker.
- `xunit.analyzers` is enabled to catch fragile async/test patterns (for example `ConfigureAwait(false)` inside test methods).

## Local Commands

```powershell
dotnet build iFate.sln /p:UseSharedCompilation=false
dotnet test iFate.sln --no-build
```
