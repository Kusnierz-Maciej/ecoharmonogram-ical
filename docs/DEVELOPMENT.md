# Development

Built on .NET 10 and ASP.NET Core.

```sh
cd src
dotnet test --solution EcoHarmonogramIcal.slnx --treenode-filter '/**[Category!=LiveApi]'   # offline tests
dotnet run --project EcoHarmonogramIcal                                                    # http://localhost:5242
```

- **Live contract tests** (`--treenode-filter '/**[Category=LiveApi]'` on `EcoHarmonogramApiClient.Tests`) pin every
  ecoharmonogram.pl behaviour the code relies on; each is a row in
  [API notes](API-NOTES.md#contracts-guarded-by-live-tests). They run nightly against the latest release and open an
  issue when the API changes.
- **Sandbox** (`src/EcoHarmonogram.Sandbox`) runs read-only probes against the real API and dumps every HTTP
  exchange, for diagnosing API behaviour. See [CLAUDE.md](../CLAUDE.md).
- Pull requests run a Release build (warnings are errors) and the offline tests. Releases are cut by pushing a `v*`
  tag: CI publishes the image and the GitHub release.

ecoharmonogram.pl is a small vendor's service: the client rate-limits its own calls (a burst of 15, then 2 per
second, retries included) and caches answers. A hung or failing call is retried at most twice and gives up within
10 s ([CONFIGURATION.md](CONFIGURATION.md#timeouts-and-retries)). Please keep it that way, and probe like a user, not a load test.

## More

- [Building the image](../src/EcoHarmonogramIcal/README.md) and the URL builder page's internals
- [ecoharmonogram.pl API notes](API-NOTES.md): what the `api.php` API we call really does, and the contracts the live
  tests guard
- [The mobile app's API](APP-API.md): the newer API the current app uses (not used here yet)
