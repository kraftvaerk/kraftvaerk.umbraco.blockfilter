# Repo-specific input for the shared build.ps1 (identical in every Kraftvaerk Umbraco package repo).
# Package identity and version: repo.props. Umbraco versions: Directory.Build.props.
@{
    TestProject       = 'tests/Kraftvaerk.Umbraco.Blockfilter.Tests/Kraftvaerk.Umbraco.Blockfilter.Tests.csproj'

    # Backoffice extension (Vite): build.ps1 build runs npm ci + npm run <BuildScript> here. $null = none.
    Extension         = @{ Dir = 'src/Kraftvaerk.Umbraco.Blockfilter.Extension'; BuildScript = 'build' }

    # Example frontend started next to each site (run/e2e). $null = none.
    Frontend          = $null

    # Dev sites and their fixed ports: 44<r><v> https, 54<r><v> http, 3<r><v> frontend; r = 1 for blockfilter.
    Sites             = @{
        '17' = @{ Project = 'sites/v17/Blockfilter.Site.V17.csproj'; Https = 44117; Http = 54117 }
        '18' = @{ Project = 'sites/v18/Blockfilter.Site.V18.csproj'; Https = 44118; Http = 54118 }
        '19' = @{ Project = 'sites/v19/Blockfilter.Site.V19.csproj'; Https = 44119; Http = 54119 }
    }

    # A started site is ready when GET http://localhost:<http port><Path> answers 200 (and matches Match, if set).
    SiteReady         = @{ Path = '/umbraco/management/api/v1/server/status'; Match = '"Run"' }

    # nupkg validation (besides lib/net10.0 + lib/net11.0, README, icon and the dependency ranges).
    UmbracoDependency = 'Umbraco.Cms'
    NupkgFiles        = @(
        'appsettings-schema.blockfilter.json'
        'buildTransitive/kraftvaerk.umbraco.blockfilter.targets'
        'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/umbraco-package.json'
        'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/dist.js'
        'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/UmbBlockCatalogueModalElementExtension-*.js'
        'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/BlockFilterSettingsTabView-*.js'
    )
    NupkgForbidden    = @()
    # Its "version" must equal the package version.
    UmbracoPackageManifest = 'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/umbraco-package.json'
}
