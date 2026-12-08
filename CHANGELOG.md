# Changelog

All notable changes to this project are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project follows
[Semantic Versioning](https://semver.org/).

## [1.7.0-rc.1] - 2026-12-08

### Added

- Umbraco 19 support (`net11.0`, built against Umbraco 19.0.0-rc4). One package now covers
  Umbraco 17 and 18 (`net10.0`) and 19 (`net11.0`).
- xUnit tests run against Umbraco 17.8.3, 18.3.3 and 19.0.0-rc4, including a binary
  compatibility check of every Umbraco API the package calls.
- Playwright end-to-end tests that log in to real Umbraco 17, 18 and 19 sites running the
  packed NuGet package and check the filtered block catalogue and the settings tab.
- `build.ps1` (build, test, pack, run, e2e, verify) and dev sites for 17, 18 and 19.

### Changed

- Minimum Umbraco 17 version raised to 17.5.3 (`net10.0` asset: `[17.5.3, 19.0.0)`). Earlier 17.x releases are affected by [GHSA-wr57-hqmp-fgvh](https://github.com/advisories/GHSA-wr57-hqmp-fgvh); sites that cannot upgrade Umbraco yet stay on 1.6.x.
- Build, tests and docs follow the shared Kraftvaerk Umbraco package standard: one `build.ps1` for all packages, unit tests also run against the 17.5.3 floor, and a binary-compatibility test resolves every Umbraco type and member the package uses on each tested Umbraco version.
- The backoffice client is built against the Umbraco 17 backoffice types and talks to the API
  through `getOpenApiConfiguration()`, so the same bundle runs on 17, 18 and 19.
- Repository restructured into `src/`, `tests/` and `sites/`; shared metadata in
  `Directory.Build.props`.

### Fixed

- Umbraco 18: the "at" dropdown (root nodes endpoint) threw `MissingMethodException` when
  `AllowedBlockPlacementParentContentIds` was configured.
- Umbraco 19: the block catalogue override never loaded because the auth context no longer
  exposes `getServerUrl()` / `getLatestToken()`.

### Removed

- Umbraco 16 / `net9.0`. Stay on 1.6.x for Umbraco 16.

## [1.6.1]

### Changed

- The backoffice UI ships as static web assets instead of being copied into the site's
  `wwwroot` on build, and is built before static web assets are discovered.

## [1.6.0]

### Added

- `AllowedBlockPlacementParentContentIds` and `AllowedDocumentTypeAliases` for the node
  ("at") dropdown of complex rules.

[1.7.0-rc.1]: https://www.nuget.org/packages/Kraftvaerk.Umbraco.Blockfilter/1.7.0-rc.1
[1.6.1]: https://www.nuget.org/packages/Kraftvaerk.Umbraco.Blockfilter/1.6.1
[1.6.0]: https://www.nuget.org/packages/Kraftvaerk.Umbraco.Blockfilter/1.6.0
