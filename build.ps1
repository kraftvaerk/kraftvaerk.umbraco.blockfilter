<#
.SYNOPSIS
    Build, test, pack and verify Kraftvaerk.Umbraco.Blockfilter.

.DESCRIPTION
    One entry point, same interface in every Kraftvaerk Umbraco package repo.

      ./build.ps1 build                         npm ci + build the backoffice extension, dotnet build -c Release (net10.0 + net11.0)
      ./build.ps1 test                          unit tests: net10.0 @ Umbraco 17.8.3, net10.0 @ 18.3.3, net11.0 @ 19.0.0-rc4
      ./build.ps1 pack                          dotnet pack to artifacts/nupkg and validate the package
      ./build.ps1 run -Umbraco 19 [-Package]    run a dev site (-Package: against the packed nupkg)
      ./build.ps1 e2e [-Umbraco 17,18,19] [-Package]
                                                start each site in the background, run Playwright, stop it
                                                (default: all three versions)
      ./build.ps1 verify                        clean-sites -> build -> test -> pack -> e2e on 17/18/19 against the nupkg
                                                writes artifacts/verify-summary.md, exit code 0 only if everything passed
      ./build.ps1 clean-sites                   delete the site databases so the next run reinstalls and reimports uSync

    Requires the .NET 11 SDK (global.json) and Node.js/npm on PATH.
    Works on Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('build', 'test', 'pack', 'run', 'e2e', 'verify', 'clean-sites')]
    [string] $Command = 'build',

    [string[]] $Umbraco = @('17', '18', '19'),

    [switch] $Package,

    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$Root = $PSScriptRoot
$PackageId = 'Kraftvaerk.Umbraco.Blockfilter'
$PackageProject = Join-Path $Root 'src/Kraftvaerk.Umbraco.Blockfilter/Kraftvaerk.Umbraco.Blockfilter.csproj'
$ExtensionDir = Join-Path $Root 'src/Kraftvaerk.Umbraco.Blockfilter.Extension'
$TestProject = Join-Path $Root 'tests/Kraftvaerk.Umbraco.Blockfilter.Tests/Kraftvaerk.Umbraco.Blockfilter.Tests.csproj'
$E2EDir = Join-Path $Root 'tests/e2e'
$Artifacts = Join-Path $Root 'artifacts'
$NupkgDir = Join-Path $Artifacts 'nupkg'
$LogDir = Join-Path $Artifacts 'logs'

# Unit test matrix: target framework + Umbraco version.
$TestMatrix = @(
    @{ Name = 'Umbraco 17'; Framework = 'net10.0'; Umbraco = '17.8.3' },
    @{ Name = 'Umbraco 18'; Framework = 'net10.0'; Umbraco = '18.3.3' },
    @{ Name = 'Umbraco 19'; Framework = 'net11.0'; Umbraco = '19.0.0-rc4' }
)

# Dev sites. Ports: 44<r><v> / 54<r><v> with r = 1 (blockfilter).
$Sites = @{
    '17' = @{ Dir = 'sites/v17'; Project = 'sites/v17/Blockfilter.Site.V17.csproj'; Profile = 'Blockfilter.Site.V17'; Https = 'https://localhost:44117'; Http = 'http://localhost:54117' }
    '18' = @{ Dir = 'sites/v18'; Project = 'sites/v18/Blockfilter.Site.V18.csproj'; Profile = 'Blockfilter.Site.V18'; Https = 'https://localhost:44118'; Http = 'http://localhost:54118' }
    '19' = @{ Dir = 'sites/v19'; Project = 'sites/v19/Blockfilter.Site.V19.csproj'; Profile = 'Blockfilter.Site.V19'; Https = 'https://localhost:44119'; Http = 'http://localhost:54119' }
}

# Expected nuspec dependency ranges per target framework.
$ExpectedDependencies = @{
    'net10.0' = '[17.0.0, 19.0.0)'
    'net11.0' = '[19.0.0-rc4, 20.0.0)'
}

# -- helpers -------------------------------------------------------------------

function Write-Step([string] $Message) {
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Invoke-Native {
    # Runs a native command and throws if it fails.
    param([string] $FilePath, [string[]] $Arguments, [string] $WorkingDirectory = $Root)
    Write-Host "    $FilePath $($Arguments -join ' ')" -ForegroundColor DarkGray
    Push-Location $WorkingDirectory
    # Windows PowerShell 5.1 turns native stderr into terminating errors under 'Stop' when output is
    # redirected; judge success by the exit code only.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        # Out-Host: keep tool output on the console instead of in the calling function's return value.
        & $FilePath @Arguments 2>&1 | ForEach-Object { "$_" } | Out-Host
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
        Pop-Location
    }
    if ($exitCode -ne 0) { throw "'$FilePath $($Arguments -join ' ')' failed with exit code $exitCode" }
}

function Get-PackageVersion {
    [xml] $props = Get-Content (Join-Path $Root 'Directory.Build.props') -Raw
    $group = $props.Project.PropertyGroup | Where-Object { $_.SelectSingleNode('VersionPrefix') } | Select-Object -First 1
    $prefix = $group.VersionPrefix
    $suffix = $group.SelectSingleNode('VersionSuffix')
    if ($suffix -and $suffix.InnerText) { return "$prefix-$($suffix.InnerText)" }
    return $prefix
}

function Assert-Npm {
    if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
        throw 'npm was not found on PATH. Install Node.js (https://nodejs.org) or put your Node version manager''s node folder on PATH.'
    }
}

function Assert-Versions([string[]] $Versions) {
    foreach ($v in $Versions) {
        if (-not $Sites.ContainsKey($v)) { throw "Unknown Umbraco version '$v'. Use 17, 18 or 19." }
    }
}

function Get-NupkgPath {
    $path = Join-Path $NupkgDir "$PackageId.$(Get-PackageVersion).nupkg"
    if (-not (Test-Path $path)) { throw "Package not found: $path. Run ./build.ps1 pack first." }
    return $path
}

function Clear-CachedPackage {
    # The packed version number does not change between packs, so drop our package from the global NuGet
    # cache; otherwise sites would keep restoring a stale extracted copy.
    $globalPackages = (& dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
    $cached = Join-Path $globalPackages.Trim() ("$PackageId".ToLowerInvariant() + '/' + (Get-PackageVersion).ToLowerInvariant())
    if (Test-Path $cached) {
        Write-Host "    removing cached $cached" -ForegroundColor DarkGray
        Remove-Item $cached -Recurse -Force
    }
}

function Build-Site([string] $Version, [bool] $UsePackage) {
    $site = $Sites[$Version]
    $buildArgs = @('build', (Join-Path $Root $site.Project), '-c', 'Debug', '--nologo', '-v', 'minimal', "-p:UseLocalPackage=$($UsePackage.ToString().ToLowerInvariant())")
    if ($UsePackage) {
        Get-NupkgPath | Out-Null
        Clear-CachedPackage
    }
    Invoke-Native dotnet $buildArgs
}

function Test-PortInUse([string] $Url) {
    $port = ([uri] $Url).Port
    $client = New-Object System.Net.Sockets.TcpClient
    try { $client.Connect('127.0.0.1', $port); return $true } catch { return $false } finally { $client.Dispose() }
}

function Start-Site([string] $Version) {
    $site = $Sites[$Version]
    foreach ($url in @($site.Https, $site.Http)) {
        if (Test-PortInUse $url) { throw "Port of $url is already in use. Stop whatever runs there (another blockfilter v$Version site?) and retry." }
    }
    New-Item -ItemType Directory -Force $LogDir | Out-Null
    $out = Join-Path $LogDir "site-v$Version.log"
    $err = Join-Path $LogDir "site-v$Version.err.log"
    $process = Start-Process dotnet -PassThru -WindowStyle Hidden -WorkingDirectory $Root `
        -ArgumentList @('run', '--no-build', '-c', 'Debug', '--project', $site.Project, '--launch-profile', $site.Profile) `
        -RedirectStandardOutput $out -RedirectStandardError $err
    Write-Host "    site v$Version started (pid $($process.Id)), log: $out" -ForegroundColor DarkGray
    return $process
}

function Wait-Site([string] $Version, $Process, [int] $TimeoutSeconds = 300) {
    # /server/status is anonymous and reports "Run" once install + upgrade (and the uSync first boot) are done.
    $statusUrl = "$($Sites[$Version].Http)/umbraco/management/api/v1/server/status"
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($Process.HasExited) { throw "Site v$Version exited with code $($Process.ExitCode). See $LogDir\site-v$Version.log" }
        try {
            $response = Invoke-WebRequest -Uri $statusUrl -UseBasicParsing -TimeoutSec 5
            if ($response.Content -match '"Run"') { return }
        }
        catch { }
        Start-Sleep -Seconds 2
    }
    throw "Site v$Version did not reach serverStatus=Run within $TimeoutSeconds s. See $LogDir\site-v$Version.log"
}

function Stop-Site($Process) {
    if ($null -eq $Process) { return }
    # Only the process tree this script started (dotnet run -> site).
    & taskkill /PID $Process.Id /T /F 2>&1 | Out-Null
}

# -- commands ------------------------------------------------------------------

function Invoke-Build {
    Assert-Npm
    Write-Step 'Backoffice extension: npm ci + npm run build'
    Invoke-Native npm @('ci', '--no-audit', '--no-fund') $ExtensionDir
    Invoke-Native npm @('run', 'build') $ExtensionDir

    Write-Step "dotnet build $PackageId ($Configuration, net10.0 + net11.0)"
    Invoke-Native dotnet @('build', $PackageProject, '-c', $Configuration, '--nologo')
    Write-Step "dotnet build tests ($Configuration)"
    Invoke-Native dotnet @('build', $TestProject, '-c', $Configuration, '--nologo')
}

function Invoke-Test {
    $resultsDir = Join-Path $Artifacts 'test-results'
    if (Test-Path $resultsDir) { Remove-Item $resultsDir -Recurse -Force }
    $results = @()
    foreach ($leg in $TestMatrix) {
        Write-Step "Unit tests: $($leg.Name) ($($leg.Framework), Umbraco.Cms $($leg.Umbraco))"
        $trx = "unit-$($leg.Framework)-$($leg.Umbraco).trx"
        $outcome = @{ Name = $leg.Name; Framework = $leg.Framework; Umbraco = $leg.Umbraco; Passed = 0; Failed = 0; Total = 0; Ok = $false }
        try {
            Invoke-Native dotnet @('test', $TestProject, '-c', $Configuration, '-f', $leg.Framework, "-p:UmbracoCmsVersion=$($leg.Umbraco)",
                '--nologo', '--logger', "trx;LogFileName=$trx", '--results-directory', $resultsDir)
            $outcome.Ok = $true
        }
        catch { Write-Host "    $_" -ForegroundColor Red }
        $trxPath = Join-Path $resultsDir $trx
        if (Test-Path $trxPath) {
            [xml] $doc = Get-Content $trxPath -Raw
            $counters = $doc.TestRun.ResultSummary.Counters
            $outcome.Passed = [int] $counters.passed
            $outcome.Failed = [int] $counters.failed
            $outcome.Total = [int] $counters.total
            if ($outcome.Failed -gt 0 -or $outcome.Total -eq 0) { $outcome.Ok = $false }
        }
        $results += [pscustomobject] $outcome
    }
    return , $results
}

function Invoke-Pack {
    Write-Step "dotnet pack -> $NupkgDir"
    if (Test-Path $NupkgDir) { Get-ChildItem $NupkgDir -Filter "$PackageId.*" | Remove-Item -Force }
    Invoke-Native dotnet @('pack', $PackageProject, '-c', $Configuration, '-o', $NupkgDir, '--nologo')

    Write-Step 'Validate package'
    $nupkg = Get-NupkgPath
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($nupkg)
    try {
        $entries = $zip.Entries | ForEach-Object { $_.FullName }
        $problems = @()
        $required = @(
            'lib/net10.0/kraftvaerk.umbraco.blockfilter.Backend.dll',
            'lib/net11.0/kraftvaerk.umbraco.blockfilter.Backend.dll',
            'README.md',
            'logo.png',
            'appsettings-schema.blockfilter.json',
            'buildTransitive/kraftvaerk.umbraco.blockfilter.targets',
            'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/umbraco-package.json',
            'staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/dist.js'
        )
        foreach ($entry in $required) {
            if ($entries -notcontains $entry) { $problems += "missing $entry" }
        }
        foreach ($chunk in @('UmbBlockCatalogueModalElementExtension-', 'BlockFilterSettingsTabView-')) {
            if (-not ($entries | Where-Object { $_ -like "staticwebassets/App_Plugins/kraftvaerk.umbraco.blockfilter.frontend/$chunk*.js" })) {
                $problems += "missing static web asset chunk $chunk*.js"
            }
        }

        $nuspecEntry = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
        $reader = New-Object System.IO.StreamReader($nuspecEntry.Open())
        [xml] $nuspec = $reader.ReadToEnd()
        $reader.Dispose()
        $groups = @{}
        foreach ($group in $nuspec.package.metadata.dependencies.group) {
            $umbraco = $group.dependency | Where-Object { $_.id -eq 'Umbraco.Cms' }
            $groups[$group.targetFramework] = if ($umbraco) { $umbraco.version } else { '<none>' }
        }
        foreach ($tfm in $ExpectedDependencies.Keys) {
            if (-not $groups.ContainsKey($tfm)) { $problems += "no dependency group for $tfm" }
            elseif ($groups[$tfm] -ne $ExpectedDependencies[$tfm]) { $problems += "$tfm depends on Umbraco.Cms $($groups[$tfm]), expected $($ExpectedDependencies[$tfm])" }
        }
        if ($nuspec.package.metadata.version -ne (Get-PackageVersion)) { $problems += "nuspec version $($nuspec.package.metadata.version) <> $(Get-PackageVersion)" }
    }
    finally { $zip.Dispose() }

    if ($problems.Count -gt 0) { throw "Package validation failed:`n  $($problems -join "`n  ")" }
    foreach ($tfm in ($groups.Keys | Sort-Object)) { Write-Host "    $tfm -> Umbraco.Cms $($groups[$tfm])" }
    Write-Host "    OK: $nupkg" -ForegroundColor Green
    return [pscustomobject] @{ Path = $nupkg; Groups = $groups }
}

function Invoke-Run {
    if ($Umbraco.Count -ne 1) { throw 'run takes exactly one version: ./build.ps1 run -Umbraco 19' }
    $v = $Umbraco[0]
    Assert-Versions @($v)
    $site = $Sites[$v]
    Write-Step "Build site v$v ($(if ($Package) { 'packed nupkg' } else { 'project reference' }))"
    Build-Site $v $Package.IsPresent
    Write-Step "Run site v$v on $($site.Https) (login admin@example.com / 1234567890, Ctrl+C to stop)"
    Invoke-Native dotnet @('run', '--no-build', '-c', 'Debug', '--project', (Join-Path $Root $site.Project), '--launch-profile', $site.Profile)
}

function Invoke-E2E([string[]] $Versions, [bool] $UsePackage) {
    Assert-Npm
    Assert-Versions $Versions
    Write-Step 'Playwright: npm ci + chromium'
    Invoke-Native npm @('ci', '--no-audit', '--no-fund') $E2EDir
    Invoke-Native npx @('playwright', 'install', 'chromium') $E2EDir

    $results = @()
    foreach ($v in $Versions) {
        $site = $Sites[$v]
        $outcome = @{ Version = $v; Url = $site.Https; Mode = $(if ($UsePackage) { 'nupkg' } else { 'project' }); Passed = 0; Failed = 0; Total = 0; Ok = $false; Error = '' }
        $process = $null
        $resultDir = Join-Path $E2EDir "test-results/v$v"
        if (Test-Path $resultDir) { Remove-Item $resultDir -Recurse -Force }
        try {
            Write-Step "E2E v${v}: build site ($($outcome.Mode))"
            Build-Site $v $UsePackage
            Write-Step "E2E v${v}: start $($site.Https)"
            $process = Start-Site $v
            Wait-Site $v $process
            Write-Step "E2E v${v}: playwright test"
            $env:UMBRACO_URL = $site.Https
            $env:UMBRACO_VERSION = $v
            try { Invoke-Native npx @('playwright', 'test') $E2EDir; $outcome.Ok = $true }
            catch { $outcome.Error = 'playwright tests failed' }
        }
        catch {
            $outcome.Error = "$_"
            Write-Host "    $_" -ForegroundColor Red
        }
        finally {
            Stop-Site $process
            Remove-Item Env:\UMBRACO_URL, Env:\UMBRACO_VERSION -ErrorAction SilentlyContinue
        }

        $json = Join-Path $E2EDir "test-results/v$v/results.json"
        if (Test-Path $json) {
            $report = Get-Content $json -Raw | ConvertFrom-Json
            $outcome.Passed = [int] $report.stats.expected
            $outcome.Failed = [int] $report.stats.unexpected + [int] $report.stats.flaky
            $outcome.Total = $outcome.Passed + $outcome.Failed + [int] $report.stats.skipped
            if ($outcome.Failed -gt 0 -or $outcome.Passed -eq 0) { $outcome.Ok = $false }
        }
        $results += [pscustomobject] $outcome
    }
    return , $results
}

function Invoke-CleanSites {
    Write-Step 'Delete site databases'
    foreach ($v in $Sites.Keys | Sort-Object) {
        foreach ($folder in @('umbraco/Data', 'umbraco/Logs')) {
            $path = Join-Path (Join-Path $Root $Sites[$v].Dir) $folder
            if (Test-Path $path) { Remove-Item $path -Recurse -Force; Write-Host "    removed $path" -ForegroundColor DarkGray }
        }
    }
}

function Invoke-Verify {
    $started = Get-Date
    $lines = New-Object System.Collections.Generic.List[string]
    $ok = $true
    $unit = @(); $e2e = @(); $pack = $null
    $failure = ''

    try {
        Invoke-CleanSites
        Invoke-Build
        $unit = Invoke-Test
        if ($unit | Where-Object { -not $_.Ok }) { $ok = $false }
        $pack = Invoke-Pack
        $e2e = Invoke-E2E @('17', '18', '19') $true
        if ($e2e | Where-Object { -not $_.Ok }) { $ok = $false }
    }
    catch {
        $ok = $false
        $failure = "$_"
        Write-Host "    $_" -ForegroundColor Red
    }

    $lines.Add("# Verify: $PackageId $(Get-PackageVersion)")
    $lines.Add('')
    $lines.Add("- Result: **$(if ($ok) { 'PASSED' } else { 'FAILED' })**")
    $lines.Add("- Started: $($started.ToString('yyyy-MM-dd HH:mm:ss')), took $([int]((Get-Date) - $started).TotalMinutes) min")
    $lines.Add("- SDK: $((& dotnet --version) | Select-Object -First 1), Node: $((& node --version) | Select-Object -First 1)")
    if ($failure) { $lines.Add("- Aborted: $failure") }
    $lines.Add('')
    $lines.Add('| Umbraco | Unit tests | E2E (Playwright, packed nupkg) |')
    $lines.Add('|---------|------------|--------------------------------|')
    foreach ($v in @('17', '18', '19')) {
        $u = $unit | Where-Object { $_.Name -eq "Umbraco $v" } | Select-Object -First 1
        $e = $e2e | Where-Object { $_.Version -eq $v } | Select-Object -First 1
        $uText = if ($u) { "$(if ($u.Ok) { 'pass' } else { 'FAIL' }) $($u.Passed)/$($u.Total) ($($u.Framework), $($u.Umbraco))" } else { 'not run' }
        $eText = if ($e) { "$(if ($e.Ok) { 'pass' } else { 'FAIL' }) $($e.Passed)/$($e.Total) ($($e.Url))$(if ($e.Error) { " - $($e.Error)" })" } else { 'not run' }
        $lines.Add("| $v | $uText | $eText |")
    }
    $lines.Add('')
    if ($pack) {
        $lines.Add("Package: ``$($pack.Path.Substring($Root.Length + 1))``")
        foreach ($tfm in ($pack.Groups.Keys | Sort-Object)) { $lines.Add("- $tfm -> Umbraco.Cms $($pack.Groups[$tfm])") }
    }
    else { $lines.Add('Package: not packed') }

    New-Item -ItemType Directory -Force $Artifacts | Out-Null
    $summary = Join-Path $Artifacts 'verify-summary.md'
    Set-Content -Path $summary -Value ($lines -join [Environment]::NewLine) -Encoding UTF8
    Write-Host ''
    $lines | ForEach-Object { Write-Host $_ }
    Write-Host ''
    Write-Host "Summary written to $summary"
    if (-not $ok) { exit 1 }
}

# -- dispatch ------------------------------------------------------------------

Push-Location $Root
try {
    switch ($Command) {
        'build' { Invoke-Build }
        'test' {
            $r = Invoke-Test
            $r | Format-Table Name, Framework, Umbraco, Passed, Failed, Total, Ok -AutoSize | Out-Host
            if ($r | Where-Object { -not $_.Ok }) { exit 1 }
        }
        'pack' { Invoke-Pack | Out-Null }
        'run' { Invoke-Run }
        'e2e' {
            $r = Invoke-E2E $Umbraco $(if ($PSBoundParameters.ContainsKey('Package')) { $Package.IsPresent } else { $true })
            $r | Format-Table Version, Mode, Url, Passed, Failed, Total, Ok, Error -AutoSize | Out-Host
            if ($r | Where-Object { -not $_.Ok }) { exit 1 }
        }
        'verify' { Invoke-Verify }
        'clean-sites' { Invoke-CleanSites }
    }
}
finally { Pop-Location }
