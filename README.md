# Block Filter (by Kraftvaerk)

[![NuGet](https://img.shields.io/nuget/vpre/Kraftvaerk.Umbraco.Blockfilter?label=NuGet)](https://www.nuget.org/packages/Kraftvaerk.Umbraco.Blockfilter)
[![Umbraco Marketplace](https://img.shields.io/badge/Umbraco-Marketplace-3544B1)](https://marketplace.umbraco.com/package/kraftvaerk.umbraco.blockfilter)
[![CI](https://github.com/kraftvaerk/kraftvaerk.umbraco.blockfilter/actions/workflows/ci.yml/badge.svg)](https://github.com/kraftvaerk/kraftvaerk.umbraco.blockfilter/actions/workflows/ci.yml)

By default, Umbraco's Block Catalogue shows every configured block to every editor, every time. Block Filter gives you control over that.

It replaces the Block Catalogue Modal with one it controls, and fires a `RemodelBlockCatalogueNotification` each time it opens. Register a handler for that notification and you can filter the available blocks based on anything you have access to at runtime: the current user's groups, the document type being edited, which property editor is open, or anything else. If you'd rather not write code, the optional built-in configurator lets you set up the rules in the backoffice.

---

## Compatibility

| Umbraco                | .NET                | Package version | Tested with    |
|------------------------|---------------------|-----------------|----------------|
| 19 (RC)                | .NET 11 (`net11.0`) | 1.7.0-rc.1 ✔    | 19.0.0-rc4     |
| 18                     | .NET 10 (`net10.0`) | 1.7.0-rc.1 ✔    | 18.3.3         |
| 17 (LTS), 17.5.3+      | .NET 10 (`net10.0`) | 1.7.0-rc.1 ✔    | 17.5.3, 17.8.3 |
| 17.0 – 17.5.2          | .NET 10             | 1.6.x           |                |
| 16                     | .NET 9              | 1.6.x           |                |

One package covers Umbraco 17, 18 and 19: the `net10.0` asset depends on `Umbraco.Cms [17.5.3, 19.0.0)`, the `net11.0`
asset on `Umbraco.Cms [19.0.0-rc4, 20.0.0)`. The minimum Umbraco 17 version is 17.5.3, the first release without the
Delivery API advisory [GHSA-wr57-hqmp-fgvh](https://github.com/advisories/GHSA-wr57-hqmp-fgvh). The `-rc` suffix is
there because Umbraco 19 itself is still a release candidate; it goes away when Umbraco 19 is released.

---

## Installation

```bash
dotnet add package Kraftvaerk.Umbraco.Blockfilter --prerelease
```

The backoffice UI ships as static web assets, so nothing is copied into your site. Earlier versions copied it into `wwwroot/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend` during build. After upgrading you can delete that folder, and the `.gitignore` entry for it if you added one. The build already ignores it.

---

## Quick start

Register a handler in a composer and mutate `notification.Model.Blocks` however you need:

```csharp
public class YourNotificationHandler : INotificationAsyncHandler<RemodelBlockCatalogueNotification>
{
    public async Task HandleAsync(RemodelBlockCatalogueNotification notification, CancellationToken cancellationToken)
    {
        // Hide "mySecretBlock" from everyone who isn't an admin
        var adminOnly = new List<string> { "mySecretBlock" };

        if (!notification.Model.User.Groups.Any(g => g.Name == "Administrators"))
        {
            notification.Model.Blocks = notification.Model.Blocks
                .Where(b => !adminOnly.Contains(b.Alias))
                .ToList();
        }

        // "codeBlock" is not allowed on the homepage
        if (notification.Model.ContentTypeAlias == "home")
        {
            notification.Model.Blocks = notification.Model.Blocks
                .Where(b => b.Alias != "codeBlock")
                .ToList();
        }
    }
}

public class YourComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.AddNotificationAsyncHandler<RemodelBlockCatalogueNotification, YourNotificationHandler>();
    }
}
```

---

## Configuration

All settings live under the `BlockFilter` section of `appsettings.json`. The package ships a JSON schema (`appsettings-schema.blockfilter.json`) that Umbraco picks up, so you get IntelliSense in your site's `appsettings.json`.

| Key | Default | Description |
|-----|---------|-------------|
| `EnableSettingsTab` | `false` | Adds the **BlockFilter** tab to document types and applies the rules saved there. |
| `StoragePath` | `"blockfilter"` | Folder, relative to the content root, where the rules are stored. |
| `AllowedBlockPlacementParentContentIds` | none | GUIDs of parent nodes whose children are offered in a rule's "at" dropdown, next to the real root nodes. |
| `AllowedDocumentTypeAliases` | none | If set, the "at" dropdown only lists nodes of these document types. |

### Built-in configurator UI

If you'd rather not write code for this, Block Filter includes an optional backoffice UI. Enable it and a **BlockFilter** tab appears on every document type workspace, letting editors configure filtering rules per Block List or Block Grid property without touching a `.cs` file.

![Block Filter configurator UI](https://raw.githubusercontent.com/kraftvaerk/kraftvaerk.umbraco.blockfilter/main/src/Kraftvaerk.Umbraco.Blockfilter/Images/example.png)

```json
{
  "BlockFilter": {
    "EnableSettingsTab": true
  }
}
```

This registers the backoffice tab and a built-in notification handler that applies the saved rules on every modal open. Your own custom handlers still run alongside it - the two approaches are not mutually exclusive.

Three modes are available per property:

- **None** - No filtering. All blocks are shown (default).
- **Simple** - Check the blocks that should be available.
- **Complex** - Define weighted allow/deny rules per block and user group. The rule with the highest weight wins.

Configuration is stored as JSON under `blockfilter/{documentTypeAlias}.json` in your site root, keyed by alias rather than GUID so rules carry across environments without manual adjustment.

### How complex rules are evaluated

1. Collect all rules where the block alias matches, the rule targets the current user's group (or "Everyone"), and the rule's node is "Anywhere" or is the content being edited or one of its ancestors.
2. Pick the rule with the highest weight.
3. Allow or deny based on that rule's type.
4. If no rules match, the block is allowed by default.

### Custom storage path

Config files are written to `{ContentRootPath}/blockfilter/` by default. You can change this if needed, for example when running on a read-only filesystem:

```json
{
  "BlockFilter": {
    "EnableSettingsTab": true,
    "StoragePath": "custom/path"
  }
}
```

### Scoping rules to a node

Each complex rule has an "at" dropdown that scopes it to a node in the content tree. A rule applies when the content being edited is that node or lives anywhere beneath it. "Anywhere" applies the rule regardless of location.

By default the dropdown lists the real root nodes (level 1). On setups where the sites live under a shared container node, you can additionally list the children of one or more parent nodes, and optionally restrict the dropdown to certain document types:

```json
{
  "BlockFilter": {
    "EnableSettingsTab": true,
    "AllowedBlockPlacementParentContentIds": [ "5d0a6bb1-1a2b-4c3d-9e8f-0123456789ab" ],
    "AllowedDocumentTypeAliases": [ "siteRoot" ]
  }
}
```

Rules that reference a node not currently listed (for example, one saved before these options were configured) still evaluate normally and are shown in the dropdown as "Unlisted node".

---

## Extending / API

`RemodelBlockCatalogueNotification` (namespace `kraftvaerk.umbraco.blockfilter.Backend.Notifications`) is published every time the block catalogue opens. Its `Model` (`BlockCatalogueModel`) gives you:

| Property | Description |
|----------|-------------|
| `Blocks` | The blocks the catalogue will show. Each has `Alias` (element type alias, resolved for you), `ContentElementTypeKey`, `GroupKey`, areas, etc. Replace or filter this list. |
| `BlockGroups` | The block groups of the property editor. |
| `User` | The current backoffice user (`IUser`), including `Groups`. |
| `ContentTypeAlias` / `ContentTypeId` | The document type (or, inside a nested block, the owning element type) being edited. |
| `ContentId` | Key of the content node being edited. |
| `EditorAlias` | Alias of the Block List / Block Grid property. |

The notification is cancelable: set `notification.Cancel = true` to refuse the request (the API answers 409 and the catalogue is not filtered).

The backoffice talks to a small Management-API-style controller at `/api/v1/blockfilter` (OpenAPI document `blockfilter-api-v1`), protected by the backoffice access policy.

---

## Development

<!-- >>> kraftvaerk-shared:readme-development (edit in kraftvaerk-umbraco/shared/blocks, then run sync-shared.ps1) -->
Requirements: the .NET 11 SDK (see `global.json`; it also builds the `net10.0` target), Node.js 20+ with npm on
`PATH`, and Windows PowerShell 5.1 or PowerShell 7 for `build.ps1`.

```powershell
./build.ps1 verify     # build -> unit tests (17.5.3 floor, 17, 18, 19) -> pack -> e2e on 17/18/19 against the nupkg
```

| Command | What it does |
|---------|--------------|
| `./build.ps1 build` | `npm ci` + build the backoffice extension (if any), `dotnet build -c Release` (net10.0 + net11.0) |
| `./build.ps1 test` | unit tests: net10.0 @ Umbraco 17.5.3 (floor), 17.8.3, 18.3.3 and net11.0 @ 19.0.0-rc4 |
| `./build.ps1 pack` | pack to `artifacts/nupkg` and validate the nupkg (both TFMs, dependency ranges, assets, README, icon) |
| `./build.ps1 run -Umbraco 17\|18\|19 [-Package]` | run a dev site (+ example frontend); `-Package`: against the packed nupkg |
| `./build.ps1 e2e [-Umbraco 17,18,19] [-ProjectReference]` | start each site, run Playwright, stop it; default: all three against the packed nupkg |
| `./build.ps1 verify [-ProjectReference]` | all of the above from a clean database; summary in `artifacts/verify-summary.md` |
| `./build.ps1 clean-sites` | delete the site databases; the next run reinstalls and re-imports uSync |

The dev sites install themselves unattended (SQLite) and import their uSync seed on first boot. Log in with
**admin@example.com / 1234567890**. A site references `src/` by default; built with `-p:UseLocalPackage=true` (what
`run -Package`, `e2e` and `verify` do) it restores the packed nupkg from `artifacts/nupkg` instead.

To run the Playwright tests against a site you started yourself:

```powershell
./build.ps1 run -Umbraco 19                                   # in one terminal
cd tests/e2e; npm ci; npx playwright install chromium         # in another
$env:UMBRACO_URL = 'https://localhost:<https port>'; npx playwright test   # + $env:FRONTEND_URL for headless packages
```
<!-- <<< kraftvaerk-shared:readme-development -->

### Dev sites

| Site | Umbraco | .NET | Backoffice | HTTP |
|------|---------|------|------------|------|
| `sites/v17` | 17.8.3 | net10.0 | https://localhost:44117/umbraco | http://localhost:54117 |
| `sites/v18` | 18.3.3 | net10.0 | https://localhost:44118/umbraco | http://localhost:54118 |
| `sites/v19` | 19.0.0-rc4 | net11.0 | https://localhost:44119/umbraco | http://localhost:54119 |

Every site imports the shared uSync seed in `sites/uSync`: a *Home* page whose Block Grid has a Simple rule
(`blockfilter/home.json`: only "RTE Block") and a *Page* with the same grid and no rule. uSync export on save is off,
so the seed is not rewritten by clicking around.

### Repository layout

```
src/Kraftvaerk.Umbraco.Blockfilter/            the NuGet package (Razor class library, static web assets)
src/Kraftvaerk.Umbraco.Blockfilter.Extension/  backoffice client (Vite + TypeScript), built into the package's wwwroot
tests/Kraftvaerk.Umbraco.Blockfilter.Tests/    xUnit tests (net10.0 + net11.0) + the shared tests in tests/Shared
tests/e2e/                                     Playwright tests against a running site
sites/v17, sites/v18, sites/v19                dev sites, seeded from sites/uSync
```

The package project builds the extension itself (`npm run build`, before static web assets are resolved), so a plain
`dotnet build` works too. Pass `-p:SkipExtensionBuild=true` to build without Node and use the committed bundle.
The assembly and namespaces keep their historical name, `kraftvaerk.umbraco.blockfilter.Backend`, so existing code
that references them keeps compiling.

---

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

MIT licensed and open to contributions. If you find a bug or have an idea, open an issue or submit a pull request.

-- Kaspar
