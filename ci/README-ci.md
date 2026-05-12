CI integration testing notes

Prerequisites for runtime integration tests:

- The CI runner must provide Dalamud runtime assemblies (e.g., `Dalamud.dll`, `FFXIVClientStructs.dll`, `Lumina.dll`) on the build agent's reference path.
- Run integration tests on a Windows agent that has the FFXIV client dependencies and the Dalamud plugin host available if end-to-end in-game checks are needed.

Recommended CI steps:
1. Restore and build: `dotnet restore && dotnet build`.
2. Run unit tests: `dotnet test Tests\iFate.Tests\iFate.Tests.csproj`.
3. For runtime integration tests (teleport + IPC): ensure the runner places the Dalamud assemblies in a folder and sets the `DOTNET_ADDITIONAL_DEPS` or uses msbuild reference redirects. Alternately run tests inside a container/VM that has the plugin host installed.

Notes for maintainers:
- Unit tests are fully isolated and do not require Dalamud.
- Integration tests that exercise Telepo or real Dalamud IPC must be gated behind an environment variable `RUN_INTEGRATION=true` and a dedicated job.

Example job snippet (pseudo):

- name: Run unit tests
  run: dotnet test Tests\iFate.Tests\iFate.Tests.csproj --no-build

- name: Run integration tests (requires runtime)
  if: env.RUN_INTEGRATION == 'true'
  run: dotnet test Tests\iFate.Tests\iFate.Integration.csproj --filter Category=Integration


Security:
- Do not run runtime integration tests on untrusted runners. They interact with local game client processes and should be restricted.
