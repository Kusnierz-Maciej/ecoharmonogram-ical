# EcoHarmonogramCalendar

## Versioning

When asked to create a new version:

1. Update `<Version>` in `src/EcoHarmonogramCalendar.Api/EcoHarmonogramCalendar.Api.csproj`
2. Commit: `chore: bump project version to <version>`
3. Create an annotated tag: `git tag -a v<version> -m "v<version>"`

Version format: `MAJOR.MINOR.PATCH` (semver). Tag format: `v1.2.0`.

## Debugging the ecoharmonogram.pl API — use EcoHarmonogram.Sandbox

When diagnosing API behaviour (odd responses, a changed payload, a new action), use **`src/EcoHarmonogram.Sandbox`**.
It drives the real client (same handler chain, rate limit included) and dumps **every HTTP exchange in full**, so wire
behaviour is inspected instead of guessed. The API is public: no credentials.

```sh
dotnet run --project src/EcoHarmonogram.Sandbox                    # list scenarios
dotnet run --project src/EcoHarmonogram.Sandbox -- probe-actions   # run one
```

Each run writes `src/EcoHarmonogram.Sandbox/out/<UTC-timestamp>/` (gitignored, override with
`ECOHARMONOGRAM_SANDBOX_OUT`): one `NNNN_METHOD_<action>.http` file per exchange, plus `run.log` and `meta.txt`.
The run prints the directory at the end.

- Add a probe by implementing `IScenario` (in `Scenarios/`) and registering it in `ScenarioRegistry`. Each scenario
  has a WHAT / WHY / FOUND (dated) header. Requests the typed client can't express (unknown actions, POST bodies)
  go through `IHttpClientFactory.CreateClient(ServiceCollectionExtensions.HttpClientName)`: same chain, same dumps.
- Scenarios: `investigate-address` (everything for one address: start here for a user's bug report), `edge-cases`,
  `find-test-addresses` (refreshes the live tests' saved addresses), `probe-actions` (api.php, what we use) and
  `probe-apie` (the mobile app's newer API, not used: docs/APP-API.md). All read-only. Probe like a user, not a load test: it is a small vendor's service.
- Workflow: probe → record in `docs/API-NOTES.md` (dated) → code → live contract test.

## Tests

```sh
cd src
dotnet test --solution EcoHarmonogramExtensions.slnx --treenode-filter '/**[Category!=LiveApi]'          # offline
dotnet test --project EcoHarmonogramApiClient.Tests --treenode-filter '/**[Category=LiveApi]'             # live API
```

`global.json` opts into the Microsoft.Testing.Platform runner (needed for `dotnet test` on the .NET 10 SDK);
`dotnet run --project <test project> -- --treenode-filter …` works too.

- The **live contract tests** (`EcoHarmonogramApiClient.Tests/Live`, ~1 min, ~100 requests through the client's rate
  limit) pin every ecoharmonogram.pl behaviour the code relies on; each has a row in `docs/API-NOTES.md` ("Contracts
  guarded by live tests"). New reliance on API behaviour: confirm it with the sandbox, add the test, add the row.
- A live failure means the API changed: investigate (sandbox), then change code, docs and test on purpose.
- **Nightly** (`.github/workflows/verify-api-contract.yml`, 03:40 Europe/Warsaw): runs the live tests of the **latest
  `v*` tag** (not main), reports counts, failed tests and warnings in the run summary (warnings also as annotations,
  via the `LIVE_API_WARNINGS` file), opens or comments on one `api-contract-compatibility` issue on failure and closes
  it when a scheduled run passes again. Manual run: Actions → "Run workflow", optional ref. Tags older than the live
  tests (v1.3.0) are skipped with a notice.
- Keep these lists current: `TestAddresses.All` (when `Saved_test_addresses_still_resolve` fails, re-run
  `find-test-addresses`) and `LiveApiCoverageTests.KnownWasteTypes` (when it warns about new waste types).
