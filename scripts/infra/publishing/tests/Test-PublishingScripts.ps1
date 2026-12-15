#!/usr/bin/env pwsh

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$publishingRoot = Split-Path $PSScriptRoot
$gitCommonPath = Join-Path $publishingRoot 'Git.Common.psm1'
$gitHubCommonPath = Join-Path $publishingRoot 'GitHub.Common.psm1'
$azureDevOpsCommonPath = Join-Path $publishingRoot 'AzureDevOps.Common.psm1'
$commonPath = Join-Path $publishingRoot 'Publishing.Common.psm1'
$preparePath = Join-Path $publishingRoot 'prepare-release.ps1'
$finishPath = Join-Path $publishingRoot 'finish-release.ps1'
$bugTemplatePath = Join-Path $publishingRoot 'update-bug-template.ps1'
$reconcilePath = Join-Path $publishingRoot 'reconcile-release-assignments.ps1'
$milestonesPath = Join-Path $publishingRoot 'update-release-milestones.ps1'
$repositoryRoot = Resolve-Path (Join-Path $PSScriptRoot '../../../..')
$prepareWorkflowPath = Join-Path $repositoryRoot '.github/workflows/release-prepare.yml'
$finishWorkflowPath = Join-Path $repositoryRoot '.github/workflows/release-finish.yml'
$milestonesWorkflowPath = Join-Path $repositoryRoot '.github/workflows/release-milestones.yml'

Import-Module $gitCommonPath -Force
Import-Module $gitHubCommonPath -Force
Import-Module $azureDevOpsCommonPath -Force
Import-Module $commonPath -Force
$script:TestsRun = 0

# Requires two values to be equal.
function Assert-Equal([object] $Expected, [object] $Actual, [string] $Message) {
    $script:TestsRun++
    $expectedJson = ConvertTo-Json @($Expected) -Compress -Depth 20
    $actualJson = ConvertTo-Json @($Actual) -Compress -Depth 20
    if ($expectedJson -ne $actualJson) {
        throw "$Message`nExpected: $expectedJson`nActual:   $actualJson"
    }
}

# Requires a condition to be true.
function Assert-True([bool] $Condition, [string] $Message) {
    $script:TestsRun++
    if (!$Condition) {
        throw $Message
    }
}

# Requires a script block to throw a matching error.
function Assert-Throws([scriptblock] $Action, [string] $Pattern, [string] $Message) {
    $script:TestsRun++
    try {
        & $Action
    } catch {
        if ($_.Exception.Message -notmatch $Pattern) {
            throw "$Message`nUnexpected error: $($_.Exception.Message)"
        }
        return
    }
    throw "$Message`nNo error was thrown."
}

# Requires a script to reject an unsupported Apply switch before execution.
function Assert-RejectsApply([string] $Path, [string[]] $ScriptArguments) {
    $nativePreference = $PSNativeCommandUseErrorActionPreference
    $PSNativeCommandUseErrorActionPreference = $false
    try {
        $output = @(& pwsh -NoLogo -NoProfile -File $Path @ScriptArguments -Apply 2>&1)
        $exitCode = $LASTEXITCODE
    } finally {
        $PSNativeCommandUseErrorActionPreference = $nativePreference
    }
    Assert-True ($exitCode -ne 0 -and ($output -join "`n") -match 'parameter name .Apply') `
        "$([IO.Path]::GetFileName($Path)) did not reject Apply before execution."
}

# Loads top-level function definitions without executing a script's main flow.
function Get-ScriptFunctionText([string] $Path) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile(
        (Resolve-Path $Path),
        [ref] $tokens,
        [ref] $errors)
    if ($errors.Count) {
        throw "Could not parse $Path."
    }
    return (
        $ast.FindAll(
            { param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] },
            $false) |
            ForEach-Object { $_.Extent.Text }
    ) -join "`n`n"
}

# Verifies each script exposes only its intended mutation switches.
$prepareParameters = (Get-Command $preparePath).Parameters.Keys
$finishParameters = (Get-Command $finishPath).Parameters.Keys
$bugTemplateParameters = (Get-Command $bugTemplatePath).Parameters.Keys
$reconcileParameters = (Get-Command $reconcilePath).Parameters.Keys
$milestoneParameters = (Get-Command $milestonesPath).Parameters.Keys
Assert-True ($prepareParameters -contains 'Mode' -and
    $prepareParameters -notcontains 'Apply' -and $prepareParameters -notcontains 'Push') `
    'Prepare must expose only the three-state Mode parameter.'
Assert-True ($finishParameters -contains 'Mode' -and
    $finishParameters -notcontains 'Apply' -and $finishParameters -notcontains 'Push') `
    'Finish must expose only the three-state Mode parameter.'
Assert-True ($bugTemplateParameters -contains 'Mode' -and
    $bugTemplateParameters -notcontains 'Apply' -and $bugTemplateParameters -notcontains 'Push') `
    'The bug-template updater must expose only the three-state Mode parameter.'
Assert-True ($reconcileParameters -contains 'Version' -and $reconcileParameters -contains 'Push' -and
    $reconcileParameters -notcontains 'Apply') 'Assignment reconciliation must expose Version and Push but not Apply.'
Assert-True ($milestoneParameters -contains 'Count' -and $milestoneParameters -contains 'Push' -and
    $milestoneParameters -notcontains 'Apply' -and $milestoneParameters -notcontains 'Version') `
    'The milestone updater must expose Count and Push but not Apply or Version.'
Assert-RejectsApply $reconcilePath @('-Version', '4.152.0')
Assert-RejectsApply $milestonesPath @()
foreach ($workflowPath in @($prepareWorkflowPath, $finishWorkflowPath)) {
    $workflow = Get-Content $workflowPath -Raw
    $workflowName = [IO.Path]::GetFileName($workflowPath)
    Assert-True ($workflow -notmatch '(?m)^      mode:\s*$') `
        "$workflowName still exposes the disposable three-state mode input."
    Assert-True ($workflow -match '(?ms)^      push:\r?\n(?:        .*\r?\n)+?        default: false\r?\n        type: boolean\s*$') `
        "$workflowName does not expose an unchecked boolean push input."
    Assert-True ($workflow.Contains("MODE: `${{ inputs.push && 'Push' || 'DryRun' }}")) `
        "$workflowName does not map its push checkbox to DryRun or Push."
}
$finishWorkflow = Get-Content $finishWorkflowPath -Raw
$milestonesWorkflow = Get-Content $milestonesWorkflowPath -Raw
Assert-True ($finishWorkflow -match '(?ms)outputs:\s+release_version:.*release_numeric:.*release_tag:.*source_commit:') `
    'Finish does not expose its resolved-release output contract.'
Assert-True ($finishWorkflow -match '(?ms)milestones:\s+needs: finish\s+uses: \./\.github/workflows/release-milestones\.yml') `
    'Finish does not require the shared milestone workflow after publication planning.'
Assert-True ($finishWorkflow -match '(?ms)milestones:.*version: \$\{\{ needs\.finish\.outputs\.release_numeric \}\}.*tag: \$\{\{ needs\.finish\.outputs\.release_tag \}\}.*source_commit: \$\{\{ needs\.finish\.outputs\.source_commit \}\}.*reconcile: true.*update: true.*push: \$\{\{ inputs\.push \}\}') `
    'Finish does not pass the complete resolved shipment to milestone maintenance.'
Assert-True ($finishWorkflow -match '(?ms)milestones:.*permissions:.*contents: read.*issues: write.*pull-requests: write') `
    'Finish does not grant the called milestone workflow its required permissions.'
Assert-True ($finishWorkflow -match '(?ms)^concurrency:\s+group: release-state\s+cancel-in-progress: false') `
    'Finish does not serialize publication through milestone completion.'
Assert-True ($finishWorkflow -notmatch 'group: release-\$\{\{ inputs\.version \}\}') `
    'Finish still permits different release inputs to publish outside the global release-state lock.'
Assert-True ($milestonesWorkflow -match '(?ms)workflow_call:.*inputs:.*version:.*tag:.*source_commit:.*reconcile:.*update:.*push:') `
    'Milestone maintenance cannot be called with the resolved shipment contract.'
Assert-True ($milestonesWorkflow -match '(?ms)workflow_dispatch:.*inputs:.*version:.*reconcile:.*update:.*push:') `
    'Standalone milestone dispatch no longer preserves its independent operation toggles.'
Assert-True ($milestonesWorkflow -match
    '(?ms)^concurrency:\s+group: \$\{\{ inputs\.source_commit.*release-milestones-called-\{0\}.*release-state.*\}\}\s+cancel-in-progress: false') `
    'Milestone maintenance does not share standalone serialization without deadlocking a Finish caller.'
$milestonesDispatchInputs = [regex]::Match(
    $milestonesWorkflow,
    '(?ms)  workflow_dispatch:\s*(?<block>.*?)\npermissions:').Groups['block'].Value
Assert-True ($milestonesDispatchInputs -notmatch
    '(?m)^\s{6}(?:tag|source_commit):') `
    'Standalone milestone dispatch unexpectedly exposes Finish-only virtual shipment inputs.'
Assert-True ($milestonesWorkflow -match '(?ms)Reconcile release assignments.*Update release milestones') `
    'Milestone reconciliation no longer runs before date/rollover maintenance.'
$milestoneScripts = (Get-Content $reconcilePath -Raw) + (Get-Content $milestonesPath -Raw)
Assert-True ($milestoneScripts -match '(?ms)PlannedTag.*PlannedCommit.*Get-ReleaseShipmentContract.*-RequireTag:\$Push') `
    'Milestone maintenance does not validate planned shipment parity before mutation.'
$commonScript = Get-Content $commonPath -Raw
$milestonesScript = Get-Content $milestonesPath -Raw
$reconcileScript = Get-Content $reconcilePath -Raw
Assert-True ($commonScript -match '(?ms)function New-GitHubMilestone.*repos/\$Repository/milestones.*POST') `
    'Shared publishing helpers cannot create a GitHub milestone.'
Assert-True ($commonScript -match "(?ms)Export-ModuleMember.*'New-GitHubMilestone'") `
    'The shared GitHub milestone creation helper is not exported.'
Assert-True ($milestonesScript -match '(?ms)Sync-GitHubMilestone.*New-GitHubMilestone') `
    'Scheduled milestone creation bypasses the shared helper.'
$reconcileFunctions = $reconcileScript.Substring(
    0,
    $reconcileScript.IndexOf('# 1. Reconcile shipped commits, pull requests, and linked issues.'))
Assert-True ($reconcileFunctions -match
    '(?ms)function Ensure-GitHubReleaseMilestone.*New-GitHubMilestone') `
    'Release reconciliation bypasses the shared GitHub milestone helper.'
$reconcileMain = $reconcileScript.Substring(
    $reconcileScript.IndexOf('# 1. Reconcile shipped commits, pull requests, and linked issues.'))
Assert-True ($reconcileMain -match
    '(?ms)if \(!\$milestones\.ContainsKey\(\$targetTitle\)\).*?' +
    'Ensure-GitHubReleaseMilestone.*?-Title \$targetTitle.*?-Push:\$Push') `
    'The reconciliation main flow does not repair a missing target milestone.'
Assert-True (
    $reconcileMain.IndexOf('Ensure-GitHubReleaseMilestone') -lt
    $reconcileMain.IndexOf('Get-PreviousShippedBoundary')) `
    'The reconciliation main flow does not create milestones before assignment planning.'
$bugTemplateScript = Get-Content $bugTemplatePath -Raw
$gitCommonScript = Get-Content $gitCommonPath -Raw
Assert-True ($gitCommonScript -notmatch 'FETCH_HEAD') `
    'Shared branch resolution must not use process-global FETCH_HEAD.'
Assert-True ($commonScript -match '--force-with-lease') `
    'The shared automation branch helper must use force-with-lease.'
Assert-True ($commonScript -notmatch '(?m)git push[^\r\n]*--force(?:\s|$)') `
    'The shared automation branch helper contains an unguarded force push.'
Assert-True ($bugTemplateScript -notmatch '(?m)^\s*git (?:switch|add|push|rev-parse)') `
    'A bug-template Git command is not rooted with git -C.'
$productionFiles = Get-ChildItem $publishingRoot -File |
    Where-Object { $_.Extension -in @('.ps1', '.psm1') -and $_.Name -notin @(
        'Git.Common.psm1',
        'GitHub.Common.psm1'
    ) }
foreach ($productionFile in $productionFiles) {
    $content = Get-Content $productionFile.FullName -Raw
    Assert-True ($content -notmatch '(?m)^\s*(?:&\s*)?(?:git|gh)\s') `
        "$($productionFile.Name) bypasses the shared Git or GitHub invoker."
    Assert-True ($content -notmatch 'Invoke-GitCommand|MyInvocation\.InvocationName') `
        "$($productionFile.Name) contains a retired command or dot-source guard."
}

# Exercises shared release identities, pagination, mutation safety, and repository versions.
$preview = Get-ReleaseIdentity '4.152.0-preview.1.26426.14'
Assert-Equal 'release/4.152.0-preview.1' $preview.Branch 'Preview branch identity was incorrect.'
Assert-Equal 'v4.152.0-preview.1.26426.14' $preview.Tag 'Preview tag identity was incorrect.'
Assert-Equal 'Version 4.152.0 (Preview 1)' $preview.Title 'Preview release title was incorrect.'
$stable = Get-ReleaseIdentity '4.151.1'
Assert-Equal 'Version 4.151.1' $stable.Title 'Stable release title was incorrect.'
Assert-Throws { Get-ReleaseIdentity '4.152.0-preview.1' } 'exact public' `
    'An abbreviated version unexpectedly passed exact identity parsing.'

# Resolve-NuGetPackageVersion decides whether Finish must disambiguate an abbreviated
# preview/rc against nuget.org. Only versions matching the abbreviated shape may reach the
# network; everything else must be returned untouched. These assertions cover exactly the
# no-network branches, so they stay deterministic and offline. Deliberately absent:
# '4.152.0-preview.1', the one shape that *would* call Invoke-RestMethod.
foreach ($exact in @('4.151.1', '4.151.1.1', '4.152.0-preview.1.26426.14', '4.152.0-rc.2.1.2')) {
    Assert-Equal $exact (Resolve-NuGetPackageVersion 'SkiaSharp' $exact) `
        "An exact version ($exact) was not passed through unchanged."
}
foreach ($invalid in @('4.152.0-preview.0', '4.152.0-rc.0', '4.152.0-beta.1', '4.152.0-preview')) {
    Assert-Equal $invalid (Resolve-NuGetPackageVersion 'SkiaSharp' $invalid) `
        "A non-resolvable version ($invalid) was not passed through unchanged."
}
$shippingVersions = @'
# nuget versions
skia release m152
SkiaSharp assembly 4.152.0.0
Some.Tool release 1.0.0
SkiaSharp nuget 4.152.0
SkiaSharp.NativeAssets.Linux nuget 4.152.0
SkiaSharp.Views.Gtk4 nuget 4.152.0
HarfBuzzSharp nuget 14.2.1.300
HarfBuzzSharp.NativeAssets.Linux nuget 14.2.1.300
'@
$expectedShipping = @(ConvertFrom-ReleasePackageVersions $shippingVersions '4.152.0-rc.1.123.4')
Assert-Equal 5 $expectedShipping.Count 'Nonshipping version rows entered the package inventory.'
Assert-Equal '14.2.1.300-rc.1.123.4' ($expectedShipping | Where-Object Id -eq HarfBuzzSharp).Version `
    'The distinct HarfBuzz version or shared build suffix was lost.'
Assert-Equal '4.152.0-rc.1.123.4' ($expectedShipping | Where-Object Id -eq SkiaSharp).Version `
    'The exact SkiaSharp version was lost.'
$olderShipping = @(ConvertFrom-ReleasePackageVersions `
    ($shippingVersions -replace '(?m)^SkiaSharp.Views.Gtk4.*\r?\n', '') '4.152.0')
Assert-Equal 4 $olderShipping.Count 'An older source inventory acquired a newer package ID.'
Assert-Equal '14.2.1.300' ($olderShipping | Where-Object Id -eq HarfBuzzSharp).Version `
    'Stable publication unexpectedly acquired a suffix.'
$zeroRevision = ConvertFrom-ReleasePackageVersions `
    ($shippingVersions.Replace('14.2.1.300', '14.2.1.0')) '4.152.0'
Assert-Equal '14.2.1' ($zeroRevision | Where-Object Id -eq HarfBuzzSharp).Version `
    'NuGet normalization of a zero fourth component was not preserved.'
Assert-Throws { ConvertFrom-ReleasePackageVersions "$shippingVersions`nSkiaSharp nuget 4.152.0" '4.152.0' } `
    'Duplicate' 'Duplicate shipping package IDs were accepted.'
Assert-Throws { ConvertFrom-ReleasePackageVersions $shippingVersions '4.153.0' } `
    'both package families' 'An inventory from the wrong source revision was accepted.'
Assert-Throws { Get-NuGetPublication -ExpectedPackages @() } 'nonempty' `
    'An empty inventory was marked complete.'

$publicationCache = @{}
foreach ($package in $expectedShipping) {
    $publicationCache[$package.Id] = [pscustomobject] @{
        Available = $true; Versions = @($package.Version); Message = ''
    }
}
$completePublication = Get-NuGetPublication $expectedShipping $publicationCache
Assert-Equal 'complete' $completePublication.State 'Complete publication of both families was rejected.'
Assert-Equal 5 $completePublication.PublishedCount 'The published count did not include both families.'
$publicationCache['SkiaSharp.Views.Gtk4'].Versions = @()
$partialPublication = Get-NuGetPublication $expectedShipping $publicationCache
Assert-Equal 'partial' $partialPublication.State 'A missing views package was hidden by a public SkiaSharp anchor.'
Assert-Equal @('SkiaSharp.Views.Gtk4') @($partialPublication.MissingPackages.Id) `
    'The partial shipment did not identify its exact missing package.'
Assert-Equal @('4.152.0-rc.1.123.4') @($partialPublication.MissingPackages.Version) `
    'The missing-package result omitted the exact version.'
$publicationCache['SkiaSharp'].Versions = @()
$anchorlessPublication = Get-NuGetPublication $expectedShipping $publicationCache
Assert-Equal 'partial' $anchorlessPublication.State 'A missing anchor hid other published packages.'
$publicationCache['HarfBuzzSharp'].Versions = @('14.2.1.300-rc.1.999.9')
$wrongFamilyBuild = Get-NuGetPublication $expectedShipping $publicationCache
Assert-True ($wrongFamilyBuild.MissingPackages.Id -contains 'HarfBuzzSharp') `
    'A HarfBuzz package from another build satisfied the shipment.'
foreach ($index in $publicationCache.Values) { $index.Versions = @() }
Assert-Equal 'missing' (Get-NuGetPublication $expectedShipping $publicationCache).State `
    'A wholly unpublished shipment was called partial.'
$publicationCache['SkiaSharp'].Available = $false
$publicationCache['SkiaSharp'].Message = 'HTTP 503'
$unavailablePublication = Get-NuGetPublication $expectedShipping $publicationCache
Assert-Equal 'unavailable' $unavailablePublication.State 'A failed registry check was classified as missing.'
Assert-Equal 4 $unavailablePublication.MissingPackages.Count 'Known absences disappeared during an outage.'
Assert-Equal @('SkiaSharp') @($unavailablePublication.UnavailablePackages.Id) `
    'The unavailable package was not identified.'

$script:RegistryCalls = 0
$script:RegistryFallbackCalls = 0
function global:Invoke-RestMethod {
    $script:RegistryCalls++
    throw 'Registry temporarily unavailable (HTTP 503).'
}
function global:Invoke-WebRequest {
    $script:RegistryFallbackCalls++
    throw 'Fallback temporarily unavailable (HTTP 502).'
}
try {
    $failureCache = @{}
    $failedIndex = Get-NuGetVersionIndex 'SkiaSharp' $failureCache
    $null = Get-NuGetVersionIndex 'SkiaSharp' $failureCache
    Assert-Equal 1 $script:RegistryCalls 'Registry failures were not cached within an audit.'
    Assert-Equal 2 $script:RegistryFallbackCalls 'Fallback failures were not cached within an audit.'
    Assert-True (!$failedIndex.Available -and $failedIndex.Message -match '503' -and
        $failedIndex.Message -match 'v2 .*502' -and $failedIndex.Message -match 'website .*502') `
        'The registry or fallback service errors were hidden.'
} finally {
    Remove-Item Function:\Invoke-RestMethod
    Remove-Item Function:\Invoke-WebRequest
}
function global:Invoke-RestMethod {
    $response = [Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::NotFound)
    throw [Microsoft.PowerShell.Commands.HttpResponseException]::new('Not Found', $response)
}
function global:Invoke-WebRequest { throw 'A definitive v3 404 must not contact fallbacks.' }
try {
    $absentId = Get-NuGetVersionIndex 'New.Shipping.Package' @{}
    Assert-True $absentId.Available 'A real HTTP 404 was classified as a service outage.'
    Assert-Equal 0 $absentId.Versions.Count 'An absent package ID acquired published versions.'
} finally {
    Remove-Item Function:\Invoke-RestMethod
    Remove-Item Function:\Invoke-WebRequest
}

$script:NuGetWebResponses = @{}
$script:NuGetRequests = [Collections.Generic.List[string]]::new()
$script:NuGetPrimary = { throw 'v3 TLS unavailable.' }
function global:Invoke-RestMethod { & $script:NuGetPrimary }
function global:Invoke-WebRequest {
    param($Uri, $Method = 'Get', $SessionVariable, $WebSession, $Body, $TimeoutSec, $Headers)
    $key = "$Method $Uri"
    $script:NuGetRequests.Add($key)
    if (!$script:NuGetWebResponses.ContainsKey($key)) { throw "No test response for $key." }
    if ($SessionVariable) {
        & (Get-Module Publishing.Common) {
            param($Name)
            Set-Variable -Name $Name -Value 'gallery-session' -Scope Script
        } $SessionVariable
    }
    $response = $script:NuGetWebResponses[$key]
    if ($response -is [scriptblock]) { return & $response }
    return $response
}
try {
    $script:NuGetPrimary = { [pscustomobject] @{ versions = @('4.155.3') } }
    Assert-Equal @('4.155.3') @(Get-NuGetPackageVersions 'SkiaSharp') `
        'A healthy v3 catalogue changed its versions.'
    Assert-Equal 0 $script:NuGetRequests.Count 'A healthy v3 catalogue contacted fallback sources.'
    $script:NuGetPrimary = { throw 'v3 TLS unavailable.' }
    $v2Uri = 'https://www.nuget.org/api/v2/package-versions/SkiaSharp?includePrerelease=true&semVerLevel=2.0.0'
    $script:NuGetWebResponses["Get $v2Uri"] = [pscustomobject] @{ Content = '["4.155.0.0","4.155.3"]' }
    $v2Index = Get-NuGetVersionIndex 'SkiaSharp' @{}
    Assert-Equal @('4.155.0', '4.155.3') $v2Index.Versions `
        'The compact v2 fallback lost versions or used non-normalized versions.'
    Assert-True ($v2Index.Available -and $v2Index.Source -eq 'v2' -and
        $v2Index.Url -eq $v2Uri -and $v2Index.Message -match 'v3 TLS unavailable') `
        'The v2 fallback hid its source or the primary failure.'

    Assert-Throws { Resolve-NuGetPackageVersion 'SkiaSharp' '4.155.0-rc.1' } `
        'supply the exact' 'The listed-only v2 catalogue claimed an exhaustive prerelease identity.'
    $script:NuGetWebResponses["Get $v2Uri"] = { throw 'v2 catalogue unavailable (HTTP 502).' }
    $websiteUri = 'https://www.nuget.org/packages/SkiaSharp'
    $script:NuGetWebResponses["Get $websiteUri"] = [pscustomobject] @{
        InputFields = @([pscustomobject] @{ name = '__RequestVerificationToken'; value = 'gallery-token' })
        Content = @'
<html><head><meta property="og:title" content="SkiaSharp 4.155.3" /></head>
<a href="/packages/SkiaSharp/99.0.0">Unrelated readme link</a>
<table aria-label="Version History of SkiaSharp"><tbody>
<tr><td><a href="/packages/SkiaSharp/4.155.3">4.155.3</a></td></tr>
</tbody></table><button id="load-more-versions"></button></html>
'@
    }
    $script:NuGetWebResponses["Post $websiteUri/4.155.3/versiontable"] = {
        if ($WebSession -ne 'gallery-session' -or $Body.__RequestVerificationToken -ne 'gallery-token') {
            throw 'Full website history requires its session and antiforgery token.'
        }
        [pscustomobject] @{ Content = @'
<thead><tr><th>Version</th></tr></thead><tbody>
<tr><td><a href="/packages/SkiaSharp/4.155.3">4.155.3</a></td></tr>
<tr><td><a href="/packages/SkiaSharp/4.154.0">4.154.0</a></td></tr>
</tbody>
'@ }
    }
    $websiteIndex = Get-NuGetVersionIndex 'SkiaSharp' @{}
    Assert-True ($websiteIndex.Available -and $websiteIndex.Source -eq 'website' -and
        $websiteIndex.Message -match 'v3 TLS unavailable' -and $websiteIndex.Message -match '502') `
        "The website fallback hid the preceding service failures: $($websiteIndex | ConvertTo-Json -Compress -Depth 4)"
    Assert-Equal @('4.154.0', '4.155.3') $websiteIndex.Versions `
        'Website discovery retained unrelated versions, readme links, or only the shortened history.'
    Assert-Throws { Resolve-NuGetPackageVersion 'SkiaSharp' '4.155.0-rc.1' } `
        'supply the exact' 'Website-only discovery claimed an exhaustive prerelease identity.'

    $exactPackage = @([pscustomobject] @{ Id = 'SkiaSharp'; Version = '4.152.0-rc.1.123.4' })
    $exactUri = "$websiteUri/$($exactPackage[0].Version)"
    $script:NuGetWebResponses["Get $exactUri"] = [pscustomobject] @{ Content = @'
<head><meta property="og:title" content="SkiaSharp 4.152.0-rc.1.123.4" /></head>
'@ }
    $unlisted = Get-NuGetPublication $exactPackage @{ SkiaSharp = $websiteIndex }
    Assert-True ($unlisted.State -eq 'complete' -and $unlisted.Packages[0].Url -eq $exactUri) `
        'An exact unlisted package was incorrectly marked missing from gallery history.'
    $script:NuGetWebResponses["Get $exactUri"] = [pscustomobject] @{ Content = @'
<head><meta property="og:title" content="SkiaSharp 4.155.3" /></head>
The specified version 4.152.0-rc.1.123.4 was not found. You have been taken to version 4.155.3.
'@ }
    Assert-Equal 'missing' (Get-NuGetPublication $exactPackage @{ SkiaSharp = $v2Index }).State `
        'A website HTTP 200 version-not-found page was accepted as an exact public package.'
    $script:NuGetWebResponses["Get $exactUri"] = { throw 'Website temporarily unavailable (HTTP 503).' }
    Assert-Equal 'unavailable' (Get-NuGetPublication $exactPackage @{ SkiaSharp = $websiteIndex }).State `
        'An exact-version website outage was treated as package absence.'
    $script:NuGetWebResponses["Get $exactUri"] = [pscustomobject] @{ Content = @'
<head><meta property="og:title" content="Other.Package 4.152.0-rc.1.123.4" /></head>
'@ }
    Assert-Equal 'unavailable' (Get-NuGetPublication $exactPackage @{ SkiaSharp = $websiteIndex }).State `
        'A website page for another package was accepted as publication evidence.'

    $script:NuGetWebResponses["Get $websiteUri"] = [pscustomobject] @{ Content = '<html>Service unavailable</html>' }
    $brokenWebsite = Get-NuGetVersionIndex 'SkiaSharp' @{}
    Assert-True (!$brokenWebsite.Available -and $brokenWebsite.Message -match 'did not identify SkiaSharp') `
        'An unrecognized website page was treated as an empty catalogue.'
    $script:NuGetWebResponses["Get $v2Uri"] = [pscustomobject] @{
        Content = '{"versions":["4.155.3"]}'
    }
    Assert-True (!(Get-NuGetVersionIndex 'SkiaSharp' @{}).Available) `
        'A malformed compact v2 catalogue was accepted.'
    $script:NuGetWebResponses["Get $v2Uri"] = [pscustomobject] @{ Content = '[]' }
    $emptyIndex = Get-NuGetVersionIndex 'SkiaSharp' @{}
    Assert-True ($emptyIndex.Available -and $emptyIndex.Versions.Count -eq 0) `
        'An empty v2 version list was incorrectly classified as an outage.'

    $sourceUri = 'https://api.nuget.org/v3-flatcontainer/skiasharp/4.155.3/skiasharp.nuspec'
    $downloadUri = 'https://www.nuget.org/api/v2/package/SkiaSharp/4.155.3'
    $sourceNuspec = '<package><metadata><id>SkiaSharp</id><version>4.155.3</version><repository branch="release/4.155.3" commit="' + ('a' * 40) + '" /></metadata></package>'
    $script:NuGetWebResponses["Get $sourceUri"] = { throw 'v3 nuspec TLS unavailable.' }
    $script:NuGetRangeMode = 'normal'
    $script:NuGetWebResponses["Get $downloadUri"] = {
        if (!$Headers.Range) { throw 'Do not download the full package to read its nuspec.' }
        $range = $Headers.Range.Substring(6).Split('-')
        $start = if (!$range[0]) { [Math]::Max(0, $script:NuGetZipBytes.Length - [int] $range[1]) } else {
            [int] $range[0]
        }
        $end = if (!$range[0]) { $script:NuGetZipBytes.Length - 1 } else { [int] $range[1] }
        $bytes = [byte[]] $script:NuGetZipBytes[$start..$end]
        $script:NuGetRangeBytes += $bytes.Length
        $tag = if ($script:NuGetRangeMode -eq 'changed' -and $Headers['If-Match']) { '"changed"' } else {
            'package-etag'
        }
        if ($Headers.Range -ne 'bytes=-65557' -and $Headers['If-Match'] -ne '"package-etag"') {
            throw 'Subsequent nuspec ranges must be conditional on the original package ETag.'
        }
        if ($script:NuGetRangeMode -eq 'truncated') { $bytes = [byte[]] $bytes[0..($bytes.Length - 2)] }
        [pscustomobject] @{
            StatusCode = if ($script:NuGetRangeMode -eq 'ignored') { 200 } else { 206 }
            Headers = @{ 'Content-Range' = "bytes $start-$end/$($script:NuGetZipBytes.Length)"; ETag = $tag }
            Content = $bytes
            RawContentStream = [IO.MemoryStream]::new($bytes, $false)
        }
    }
    foreach ($compression in @([IO.Compression.CompressionLevel]::Optimal, [IO.Compression.CompressionLevel]::NoCompression)) {
        $stream = [IO.MemoryStream]::new()
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        $padding = $zip.CreateEntry('native/library.bin', [IO.Compression.CompressionLevel]::NoCompression).Open()
        $padding.Write([byte[]]::new(131072))
        $padding.Dispose()
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('SkiaSharp.nuspec', $compression).Open())
        $writer.Write($sourceNuspec)
        $writer.Dispose()
        $zip.Dispose()
        $script:NuGetZipBytes = $stream.ToArray()
        $stream.Dispose()
        $script:NuGetRangeBytes = 0
        $fallbackSource = Get-NuGetPackageSource 'SkiaSharp' '4.155.3'
        Assert-Equal 'release/4.155.3' $fallbackSource.Branch 'The ranged nuspec read lost the source branch.'
        Assert-Equal ('a' * 40) $fallbackSource.Commit 'The ranged nuspec read lost the source commit.'
        Assert-True ($script:NuGetRangeBytes -lt 70000) `
            'Reading the nuspec transferred the package payload instead of only ZIP metadata and the entry.'
    }
    foreach ($mode in @('ignored', 'changed', 'truncated')) {
        $script:NuGetRangeMode = $mode
        Assert-Throws { Get-NuGetPackageSource 'SkiaSharp' '4.155.3' } 'consistent byte range|incorrect byte range' `
            "The ranged nuspec reader accepted a $mode response."
    }
    $script:NuGetWebResponses["Get $downloadUri"] = { throw 'Package CDN unavailable.' }
    Assert-Throws { Get-NuGetPackageSource 'SkiaSharp' '4.155.3' } `
        'v3 nuspec TLS unavailable.*Package CDN unavailable.*website cannot verify' `
        'Unavailable nuspec provenance was replaced by website availability.'
    $script:NuGetWebResponses["Get $sourceUri"] = [pscustomobject] @{
        Content = $sourceNuspec.Replace('<id>SkiaSharp</id>', '<id>Other.Package</id>')
    }
    $script:NuGetRequests.Clear()
    Assert-Throws { Get-NuGetPackageSource 'SkiaSharp' '4.155.3' } 'does not identify SkiaSharp' `
        'A nuspec for another package was accepted.'
    Assert-Equal @("Get $sourceUri") @($script:NuGetRequests) `
        'A provenance mismatch was hidden by retrying another source.'
    $script:NuGetWebResponses["Get $sourceUri"] = [pscustomobject] @{
        Content = $sourceNuspec.Replace('<version>4.155.3</version>', '<version>4.155.3.0</version>')
    }
    Assert-Equal ('a' * 40) (Get-NuGetPackageSource 'SkiaSharp' '4.155.3').Commit `
        'A NuGet-normalized zero revision was rejected in the exact package nuspec.'
} finally {
    Remove-Item Function:\Invoke-RestMethod
    Remove-Item Function:\Invoke-WebRequest
    & (Get-Module Publishing.Common) { Remove-Variable -Name session -Scope Script -ErrorAction SilentlyContinue }
}

# The current Windows product pack inputs and shipping rows enumerate the same IDs.
$currentVersionText = Get-Content (Join-Path $repositoryRoot 'scripts/VERSIONS.txt') -Raw
$currentVersion = [regex]::Match($currentVersionText, '(?m)^SkiaSharp\s+nuget\s+(\S+)').Groups[1].Value
$currentShipping = ConvertFrom-ReleasePackageVersions $currentVersionText $currentVersion
$windowsPack = Get-Content (Join-Path $repositoryRoot 'source/SkiaSharpSource.Windows.slnf') -Raw | ConvertFrom-Json
$packIds = @($windowsPack.solution.projects | ForEach-Object {
    [IO.Path]::GetFileNameWithoutExtension(($_ -replace '\\', '/'))
} | Sort-Object)
Assert-Equal $packIds @($currentShipping.Id | Sort-Object) `
    'VERSIONS shipping rows no longer match product pack inputs; review the inventory contract.'
$finishScript = Get-Content $finishPath -Raw
Assert-True ($finishScript -match '(?s)Get-ReleaseExpectedPackages.*Get-NuGetPublication.*Cannot Finish.*Push-ReleaseTag') `
    'Finish does not check the complete package set before mutating tags.'
$releaseTopology = @(
    'v2.88.4-preview.95',
    'v4.150.2',
    'v4.150.3',
    'v4.151.0',
    'v4.151.1',
    'v4.151.2',
    'v4.152.0-preview.1.1',
    'v4.152.0-rc.1.26426.14',
    'v4.153.0-preview.1.26454.6',
    'v4.154.0-preview.1.26454.9',
    'v4.154.0-gpu1'
)
Assert-Equal 'v4.152.0-rc.1.26426.14' `
    (Get-PreviousShippedTag 'v4.153.0-preview.1.26454.6' $releaseTopology) `
    'The 4.153 preview fell back past the 4.152 RC shipment.'
Assert-Equal 'v4.153.0-preview.1.26454.6' `
    (Get-PreviousShippedTag 'v4.154.0-preview.1.26454.9' $releaseTopology) `
    'The 4.154 preview fell back past the 4.153 preview shipment.'
Assert-Equal 'v4.150.2' (Get-PreviousShippedTag 'v4.150.3' $releaseTopology) `
    'A parallel 4.150 patch did not stay on its own semantic release line.'
Assert-Throws { Get-PreviousShippedTag 'v4.154.0-beta.1' $releaseTopology } 'not an exact' `
    'A decorative tag was accepted as a shipment.'
$pages = @(
    @([pscustomobject] @{ number = 1 }, [pscustomobject] @{ number = 2 }),
    @([pscustomobject] @{ number = 3 })
)
Assert-Equal @(1, 2, 3) @((Expand-GitHubPages $pages).number) 'GitHub pages were not flattened.'

# Uses the current PowerShell executable as gh to exercise native streams offline.
$gitHubModule = Get-Module GitHub.Common
& $gitHubModule {
    Set-Alias -Name gh -Value (Get-Process -Id $PID).Path -Scope Script
}
try {
    $nativeFailureArguments = @(
        '-NoLogo', '-NoProfile', '-Command',
        '[Console]::Out.WriteLine(''{"message":"Not Found"}''); [Console]::Error.WriteLine("original API failure (HTTP 404)"); exit 7'
    )
    $nativeFailure = Invoke-GitHub -Arguments $nativeFailureArguments -AllowFailure
    Assert-Equal 7 $nativeFailure.ExitCode 'A native gh failure lost its exit code.'
    Assert-Equal '{"message":"Not Found"}' $nativeFailure.Output `
        'Native stderr contaminated the gh stdout result.'
    Assert-Equal 'original API failure (HTTP 404)' $nativeFailure.Error `
        'A native gh failure lost its original stderr.'
    Assert-Throws {
        Invoke-GitHub -Arguments $nativeFailureArguments
    } 'gh.*failed \(7\).*original API failure \(HTTP 404\)' `
        'A native gh failure did not report its operation, exit code, and original error.'
    Assert-Throws {
        Invoke-GitHubJson -Arguments $nativeFailureArguments
    } 'original API failure \(HTTP 404\)' `
        'A failed gh JSON request hid the original error behind JSON parsing.'

    $nativeWarningArguments = @(
        '-NoLogo', '-NoProfile', '-Command',
        '[Console]::Error.WriteLine("successful stderr warning"); [Console]::Out.WriteLine(''{"number":42}''); exit 0'
    )
    $nativeWarning = Invoke-GitHub -Arguments $nativeWarningArguments -WriteOutput
    Assert-Equal 0 $nativeWarning.ExitCode 'A successful native gh warning became a failure.'
    Assert-Equal '{"number":42}' $nativeWarning.Output 'A successful warning contaminated gh JSON.'
    Assert-Equal 'successful stderr warning' $nativeWarning.Error `
        'Successful native stderr was not retained separately.'
    Assert-Equal 42 (Invoke-GitHubJson -Arguments $nativeWarningArguments).number `
        'A successful native stderr warning prevented JSON parsing.'
} finally {
    & $gitHubModule { Remove-Item Alias:\gh }
}

$script:GhFailureArguments = @()
function global:gh {
    $script:GhFailureArguments = @($args)
    $global:LASTEXITCODE = 23
    Write-Error 'original fake failure (HTTP 403)' -ErrorAction Continue
    '{"message":"Forbidden"}'
}
try {
    $fakeFailure = Invoke-GitHub -Arguments @('api', 'repos/dotnet/SkiaSharp/issues/42') -AllowFailure
    Assert-Equal 23 $fakeFailure.ExitCode 'A fake gh global exit code was shadowed.'
    Assert-Equal '{"message":"Forbidden"}' $fakeFailure.Output 'Fake stderr contaminated stdout.'
    Assert-Equal 'original fake failure (HTTP 403)' $fakeFailure.Error 'Fake stderr was lost.'
    Assert-Equal @('api', 'repos/dotnet/SkiaSharp/issues/42') $script:GhFailureArguments `
        'The gh argument array was not preserved.'
    Assert-Throws {
        Invoke-GitHub -Arguments @('api', 'repos/dotnet/SkiaSharp/issues/42')
    } 'api repos/dotnet/SkiaSharp/issues/42.*original fake failure \(HTTP 403\)' `
        'A fake gh failure did not retain the API operation and original error.'
} finally {
    Remove-Item Function:\gh
}
function global:gh {
    $global:LASTEXITCODE = 0
    Write-Error 'successful fake warning' -ErrorAction Continue
    '{"number":43}'
}
try {
    Assert-Equal 43 (Invoke-GitHubJson -Arguments @('api', 'test')).number `
        'A successful fake stderr warning prevented JSON parsing.'
} finally {
    Remove-Item Function:\gh
}

$buildBranch = 'release/4.152.1'
$buildCommit = 'a' * 40
$greenBuildFixture = [pscustomobject] @{
    id = 100
    buildNumber = '4.152.1+test'
    sourceVersion = $buildCommit
    status = 'completed'
    result = 'succeeded'
    queueTime = '2026-09-17T00:00:00Z'
    finishTime = '2026-09-17T00:10:00Z'
    tags = @('BAR ID - 331115')
}
$greenBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch `
    -Commit $buildCommit `
    -Builds @($greenBuildFixture)
Assert-Equal 'green' $greenBuild.State 'A successful exact-tip package build was not green.'
Assert-Equal 331115 $greenBuild.BarId 'The package build BAR ID was not extracted.'
Assert-Equal $true $greenBuild.Ready 'A successful exact-tip BAR was not release-ready.'
$failedBuildFixture = [pscustomobject] @{
    id = 101
    buildNumber = '4.152.1+retry'
    sourceVersion = $buildCommit
    status = 'completed'
    result = 'failed'
    queueTime = '2026-09-17T00:20:00Z'
    finishTime = '2026-09-17T00:30:00Z'
    tags = @()
}
$failedBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch `
    -Commit $buildCommit `
    -Builds @($greenBuildFixture, $failedBuildFixture)
Assert-Equal 100 $failedBuild.BuildId 'A newer failed rerun displaced an exact-tip green build.'
Assert-Equal 'green' $failedBuild.State 'A newer failed rerun hid an older green build.'
Assert-Equal @(101) @($failedBuild.NewerBuilds.BuildId) 'The failed rerun was not reported.'
$canceledBuildFixture = [pscustomobject] @{
    id = 105
    buildNumber = '4.152.1+canceled'
    sourceVersion = $buildCommit
    status = 'completed'
    result = 'canceled'
    queueTime = '2026-09-17T00:35:00Z'
    finishTime = '2026-09-17T00:36:00Z'
    tags = @()
}
$canceledBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch `
    -Commit $buildCommit `
    -Builds @($canceledBuildFixture)
Assert-Equal 'canceled' $canceledBuild.State `
    'A canceled exact-tip build was folded into the generic failed state.'
$rerunBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch -Commit $buildCommit `
    -Builds @($greenBuildFixture, $canceledBuildFixture)
Assert-Equal 100 $rerunBuild.BuildId 'A canceled rerun displaced a usable BAR.'
Assert-Equal $true $rerunBuild.Ready 'A canceled rerun blocked a prior green BAR.'
Assert-Equal @(105) @($rerunBuild.NewerBuilds.BuildId) 'The canceled rerun was not reported.'
$newerGreenBuild = [pscustomobject] @{
    id = 106
    buildNumber = '4.152.1+green-rerun'
    sourceVersion = $buildCommit
    status = 'completed'
    result = 'succeeded'
    tags = @('BAR ID - 331116')
}
$latestGreen = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch -Commit $buildCommit `
    -Builds @($greenBuildFixture, $newerGreenBuild)
Assert-Equal 106 $latestGreen.BuildId 'The most recent usable BAR was not preferred.'
Assert-Equal 331116 $latestGreen.BarId 'The newer usable BAR was not selected.'
$partialBuildFixture = [pscustomobject] @{
    id = 104
    buildNumber = '4.152.1+partial'
    sourceVersion = $buildCommit
    status = 'completed'
    result = 'partiallySucceeded'
    tags = @('BAR ID - 331117')
}
$partialBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch -Commit $buildCommit `
    -Builds @($partialBuildFixture, $canceledBuildFixture)
Assert-Equal 'partial' $partialBuild.State 'A partial BAR was hidden by a canceled rerun.'
Assert-Equal 104 $partialBuild.BuildId 'The partially succeeded BAR was not reported.'
Assert-Equal 331117 $partialBuild.BarId 'The partial BAR provenance was lost.'
Assert-Equal $false $partialBuild.Ready 'A partial BAR was marked publish-ready.'
$partialWithoutBar = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch -Commit $buildCommit `
    -Builds @([pscustomobject] @{
        id = 107
        sourceVersion = $buildCommit
        status = 'completed'
        result = 'partiallySucceeded'
        tags = @()
    })
Assert-Equal $false $partialWithoutBar.Ready 'A partial build without a BAR was marked ready.'
Assert-True ($partialWithoutBar.Message -match 'without a BAR ID') `
    'The partial build did not report its missing BAR.'
$greenOverPartial = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch -Commit $buildCommit `
    -Builds @($greenBuildFixture, $partialBuildFixture, $canceledBuildFixture)
Assert-Equal 100 $greenOverPartial.BuildId 'A partial BAR displaced a green BAR.'
$runningBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch `
    -Commit $buildCommit `
    -Builds @([pscustomobject] @{
        id = 102
        buildNumber = '4.152.1+running'
        sourceVersion = $buildCommit
        status = 'inProgress'
        result = ''
        queueTime = '2026-09-17T00:40:00Z'
        finishTime = $null
        tags = @()
    })
Assert-Equal 'running' $runningBuild.State 'An active exact-tip build was not reported as running.'
$missingBarBuild = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch `
    -Commit $buildCommit `
    -Builds @([pscustomobject] @{
        id = 103
        buildNumber = '4.152.1+missing-bar'
        sourceVersion = $buildCommit
        status = 'completed'
        result = 'succeeded'
        queueTime = '2026-09-17T00:50:00Z'
        finishTime = '2026-09-17T01:00:00Z'
        tags = @()
    })
Assert-Equal 'incomplete' $missingBarBuild.State 'A successful build without a BAR ID was marked green.'
$notBuilt = ConvertTo-ReleasePackageBuildState `
    -Branch $buildBranch `
    -Commit $buildCommit `
    -Builds @([pscustomobject] @{
        id = 104
        sourceVersion = ('b' * 40)
        status = 'completed'
        result = 'succeeded'
        tags = @('BAR ID - 999999')
    })
Assert-Equal 'not built' $notBuilt.State 'A build from another commit was accepted for the branch tip.'
$script:FakeAzCalls = 0
function global:az {
    $script:FakeAzCalls++
    $global:LASTEXITCODE = 1
    'The internal pipeline could not be reached.'
}
try {
    $unavailableBuild = Get-ReleasePackageBuild -Branch $buildBranch -Commit $buildCommit
} finally {
    Remove-Item Function:\az
}
Assert-Equal 1 $script:FakeAzCalls 'The package build lookup did not invoke Azure DevOps.'
Assert-Equal $false $unavailableBuild.Available `
    'An unavailable internal pipeline was treated as a completed build check.'
Assert-Equal 'unavailable' $unavailableBuild.State `
    'An unavailable internal pipeline did not preserve its distinct state.'
$script:BuildPageRequests = @()
function global:az {
    $script:BuildPageRequests += ,@($args)
    $global:LASTEXITCODE = 0
    if (@($args | Where-Object { $_ -eq 'continuationToken=second-page' }).Count) {
        $page = @{
            value = @($greenBuildFixture)
            continuation_token = $null
        }
    } else {
        $page = @{
            value = @($canceledBuildFixture)
            continuation_token = 'second-page'
        }
    }
    ConvertTo-Json $page -Depth 10 -Compress
}
try {
    $pagedBuild = Get-ReleasePackageBuild -Branch $buildBranch -Commit $buildCommit
} finally {
    Remove-Item Function:\az
}
Assert-Equal 2 $script:BuildPageRequests.Count 'The build lookup did not follow the next page.'
Assert-True $pagedBuild.Available "The paged lookup failed: $($pagedBuild.Message)"
Assert-Equal 100 $pagedBuild.BuildId 'The paged lookup missed the older usable BAR.'
Assert-Equal 331115 $pagedBuild.BarId 'The paged lookup lost the BAR ID.'
Assert-Equal @(105) @($pagedBuild.NewerBuilds.BuildId) `
    'The paged lookup omitted the newer canceled rerun.'

$script:ReleaseViewArguments = @()
function global:gh {
    $script:ReleaseViewArguments = @($args)
    $global:LASTEXITCODE = 0
    'release not found'
}
try {
    Assert-Equal $null (Get-GitHubRelease `
        -Repository 'dotnet/SkiaSharp' `
        -Tag 'v4.153.0-rc.1.26456.2') `
        'A successful non-JSON missing-release response was not treated as absent.'
} finally {
    Remove-Item Function:\gh
}
Assert-True (($script:ReleaseViewArguments -join ' ') -match
    'release view v4\.153\.0-rc\.1\.26456\.2') `
    'The missing-release regression did not exercise gh release view.'

$script:PullListArguments = @()
function global:gh {
    $script:PullListArguments = @($args)
    $global:LASTEXITCODE = 0
    @'
[
  {
    "number": 5062,
    "title": "[skia-sync] Merge upstream chrome/m153 bug fixes",
    "headRefName": "skia-sync/release-4.153.x",
    "headRefOid": "2222222222222222222222222222222222222222",
    "baseRefName": "release/4.153.x",
    "baseRefOid": "1111111111111111111111111111111111111111",
    "isDraft": false,
    "mergeStateStatus": "BLOCKED",
    "url": "https://github.com/dotnet/SkiaSharp/pull/5062"
  }
]
'@
}
try {
    $openPullRequests = @(Get-GitHubOpenPullRequests `
        -Repository 'dotnet/SkiaSharp' `
        -Head 'skia-sync/release-4.153.x' `
        -Base 'release/4.153.x')
} finally {
    Remove-Item Function:\gh
}
Assert-Equal @(5062) @($openPullRequests.number) `
    'The exact open maintenance pull request was not returned.'
Assert-True (($script:PullListArguments -join ' ') -match '--head skia-sync/release-4\.153\.x' -and
    ($script:PullListArguments -join ' ') -match '--base release/4\.153\.x') `
    'The maintenance pull request query was not scoped to the expected head/base pair.'
$script:ComparisonArguments = @()
function global:gh {
    $script:ComparisonArguments = @($args)
    $global:LASTEXITCODE = 0
    '{"behind_by":3,"ahead_by":12,"status":"diverged"}'
}
try {
    $comparison = Get-GitHubComparison `
        -Repository 'dotnet/skia' `
        -Base 'upstream-sha' `
        -Head 'release/4.153.x'
} finally {
    Remove-Item Function:\gh
}
Assert-Equal 3 $comparison.behind_by 'The GitHub comparison did not retain behind_by.'
Assert-True (($script:ComparisonArguments -join ' ') -match
    'repos/dotnet/skia/compare/upstream-sha\.\.\.release/4\.153\.x') `
    'The upstream comparison did not use upstream as the base and dotnet/skia as the head.'
$script:PullListArguments = @()
function global:gh {
    $script:PullListArguments = @($args)
    $global:LASTEXITCODE = 0
    '[]'
}
try {
    Assert-Equal 0 @(Get-GitHubOpenPullRequests `
        -Repository 'dotnet/SkiaSharp' `
        -Head 'skia-sync/release-4.152.x' `
        -Base 'release/4.152.x').Count `
        'An empty pull request query produced a phantom result.'
} finally {
    Remove-Item Function:\gh
}

$script:FakeGhCalls = 0
function global:gh {
    $script:FakeGhCalls++
    throw 'Dry-run unexpectedly called gh.'
}
$dryMutation = @(Invoke-GitHubMutation `
    -Arguments @('api', 'repos/dotnet/SkiaSharp/issues/1', '-X', 'PATCH') `
    -Description 'Update issue' 6>&1) -join "`n"
Assert-Equal 0 $script:FakeGhCalls 'A dry-run GitHub mutation invoked gh.'
Assert-True ($dryMutation -match 'requires -Push') 'A dry-run GitHub mutation did not explain its guard.'
Remove-Item Function:\gh

$versionRoot = Join-Path $PSScriptRoot ".version-test-$([guid]::NewGuid().ToString('N'))"
try {
    $null = New-Item -ItemType Directory -Path (Join-Path $versionRoot 'scripts') -Force
    @'
SkiaSharp        nuget       4.152.0
libSkiaSharp     milestone   152
'@ | Set-Content (Join-Path $versionRoot 'scripts/VERSIONS.txt')
    $repositoryVersion = Get-RepositoryReleaseVersion -Root $versionRoot
    Assert-Equal 4 $repositoryVersion.Major 'The repository major version was not read.'
    Assert-Equal 152 $repositoryVersion.Milestone 'The Skia milestone was not read.'
} finally {
    Remove-Item $versionRoot -Recurse -Force -ErrorAction SilentlyContinue
}

$gitRoot = Join-Path $PSScriptRoot ".common-git-$([guid]::NewGuid().ToString('N'))"
$bareRoot = "$gitRoot.git"
$readerRoot = "$gitRoot-reader"
try {
    $null = New-Item -ItemType Directory -Path $gitRoot
    & git -C $gitRoot init --quiet
    & git -C $gitRoot config user.name 'Publishing Tests'
    & git -C $gitRoot config user.email 'publishing@example.invalid'
    & git -C $gitRoot commit --quiet --allow-empty -m 'Initial'
    Assert-Equal $null (Assert-GitWorktreeClean $gitRoot) 'A clean worktree was rejected.'
    'dirty' | Set-Content (Join-Path $gitRoot 'dirty.txt')
    Assert-Throws { Assert-GitWorktreeClean $gitRoot } 'must be clean' 'A dirty worktree was accepted.'
    Remove-Item (Join-Path $gitRoot 'dirty.txt')
    'tree entry' | Set-Content (Join-Path $gitRoot 'tree-entry.txt')
    & git -C $gitRoot add tree-entry.txt
    & git -C $gitRoot commit --quiet -m 'Add tree entry'
    & git -C $gitRoot branch release/test
    & git init --quiet --bare $bareRoot
    & git -C $gitRoot remote add origin $bareRoot
    $localSha = (git -C $gitRoot rev-parse release/test).Trim()
    Assert-Equal $localSha (Get-LocalBranchSha -Root $gitRoot -Branch release/test) `
        'A local branch SHA was not resolved.'
    $treeEntrySha = (git -C $gitRoot rev-parse 'release/test:tree-entry.txt').Trim()
    Assert-Equal $treeEntrySha (Get-GitTreeEntrySha `
        -Root $gitRoot `
        -Commit $localSha `
        -Path 'tree-entry.txt') `
        'A commit tree entry SHA was not resolved.'
    Push-ReleaseBranch `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Branch release/test `
        -LocalSha $localSha `
        -RemoteSha $null `
        -Description 'test' `
        -Push
    Assert-Equal $localSha (Get-RemoteBranchSha -Root $gitRoot -Remote $bareRoot -Branch release/test) `
        'A local test branch was not pushed.'
    $branchShas = Get-RemoteBranchShas `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Branches @('release/test', 'release/missing')
    Assert-Equal $localSha $branchShas['release/test'] `
        'The multi-branch remote lookup did not return the advertised branch.'
    Assert-Equal $false $branchShas.ContainsKey('release/missing') `
        'The multi-branch remote lookup invented a missing branch.'
    $null = New-Item -ItemType Directory -Path $readerRoot
    & git -C $readerRoot init --quiet
    $branchMap = Get-RemoteBranchMap `
        -Root $readerRoot `
        -Remote $bareRoot `
        -Pattern 'refs/heads/release/*'
    Assert-Equal $localSha $branchMap['release/test'] `
        'The remote branch map did not return the advertised branch tip.'
    & git -C $readerRoot cat-file -e "$localSha`^{commit}"
    Assert-Equal 0 $LASTEXITCODE `
        'The remote branch map did not fetch the advertised parent commit.'
    Assert-Equal $localSha (Get-ResolvedGitCommit `
        -Root $readerRoot `
        -Reference 'release/test' `
        -Remote $bareRoot) `
        'A remote branch did not resolve through its immutable advertised commit.'
    $dryBranch = @(Push-ReleaseBranch `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Branch release/dry `
        -LocalSha $localSha `
        -RemoteSha $null `
        -Description 'test' 6>&1) -join "`n"
    Assert-True ($dryBranch -match 'requires -Push') 'A dry branch push did not explain its guard.'
    Assert-Equal $null (Get-RemoteBranchSha -Root $gitRoot -Remote $bareRoot -Branch release/dry) `
        'A dry branch push changed its remote.'

    # --- Push-ReleaseTag: the irreversible path Finish uses to publish a release tag. ---
    # A tag is immutable once consumed by a release, so the guarded behaviours below
    # (dry-run refusal, create-and-verify, idempotent re-run, conflict rejection) are the
    # ones worth pinning. Everything here runs against a local bare remote: no network.
    $tagSha = (git -C $gitRoot rev-parse release/test).Trim()

    $virtualShipment = Get-ReleaseShipmentContract `
        -Root $gitRoot `
        -Version '4.153.0' `
        -Tag 'v4.153.0-preview.1.26426.14' `
        -SourceCommit $tagSha
    Assert-True $virtualShipment.IsVirtual 'A missing dry-run tag was not represented as a virtual shipment.'
    Assert-Equal @('v4.153.0-preview.1.26426.14') `
        (Add-PlannedReleaseShipmentTag -Tags @() -Shipment $virtualShipment) `
        'A virtual shipment was not included in dry-run milestone planning.'
    Assert-Throws {
        Get-ReleaseShipmentContract `
            -Root $gitRoot `
            -Version '4.153.0' `
            -Tag 'v4.153.0-preview.1.26426.14' `
            -SourceCommit $tagSha `
            -RequireTag
    } 'must exist' 'Push-mode milestone maintenance accepted a missing exact tag.'
    Assert-Throws {
        Get-ReleaseShipmentContract `
            -Root $gitRoot `
            -Version '4.153.0' `
            -Tag 'v4.154.0-preview.1.26426.14' `
            -SourceCommit $tagSha
    } 'does not match numeric' 'A planned tag for another numeric release was accepted.'
    Assert-Throws {
        Get-ReleaseShipmentContract `
            -Root $gitRoot `
            -Version '4.153.0' `
            -Tag 'v4.153.0-preview.1.26426.14' `
            -SourceCommit ''
    } 'supplied together' 'An unpaired planned tag was accepted.'

    $dryTag = @(Push-ReleaseTag `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Tag v9.9.9 `
        -SourceCommit $tagSha 6>&1) -join "`n"
    Assert-True ($dryTag -match 'requires -Push') 'A dry tag push did not explain its guard.'
    Assert-Equal $null (Get-RemoteTagSha -Root $gitRoot -Remote $bareRoot -Tag v9.9.9) `
        'A dry tag push created a remote tag.'

    Push-ReleaseTag `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Tag v9.9.9 `
        -SourceCommit $tagSha `
        -Push
    Assert-Equal $tagSha (Get-RemoteTagSha -Root $gitRoot -Remote $bareRoot -Tag v9.9.9) `
        'A release tag was not created at its source commit.'

    Push-ReleaseTag `
        -Root $gitRoot `
        -Remote origin `
        -Tag $virtualShipment.Tag `
        -SourceCommit $tagSha `
        -Push
    $verifiedShipment = Get-ReleaseShipmentContract `
        -Root $gitRoot `
        -Version $virtualShipment.Version `
        -Tag $virtualShipment.Tag `
        -SourceCommit $tagSha `
        -RequireTag
    Assert-True (!$verifiedShipment.IsVirtual) 'A verified push tag was still treated as virtual.'
    Assert-Equal @($virtualShipment.Tag) (Add-PlannedReleaseShipmentTag -Tags @($virtualShipment.Tag) -Shipment $verifiedShipment) `
        'A verified exact tag was duplicated during milestone planning.'

    # Re-running Finish must be safe: the tag already points at the same commit.
    $repeatTag = @(Push-ReleaseTag `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Tag v9.9.9 `
        -SourceCommit $tagSha `
        -Push 6>&1) -join "`n"
    Assert-True ($repeatTag -match "points to $tagSha") `
        'Re-pushing an identical tag was not reported as already ready.'

    # A tag that already points somewhere else must NEVER be moved.
    & git -C $gitRoot commit --quiet --allow-empty -m 'Second'
    $otherSha = (git -C $gitRoot rev-parse HEAD).Trim()
    & git -C $gitRoot push --quiet origin HEAD:refs/heads/other
    Assert-Throws {
        Get-ReleaseShipmentContract `
            -Root $gitRoot `
            -Version $virtualShipment.Version `
            -Tag $virtualShipment.Tag `
            -SourceCommit $otherSha `
            -RequireTag
    } 'expected' 'Push-mode milestone maintenance accepted a tag at the wrong source commit.'
    Assert-Throws { Push-ReleaseTag `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Tag v9.9.9 `
        -SourceCommit $otherSha `
        -Push } 'expected' 'A conflicting release tag was silently accepted.'
    Assert-Equal $tagSha (Get-RemoteTagSha -Root $gitRoot -Remote $bareRoot -Tag v9.9.9) `
        'A conflicting tag push moved the remote tag.'
    # The conflict must be detected before -Push is even considered.
    Assert-Throws { Push-ReleaseTag `
        -Root $gitRoot `
        -Remote $bareRoot `
        -Tag v9.9.9 `
        -SourceCommit $otherSha } 'expected' 'A dry run ignored a conflicting release tag.'

    $null = New-Item -ItemType Directory -Path (Join-Path $gitRoot 'scripts'), (Join-Path $gitRoot 'source')
    $shippingVersions | Set-Content (Join-Path $gitRoot 'scripts/VERSIONS.txt')
    $packFilterPath = Join-Path $gitRoot 'source/SkiaSharpSource.Windows.slnf'
    $packFilter = @{ solution = @{ projects = @(
        '..\binding\SkiaSharp\SkiaSharp.csproj',
        '..\binding\HarfBuzzSharp\HarfBuzzSharp.csproj'
    ) } }
    $packFilter | ConvertTo-Json -Depth 4 | Set-Content $packFilterPath
    & git -C $gitRoot add scripts source
    & git -C $gitRoot commit --quiet -m 'Shipping inventory before project inclusion'
    $beforeInclusion = (git -C $gitRoot rev-parse HEAD).Trim()
    $packFilter.solution.projects += 'SkiaSharp.Views\SkiaSharp.Views.Gtk4\SkiaSharp.Views.Gtk4.csproj'
    $packFilter | ConvertTo-Json -Depth 4 | Set-Content $packFilterPath
    & git -C $gitRoot add source
    & git -C $gitRoot commit --quiet -m 'Include new shipping project'
    $afterInclusion = (git -C $gitRoot rev-parse HEAD).Trim()
    $olderExpected = @(Get-ReleaseExpectedPackages $gitRoot $beforeInclusion '4.152.0-rc.1.123.4')
    $newerExpected = @(Get-ReleaseExpectedPackages $gitRoot $afterInclusion '4.152.0-rc.1.123.4')
    Assert-Equal @('HarfBuzzSharp', 'SkiaSharp') @($olderExpected.Id) `
        'A version row absent from the source pack filter became an expected package.'
    Assert-Equal @('HarfBuzzSharp', 'SkiaSharp', 'SkiaSharp.Views.Gtk4') @($newerExpected.Id) `
        'A newly included shipping project was omitted from the expected set.'
    Assert-Equal '14.2.1.300-rc.1.123.4' ($olderExpected | Where-Object Id -eq HarfBuzzSharp).Version `
        'Filtering the exact-source shipping inventory lost the HarfBuzz version.'
} finally {
    Remove-Item $gitRoot, $bareRoot, $readerRoot -Recurse -Force -ErrorAction SilentlyContinue
}

# Loads and exercises Prepare's pure version transformation functions.
Invoke-Expression (Get-ScriptFunctionText $preparePath)
Assert-Equal '14.2.1.201' (Get-NextHarfBuzzVersion '14.2.1.200') `
    'A high HarfBuzzSharp milestone bucket did not preserve its revision range.'
Assert-Equal '14.2.1.103' (Get-NextHarfBuzzVersion '14.2.1.102') `
    'The M151 HarfBuzzSharp bucket did not advance within its reserved range.'
$baseVersions = [pscustomobject] @{ SkiaSharp = '4.151.1'; HarfBuzzSharp = '14.2.1.1' }
Assert-Equal '14.2.1.1' (Get-ReleaseHarfBuzzVersion $baseVersions '4.151.1') `
    'A label-only cut changed HarfBuzzSharp.'
Assert-Equal '14.2.1.2' (Get-ReleaseHarfBuzzVersion $baseVersions '4.151.1.1') `
    'The first hotfix did not increment HarfBuzzSharp.'
$hotfixBase = [pscustomobject] @{ SkiaSharp = '4.151.1.1'; HarfBuzzSharp = '14.2.1.2' }
Assert-Equal '14.2.1.3' (Get-ReleaseHarfBuzzVersion $hotfixBase '4.151.1.2') `
    'A sequential hotfix did not increment HarfBuzzSharp.'
Assert-Throws { Get-ReleaseHarfBuzzVersion $baseVersions '4.151.1.0' } 'must be 4\.151\.1\.1' `
    'A zero hotfix revision was accepted.'
Assert-Throws { Get-ReleaseHarfBuzzVersion $baseVersions '4.151.1.2' } 'must be 4\.151\.1\.1' `
    'A skipped hotfix revision was accepted.'
$variables = "variables:`n  SKIASHARP_VERSION: 4.151.1`n  PREVIEW_LABEL: 'stable'`n"
$updatedVariables = Set-VersionVariables $variables '4.151.1.1' 'rc.1'
Assert-True ($updatedVariables -match 'SKIASHARP_VERSION: 4\.151\.1\.1') `
    'Prepare did not update the SkiaSharp variable.'
Assert-True ($updatedVariables -match "PREVIEW_LABEL: 'rc\.1'") 'Prepare did not update the release label.'
$versionsText = "SkiaSharp nuget 4.151.1`nSkiaSharp file 4.151.1.0`nHarfBuzzSharp nuget 14.2.1.1`n"
$updatedVersions = Set-PackageVersions $versionsText '4.151.1.1' '14.2.1.2'
Assert-True ($updatedVersions -match 'SkiaSharp nuget 4\.151\.1\.1') `
    'Prepare did not update SkiaSharp packages.'
Assert-True ($updatedVersions -match 'HarfBuzzSharp nuget 14\.2\.1\.2') `
    'Prepare did not update HarfBuzzSharp packages.'

# Loads and exercises Finish's release metadata and dry-run behavior.
Invoke-Expression (Get-ScriptFunctionText $finishPath)
$publishedHistorical = [pscustomobject] @{
    tagName = $preview.Tag
    name = 'Historical title'
    isPrerelease = $true
    body = 'Historical body'
}
Assert-Equal $null (Assert-GitHubRelease $preview $publishedHistorical) `
    'A published historical release was rejected.'
$powerShellReleaseText = (Get-Content $finishPath -Raw) + (Get-Content $commonPath -Raw)
Assert-True ($powerShellReleaseText -notmatch 'SKIASHARP:(?:RELEASE-SUMMARY|GITHUB-GENERATED-NOTES)') `
    'PowerShell unexpectedly owns release-summary body markers.'
Assert-True ((Get-Content $finishPath -Raw) -match 'Update-ReleaseSupport') `
    'Finish does not invoke release-support maintenance.'
$writeRemote = $false
$script:FakeGhCalls = 0
function global:gh {
    $script:FakeGhCalls++
    throw 'Finish dry-run unexpectedly called gh.'
}
$publishPlan = @(Publish-GitHubRelease $preview '0' $null 6>&1) -join "`n"
$existingPlan = @(Publish-GitHubRelease $preview '0' $null $publishedHistorical 6>&1) -join "`n"
$followUpPlan = @(Invoke-ReleaseFollowUpWorkflows $preview 6>&1) -join "`n"
Assert-Equal 0 $script:FakeGhCalls 'Finish dry-run invoked gh.'
Assert-True ($publishPlan -match 'Create and publish') 'Finish did not plan release publication.'
Assert-True ($existingPlan -match 'is published') 'Finish did not preserve published-release idempotency.'
Assert-True ($followUpPlan -match 'release-note generation') 'Finish did not plan release-note follow-up.'
Remove-Item Function:\gh

$finishOutput = Join-Path $PSScriptRoot ".finish-output-$([guid]::NewGuid().ToString('N'))"
try {
    $env:GITHUB_OUTPUT = $finishOutput
    foreach ($publicVersion in @(
        '4.152.0-preview.1.26426.14',
        '4.152.0-rc.1.26427.1',
        '4.152.0',
        '4.152.1',
        '4.152.0.1'
    )) {
        $resolvedRelease = Get-ReleaseIdentity $publicVersion
        Set-ReleaseFinishOutput -Release $resolvedRelease -PublicVersion $publicVersion -SourceCommit ('a' * 40)
        $finishOutputs = Get-Content -LiteralPath $finishOutput | Select-Object -Last 4
        Assert-Equal @(
            "release_version=$publicVersion",
            "release_numeric=$($resolvedRelease.Numeric)",
            "release_tag=$($resolvedRelease.Tag)",
            ('source_commit=' + ('a' * 40))
        ) @($finishOutputs) "Finish did not write the resolved-release output contract for $publicVersion."
    }
} finally {
    Remove-Item Env:\GITHUB_OUTPUT -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $finishOutput -Force -ErrorAction SilentlyContinue
}

$packageCommit = 'a' * 40
$packageBranchCommit = 'b' * 40
$script:PackageAncestryExitCode = 0
function Get-ResolvedGitCommit([string] $Root, [string] $Reference, [string] $Remote = 'origin') {
    if ($Reference -match '^[0-9a-f]{40}$') {
        return $Reference
    }
    return $packageBranchCommit
}
function Invoke-Git(
    [string] $Root,
    [string[]] $Arguments,
    [switch] $AllowFailure,
    [switch] $WriteOutput
) {
    return [pscustomobject] @{
        ExitCode = $script:PackageAncestryExitCode
        Output = ''
    }
}
try {
    $stableRelease = Get-ReleaseIdentity '4.152.1'
    $verifiedPackageSource = Assert-ReleasePackageSource `
        -Root . `
        -Release $stableRelease `
        -PackageSource ([pscustomobject] @{
            Branch = 'refs/heads/release/4.152.1'
            Commit = $packageCommit
        })
    Assert-Equal 'release/4.152.1' $verifiedPackageSource.Branch `
        'Finish did not normalize the package source branch.'
    Assert-Throws {
        Assert-ReleasePackageSource `
            -Root . `
            -Release $stableRelease `
            -PackageSource ([pscustomobject] @{
                Branch = 'release/4.153.0'
                Commit = $packageCommit
            })
    } 'expected release/4\.152\.1' `
        'Finish accepted package metadata from another release branch.'
    $script:PackageAncestryExitCode = 1
    Assert-Throws {
        Assert-ReleasePackageSource `
            -Root . `
            -Release $stableRelease `
            -PackageSource ([pscustomobject] @{
                Branch = 'release/4.152.1'
                Commit = $packageCommit
            })
    } 'not reachable' `
        'Finish accepted a package commit outside the expected release branch.'
} finally {
    Remove-Item Function:\Get-ResolvedGitCommit
    Remove-Item Function:\Invoke-Git
}

$script:FakeGhCommands = [System.Collections.Generic.List[string]]::new()
function global:gh {
    $script:FakeGhCommands.Add(($args -join ' '))
    $global:LASTEXITCODE = 0
}
$writeRemote = $true
try {
    $null = Invoke-ReleaseFollowUpWorkflows $stable
} finally {
    $writeRemote = $false
    Remove-Item Function:\gh
}
Assert-True ([bool] (
    $script:FakeGhCommands |
        Where-Object { $_ -match 'auto-update-issue-template-versions\.yml.*-f mode=Push' }
)) 'Stable Finish did not dispatch the issue-template workflow in Push mode.'

$script:FakeGhCommands = [System.Collections.Generic.List[string]]::new()
$script:FakePublishedRelease = [pscustomobject] @{
    tagName = $preview.Tag
    name = $preview.Title
    isPrerelease = $true
    targetCommitish = '0'
    body = 'Generated notes'
    url = "https://github.com/dotnet/SkiaSharp/releases/tag/$($preview.Tag)"
}
function global:gh {
    $command = $args -join ' '
    $script:FakeGhCommands.Add($command)
    $global:LASTEXITCODE = 0
    if ($command -match '^release view ') {
        return $script:FakePublishedRelease | ConvertTo-Json -Compress
    }
}
$writeRemote = $true
try {
    $null = Publish-GitHubRelease `
        -Release $preview `
        -SourceCommit '0' `
        -PreviousTag 'v4.151.2' `
        -Existing $null
} finally {
    $writeRemote = $false
    Remove-Item Function:\gh
}
Assert-True ([bool] (
    $script:FakeGhCommands |
        Where-Object {
            $_ -match '^release create ' -and
            $_ -match '--generate-notes' -and
            $_ -match '--notes-start-tag v4\.151\.2'
        }
)) 'Finish did not give GitHub-generated notes the selected predecessor tag.'
Assert-True (-not [bool] (
    $script:FakeGhCommands |
        Where-Object { $_ -match '^release create .*--draft(?:\s|=|$)' }
)) 'Finish unexpectedly created a draft release.'

# Exercises additive support membership without querying the public catalogue.
function global:Invoke-RestMethod {
    throw 'Support membership unexpectedly queried the public catalogue.'
}
$supportConfig = @'
{
  "$comment": "keep this text",
  "unrelated_before": {
    "support": {
      "stable": ["do-not-change"],
      "preview": ["also-do-not-change"]
    }
  },
  "support": {
    "$comment": "keep this support text",
    "metadata": {
      "stable": ["nested-stable"],
      "preview": ["nested-preview"]
    },
    "stable": [
      "4.148",
      "4.150"
    ],
    "preview": [
      "4.151"
    ]
  },
  "history_floor": {
    "skiasharp": "3.0.0"
  },
  "unrelated": {
    "enabled": true
  }
}
'@
$previewRelease = Get-ReleaseIdentity '4.152.0-preview.1.26426.14'
$previewSupport = Get-UpdatedReleaseSupport -Text $supportConfig -Release $previewRelease
$previewDocument = $previewSupport | ConvertFrom-Json
Assert-Equal @('4.151', '4.152') @($previewDocument.support.preview) `
    'A preview release did not append its line.'
Assert-Equal @('4.148', '4.150') @($previewDocument.support.stable) `
    'A preview release changed existing stable lines.'

$rcRelease = Get-ReleaseIdentity '4.153.0-rc.1.26430.2'
$rcSupport = Get-UpdatedReleaseSupport -Text $previewSupport -Release $rcRelease
$rcDocument = $rcSupport | ConvertFrom-Json
Assert-Equal @('4.151', '4.152', '4.153') @($rcDocument.support.preview) `
    'An RC release did not append its line.'

$promotedRelease = Get-ReleaseIdentity '4.152.0'
$promotedSupport = Get-UpdatedReleaseSupport -Text $rcSupport -Release $promotedRelease
$promotedDocument = $promotedSupport | ConvertFrom-Json
Assert-Equal @('4.148', '4.150', '4.152') @($promotedDocument.support.stable) `
    'A stable promotion did not preserve more than two supported stable lines.'
Assert-Equal @('4.151', '4.153') @($promotedDocument.support.preview) `
    'A stable release removed a preview line other than its own.'
Assert-Equal $promotedSupport (Get-UpdatedReleaseSupport -Text $promotedSupport -Release $promotedRelease) `
    'A repeated stable promotion was not idempotent.'
Assert-Equal 'keep this text' $promotedDocument.'$comment' `
    'Release support changed an unrelated top-level comment.'
Assert-Equal @('do-not-change') @($promotedDocument.unrelated_before.support.stable) `
    'Release support changed a nested support object.'
Assert-Equal @('also-do-not-change') @($promotedDocument.unrelated_before.support.preview) `
    'Release support changed a nested preview tier.'
Assert-Equal 'keep this support text' $promotedDocument.support.'$comment' `
    'Release support changed the support comment.'
Assert-Equal @('nested-stable') @($promotedDocument.support.metadata.stable) `
    'Release support changed a nested property within the top-level support object.'
Assert-Equal @('nested-preview') @($promotedDocument.support.metadata.preview) `
    'Release support changed nested preview metadata.'
Assert-Equal '3.0.0' $promotedDocument.history_floor.skiasharp `
    'Release support changed history-floor configuration.'
Assert-Equal $true $promotedDocument.unrelated.enabled `
    'Release support changed unrelated configuration.'

$patchSupport = Get-UpdatedReleaseSupport -Text $promotedSupport -Release (Get-ReleaseIdentity '4.150.1.1')
Assert-Equal $promotedSupport $patchSupport `
    'Finishing an older stable patch displaced a newer stable line.'
$olderSupport = Get-UpdatedReleaseSupport -Text $promotedSupport -Release (Get-ReleaseIdentity '4.149.0')
$olderDocument = $olderSupport | ConvertFrom-Json
Assert-Equal @('4.148', '4.150', '4.152', '4.149') @($olderDocument.support.stable) `
    'Adding an older shipment removed or reordered supported stable lines.'
Assert-Equal @('4.151', '4.153') @($olderDocument.support.preview) `
    'Adding an older stable shipment changed unrelated preview lines.'
Assert-Equal $olderSupport (Get-UpdatedReleaseSupport -Text $olderSupport -Release (Get-ReleaseIdentity '4.149.1')) `
    'A patch added a duplicate supported line.'
$inlineConfig = @'
{
  "support": {
    "stable": [ "4.150" ],
    "preview": []
  }
}
'@
$inlinePreview = Get-UpdatedReleaseSupport -Text $inlineConfig -Release $previewRelease
$inlinePreviewDocument = $inlinePreview | ConvertFrom-Json
Assert-Equal @('4.150') @($inlinePreviewDocument.support.stable) `
    'A preview release changed the unchanged stable tier.'
$emptyPromotionConfig = @'
{
  "support": {
    "stable": [],
    "preview": ["4.152"]
  }
}
'@
$emptyPromotion = Get-UpdatedReleaseSupport -Text $emptyPromotionConfig -Release $promotedRelease
$emptyPromotionDocument = $emptyPromotion | ConvertFrom-Json
Assert-Equal @('4.152') @($emptyPromotionDocument.support.stable) `
    'Promotion from an empty stable tier failed.'
Assert-Equal @() @($emptyPromotionDocument.support.preview) `
    'Promotion did not empty the sole preview tier.'
Assert-Equal $emptyPromotion (Get-UpdatedReleaseSupport -Text $emptyPromotion -Release $promotedRelease) `
    'Rerunning after promotion from the sole preview tier failed.'
Remove-Item Function:\Invoke-RestMethod

# Exercises issue-template release parsing, selection, and text surgery.
Invoke-Expression (Get-ScriptFunctionText $bugTemplatePath)
$nightlyOption = 'Nightly / CI build'
$otherOption = 'Other (Please indicate in the description)'
$hotfix = ConvertTo-IssueTemplateVersion 'v4.151.1.1'
Assert-Equal '4.151.1.1' $hotfix.Display 'A stable hotfix lost its fourth version part.'
$exactRc = ConvertTo-IssueTemplateVersion 'v4.152.0-rc.1.26426.14'
Assert-Equal '4.152.0-rc.1' $exactRc.Display 'A two-part build revision was not removed from display.'

$script:FakeGhCalls = 0
function global:gh {
    $script:FakeGhCalls++
    $global:LASTEXITCODE = 0
    @'
[
  {"tagName":"v4.152.0-preview.1.1","isDraft":false},
  {"tagName":"v4.152.0-preview.1.26426.14","isDraft":false},
  {"tagName":"v4.151.1","isDraft":false},
  {"tagName":"v4.151.0","isDraft":false},
  {"tagName":"v3.119.4","isDraft":false},
  {"tagName":"v4.153.0-preview.1.1","isDraft":true},
  {"tagName":"not-a-version","isDraft":false}
]
'@
}
$publishedVersions = @(Get-PublishedReleaseVersions 'dotnet/SkiaSharp')
Remove-Item Function:\gh
Assert-Equal 4 $publishedVersions.Count 'Published release filtering or de-duplication was incorrect.'
Assert-Equal 'v4.152.0-preview.1.26426.14' `
    ($publishedVersions | Where-Object Display -eq '4.152.0-preview.1').Tag `
    'The greatest exact prerelease build was not retained.'
$issueOptions = New-IssueTemplateOptions -Versions $publishedVersions -Major 4
Assert-Equal @(
    'Nightly / CI build',
    '4.152.0-preview.1 (Pre-release)',
    '4.151.1 (Current)',
    '4.151.0 (Previous)',
    '3.x (Obsolete)',
    'Other (Please indicate in the description)'
) $issueOptions.Version 'The primary version options were incorrect.'
Assert-Equal 2 $issueOptions.VersionDefault 'The primary current-version default was incorrect.'

$template = @'
name: Bug
body:
  - type: dropdown
    id: version
    attributes:
      options:
        - old
      default: 0
  - type: dropdown
    id: goodversion
    attributes:
      options:
        - old
      default: 0
  - type: input
    id: untouched
'@
$rendered = Get-UpdatedIssueTemplate -Text $template -Options $issueOptions
Assert-True ($rendered -match 'id: untouched') 'Issue-template rendering changed an unrelated block.'
Assert-True ($rendered -match 'default: 2') 'Issue-template rendering did not update the primary default.'
Assert-Equal $rendered (Get-UpdatedIssueTemplate -Text $rendered -Options $issueOptions) `
    'Issue-template rendering was not idempotent.'
$crlfTemplate = $template.Replace("`n", "`r`n")
$crlfRendered = Get-UpdatedIssueTemplate -Text $crlfTemplate -Options $issueOptions
Assert-True (!$crlfRendered.Replace("`r`n", '').Contains("`n")) `
    'Issue-template rendering changed CRLF line endings.'
Assert-Throws {
    Set-IssueTemplateDropdown -Text $template -DropdownId missing -Options @('one') -Default 0
} 'Could not find dropdown id' 'A missing dropdown did not fail.'

$automationRoot = Join-Path $PSScriptRoot ".automation-git-$([guid]::NewGuid().ToString('N'))"
$automationBare = "$automationRoot.git"
try {
    $null = New-Item -ItemType Directory -Path $automationRoot
    & git -C $automationRoot init --quiet
    & git -C $automationRoot config user.name 'Publishing Tests'
    & git -C $automationRoot config user.email 'publishing@example.invalid'
    'old' | Set-Content (Join-Path $automationRoot 'template.yml')
    & git -C $automationRoot add template.yml
    & git -C $automationRoot commit --quiet -m 'Main'
    & git -C $automationRoot branch -M main
    & git init --quiet --bare $automationBare
    & git -C $automationRoot remote add origin $automationBare
    & git -C $automationRoot push --quiet origin main
    $mainSha = (git -C $automationRoot rev-parse HEAD).Trim()

    function global:gh {
        $global:LASTEXITCODE = 0
        '[]'
    }
    try {
        Publish-AutomationFilePullRequest `
            -Root $automationRoot `
            -Repository 'dotnet/SkiaSharp' `
            -Branch automation/apply `
            -BaseBranch main `
            -Files ([ordered] @{ 'template.yml' = "applied`n" }) `
            -CommitMessage 'Apply test' `
            -Title 'Apply test' `
            -Body 'Apply test' `
            -Description test `
            -Mode Apply
    } finally {
        Remove-Item Function:\gh
    }
    Assert-Equal "applied`n" ([IO.File]::ReadAllText((Join-Path $automationRoot 'template.yml'))) `
        'Automation Apply did not write the desired local content.'
    Assert-Equal 'automation/apply' ((git -C $automationRoot branch --show-current).Trim()) `
        'Automation Apply did not create the local automation branch.'
    Assert-Equal '' ((git -C $automationRoot status --porcelain) -join '') `
        'Automation Apply did not commit the local update.'
    & git -C $automationRoot switch --quiet main

    & git -C $automationRoot switch --quiet -c automation/update
    [IO.File]::WriteAllText(
        (Join-Path $automationRoot 'template.yml'),
        "new`n",
        [Text.UTF8Encoding]::new($false))
    & git -C $automationRoot add template.yml
    & git -C $automationRoot commit --quiet -m 'Update'
    & git -C $automationRoot push --quiet origin HEAD:refs/heads/automation/update
    $remoteSha = (git -C $automationRoot rev-parse HEAD).Trim()
    & git -C $automationRoot switch --quiet main

    Assert-True (Test-AutomationFileBranch `
        -Root $automationRoot `
        -RemoteSha $remoteSha `
        -BaseSha $mainSha `
        -Files ([ordered] @{ 'template.yml' = "new`n" })) `
        'An identical automation branch was not reusable.'
    Assert-True (!(Test-AutomationFileBranch `
        -Root $automationRoot `
        -RemoteSha $remoteSha `
        -BaseSha $mainSha `
        -Files ([ordered] @{ 'template.yml' = "different`n" }))) `
        'A different automation branch was incorrectly reusable.'
} finally {
    Remove-Item $automationRoot, $automationBare -Recurse -Force -ErrorAction SilentlyContinue
}

# Exercises the focused release-line audit without contacting GitHub or NuGet.
$auditPath = Join-Path $publishingRoot 'audit-release-state.ps1'
$auditCommand = Get-Command $auditPath
$auditParameters = @($auditCommand.Parameters.Keys | Where-Object {
    $_ -notin @('Verbose', 'Debug', 'ErrorAction', 'WarningAction', 'InformationAction',
        'ProgressAction', 'ErrorVariable', 'WarningVariable', 'InformationVariable',
        'OutVariable', 'OutBuffer', 'PipelineVariable')
})
Assert-Equal @('Check', 'IncludeUnsupported', 'Json', 'Version') @($auditParameters | Sort-Object) `
    'The release-line audit must expose Version, Check, IncludeUnsupported, and Json.'
Assert-Equal 'System.String' $auditCommand.Parameters['Version'].ParameterType.FullName `
    'The release-line audit Version parameter must be a string.'
$auditScript = Get-Content $auditPath -Raw
Assert-True ($auditScript.Contains('Format-Table -AutoSize -Wrap') -and
    $auditScript.Contains('$PSStyle.Bold') -and
    $auditScript.Contains('Get-GitHubOpenPullRequests')) `
    'The release-line audit must use PowerShell table formatting and host-aware emphasis.'
Assert-True ($auditScript -match
    'Write-Error "Release-state audit unavailable:.*-ErrorAction Continue') `
    'The release-line audit failure path must preserve unavailable exit code 2.'
Assert-True ($auditScript -match
    '(?ms)if \(\$maintenance\).*?Get-LegacyTransitionSyncSelection.*?' +
    'Get-LegacyTransitionIncomingPullRequest.*?Select-IncomingReleasePullRequest') `
    'The release-line audit does not inspect pre-transition sync PRs after a servicing branch is cut.'
$auditFunctions = Get-ScriptFunctionText $auditPath
Invoke-Expression $auditFunctions
Assert-Equal @('4.152') @(Expand-ReleaseAuditVersions '4.152') 'An exact line selector changed.'
Assert-Equal @('4.150', '4.151', '4.152') @(Expand-ReleaseAuditVersions '4.150-4.152') `
    'An inclusive milestone range was not expanded.'
Assert-Equal @('4.150', '4.151', '4.152') @(Expand-ReleaseAuditVersions '4.150..4.152') `
    'The dotted range form was not expanded.'
Assert-Throws { Expand-ReleaseAuditVersions '4.152-4.150' } 'ascending' 'A descending range was accepted.'
Assert-Throws { Expand-ReleaseAuditVersions '3.119-4.150' } 'one major' 'A cross-major range was accepted.'
Assert-Equal @('4.155', '4.156', '4.157') @(Expand-ReleaseAuditVersions '4.155+' -LastLine '4.157') `
    'An open-ended selector did not run through the newest main line.'
Assert-Equal @('4.15', '4.150', '4.151') @(Expand-ReleaseAuditVersions '4.15*' -LastLine '4.151') `
    'A minor-prefix selector did not match through the newest main line.'
Assert-Throws { Expand-ReleaseAuditVersions '4.155+' } 'current main line' `
    'An open-ended selector was expanded without the main line.'
Assert-Throws { Expand-ReleaseAuditVersions '4.162+' -LastLine '4.161' } 'selects no line' `
    'An open-ended selector beyond main was accepted.'
$auditSelection = Select-ReleaseAuditSupportedLines `
    -Lines @('4.155', '4.156', '4.157', '4.160', '4.161') `
    -SupportedLines @('4.156', '4.158') `
    -AlwaysKeep @('4.160', '4.161')
Assert-Equal @('4.156', '4.160', '4.161') $auditSelection.Audit `
    'Supported, current main, or pending lines were not audited.'
Assert-Equal @('4.155', '4.157') $auditSelection.Skipped 'Unsupported lines were not reported as skipped.'
$auditSelection = Select-ReleaseAuditSupportedLines -Lines @('2.88', '3.119', '4.150') -SupportedLines @()
Assert-Equal @('3.119', '4.150') $auditSelection.Audit 'An empty support block did not keep every 3.x+ line.'
Assert-Equal @('2.88') $auditSelection.Skipped 'An empty support block kept an obsolete line.'
$supportRoot = Join-Path ([IO.Path]::GetTempPath()) "audit-support-$([guid]::NewGuid())"
New-Item -ItemType Directory -Path (Join-Path $supportRoot 'scripts/infra/docs') -Force | Out-Null
try {
    Set-Content -LiteralPath (Join-Path $supportRoot 'scripts/infra/docs/versions.json') `
        -Value '{"support":{"stable":["4.156","4.158"],"preview":"4.160"}}'
    Assert-Equal @('4.156', '4.158', '4.160') @(Get-ReleaseAuditSupportedLines $supportRoot) `
        'Stable and preview support lines were not read from versions.json.'
    Set-Content -LiteralPath (Join-Path $supportRoot 'scripts/infra/docs/versions.json') -Value '{}'
    Assert-Equal @() @(Get-ReleaseAuditSupportedLines $supportRoot) 'An absent support block was not empty.'
} finally {
    Remove-Item -LiteralPath $supportRoot -Recurse -Force
}
Assert-Equal @('Upstream') @(Get-ReleaseAuditSections 'Upstream') 'Upstream requested unrelated sections.'
Assert-Equal @('Release') @(Get-ReleaseAuditSections 'NuGet') 'NuGet requested branch readiness or upstream.'
Assert-Equal @('Release') @(Get-ReleaseAuditSections 'Finish') 'Finish requested unrelated sections.'
Assert-Equal @('Release', 'Readiness', 'Upstream') @(Get-ReleaseAuditSections 'Prepare') `
    'Prepare omitted a prerequisite release gate.'
Assert-True ((Format-ReleasePackageBuild $rerunBuild) -match
    '#100 succeeded / BAR 331115.*newer #105 canceled') `
    'The human-readable audit hid the newer canceled rerun.'
Assert-True ((Format-ReleasePackageBuild $partialBuild) -match
    '#104 partially succeeded - review required / BAR 331117.*newer #105 canceled') `
    'The human-readable audit hid the partial BAR or canceled rerun.'
Assert-Equal 'review-build' (New-ReleasePackageBuildAction -Build $partialBuild `
    -Purpose $buildBranch).Kind `
    'A partial BAR did not require review before publication.'
Assert-Equal 'fix-build' (New-ReleasePackageBuildAction -Build $partialWithoutBar `
    -Purpose $buildBranch).Kind `
    'A partial build without a BAR was offered for review instead of a fix.'

function New-AuditBranch([string] $Identity, [string] $Sha) {
    return [pscustomobject] @{
        Name = "release/$Identity"
        Sha = $Sha
        Identity = ConvertTo-ReleaseMilestone $Identity
    }
}

function New-AuditPackage([string] $Version, [string] $Branch, [string] $Commit) {
    return [pscustomobject] @{
        Version = $Version; Branch = $Branch; Commit = $Commit
        Publication = [pscustomobject] @{ State = 'complete'; Available = $true }
    }
}

function New-AuditRelease([string] $Tag, [string] $Commit, [bool] $Prerelease = $false) {
    return [pscustomobject] @{
        tagName = $Tag
        targetCommitish = $Commit
        isPrerelease = $Prerelease
    }
}

function New-AuditPackageBuild(
    [string] $Branch,
    [string] $Commit,
    [string] $State,
    [bool] $Ready,
    [int] $BuildId = 200,
    [int] $BarId = 331115,
    [bool] $Available = $true
) {
    return [pscustomobject] @{
        Available = $Available
        Branch = $Branch
        Commit = $Commit
        State = $State
        Ready = $Ready
        BuildId = if ($BuildId) { $BuildId } else { $null }
        BuildNumber = 'test'
        Status = if ($State -eq 'running') { 'inProgress' } else { 'completed' }
        Result = if ($State -eq 'green') { 'succeeded' } elseif ($State -eq 'failed') { 'failed' } else { '' }
        QueueTime = $null
        FinishTime = $null
        BarId = if ($BarId) { $BarId } else { $null }
        NewerBuilds = @()
        Url = if ($BuildId) { "https://dev.azure.com/dnceng/internal/_build/results?buildId=$BuildId" } else { '' }
        Message = if ($Available) { "Build state is $State." } else { 'Azure DevOps unavailable.' }
    }
}

function New-AuditPullRequest(
    [int] $Number,
    [string] $Head,
    [string] $HeadSha,
    [string] $Base,
    [string] $BaseSha,
    [bool] $Draft = $false
) {
    return [pscustomobject] @{
        number = $Number
        title = 'Sync more Skia changes'
        headRefName = $Head
        headRefOid = $HeadSha
        baseRefName = $Base
        baseRefOid = $BaseSha
        isDraft = $Draft
        mergeStateStatus = if ($Draft) { 'BEHIND' } else { 'BLOCKED' }
        url = "https://github.com/dotnet/SkiaSharp/pull/$Number"
    }
}

function New-AuditDelta([string] $Text, [int] $Queued = 0) {
    return [pscustomobject] @{
        Text = $Text
        Queued = if ($Queued) {
            @(1..$Queued | ForEach-Object { [pscustomobject] @{ Sha = "$_"; Subject = 'Change' } })
        } else {
            @()
        }
    }
}

$sha0 = '0' * 40
$sha1 = '1' * 40
$sha2 = '2' * 40
$script:AuditDeltaSubjects = @(
    [pscustomobject] @{ Sha = $sha0; Subject = 'Bump to the next version (4.152.1)' }
)
function global:Invoke-Git {
    param([string] $Root, [string[]] $Arguments)
    if ($Arguments[0] -eq 'log') {
        $lines = $script:AuditDeltaSubjects | ForEach-Object {
            "$($_.Sha)$([char] 0x1f)$($_.Subject)"
        }
        return [pscustomobject] @{ Output = $lines -join "`n" }
    }
    if ($Arguments[0] -eq 'diff-tree') {
        return [pscustomobject] @{
            Output = "scripts/VERSIONS.txt`nscripts/azure-templates-variables.yml"
        }
    }
    throw "Unexpected audit test git invocation: $($Arguments -join ' ')"
}
try {
    $delta = Get-MaintenanceDelta -Root . -MaintenanceSha $sha2 -ReleaseSha $sha0
    Assert-Equal 'version bump only' $delta.Text 'The automatic version bump was not ignored.'
    $script:AuditDeltaSubjects += [pscustomobject] @{ Sha = $sha1; Subject = 'Fix release branch' }
    $delta = Get-MaintenanceDelta -Root . -MaintenanceSha $sha2 -ReleaseSha $sha0
    Assert-Equal '1 queued release commit' $delta.Text 'A real maintenance commit was not retained.'
} finally {
    Remove-Item Function:\Invoke-Git
}
function Get-GitFileText([string] $Root, [string] $Commit, [string] $Path) {
    return "SkiaSharp nuget 4.154.0`nlibSkiaSharp milestone 154`n"
}
try {
    $releaseInfo = Get-SkiaSharpReleaseInfoAtCommit -Root . -Commit $sha2
    Assert-Equal '4.154.0' $releaseInfo.Version 'The SkiaSharp version was not read from VERSIONS.txt.'
    Assert-Equal 154 $releaseInfo.SkiaMilestone 'The Skia milestone was not read from VERSIONS.txt.'
} finally {
    Remove-Item Function:\Get-GitFileText
}
$maintenance = [pscustomobject] @{
    Branch = 'release/4.152.x'
    Sha = $sha2
    Version = '4.152.1'
    SkiaMilestone = 152
}
$mainMaintenance = [pscustomobject] @{
    Branch = 'main'
    Sha = $sha2
    Version = '4.154.0'
    SkiaMilestone = 154
}
$stable = New-AuditBranch '4.152.0' $sha0
$stablePackage = New-AuditPackage '4.152.0' $stable.Name $sha0
$stableTag = 'v4.152.0'
$stableRelease = New-AuditRelease $stableTag $sha0
Assert-Equal 'skia-sync/release-4.152.x' (Get-ExpectedSyncBranch $maintenance) `
    'The servicing-line sync branch name was not derived.'
Assert-Equal 'skia-sync/m154' (Get-ExpectedSyncBranch $mainMaintenance) `
    'The current-line milestone sync branch name was not derived.'
$transitionMaintenance = [pscustomobject] @{
    Branch = 'release/4.154.x'
    Sha = $sha2
    Version = '4.154.0'
    SkiaMilestone = 154
}
$script:LegacySyncQueries = [Collections.Generic.List[string]]::new()
function Get-GitHubOpenPullRequests(
    [string] $Repository,
    [string] $Head,
    [string] $Base
) {
    $script:LegacySyncQueries.Add("$Repository|$Head|$Base")
    if ($Repository -eq 'dotnet/SkiaSharp' -and $Head -eq 'skia-sync/m154' -and $Base -eq 'main') {
        return @(
            New-AuditPullRequest 5141 $Head $sha1 main $sha0 $true
        )
    }
    if ($Repository -eq 'dotnet/skia' -and $Head -eq 'skia-sync/m154' -and $Base -eq 'skiasharp') {
        return @(
            New-AuditPullRequest 371 $Head $sha2 skiasharp $sha0 $true
        )
    }
    return @()
}
try {
    $legacySelection = Get-LegacyTransitionSyncSelection -Maintenance $transitionMaintenance
} finally {
    Remove-Item Function:\Get-GitHubOpenPullRequests
}
Assert-Equal 'skia-sync/m154' $legacySelection.Topology.SyncBranch `
    'The pre-transition main-line sync branch was not discovered.'
Assert-Equal @(5141) @($legacySelection.ParentPullRequests.number) `
    'The pre-transition SkiaSharp PR was not discovered.'
Assert-Equal @(371) @($legacySelection.NativePullRequests.number) `
    'The pre-transition dotnet/skia PR was not discovered.'
Assert-True (
    $script:LegacySyncQueries -contains 'dotnet/SkiaSharp|skia-sync/m154|main' -and
    $script:LegacySyncQueries -contains 'dotnet/skia|skia-sync/m154|skiasharp'
) 'The pre-transition audit did not query both old main-line PR bases.'
$legacyIncoming = Get-LegacyTransitionIncomingPullRequest `
    -Maintenance $transitionMaintenance `
    -Selection $legacySelection `
    -SyncBranchSha $sha1 `
    -SkiaSyncBranchSha $sha2 `
    -ParentSkiaSha $sha0 `
    -ParentSyncSkiaSha $sha2
Assert-Equal 'inconsistent' $legacyIncoming.State `
    'A pre-transition sync pair targeting main-line bases was not reported as inconsistent.'
Assert-Equal $true $legacyIncoming.BlocksRelease `
    'A pre-transition sync pair did not block a servicing release cut.'
Assert-True (
    $legacyIncoming.Message -match 'SkiaSharp PR #5141 targets main' -and
    $legacyIncoming.Message -match 'dotnet/skia PR #371 targets skiasharp' -and
    $legacyIncoming.Message -match 'Retarget.*release/4\.154\.x'
) 'The pre-transition sync warning did not explain the required retarget or close action.'
$expectedDraft = [pscustomobject] @{
    Number = 6000
    State = 'draft'
    BlocksRelease = $false
}
$selectedIncoming = Select-IncomingReleasePullRequest `
    -Expected $expectedDraft `
    -Legacy $legacyIncoming
Assert-Equal 5141 $selectedIncoming.Number `
    'A normal draft servicing PR suppressed an inconsistent pre-transition sync pair.'
$retargetedLegacy = [pscustomobject] @{
    Number = 5141
    State = 'draft'
    BlocksRelease = $false
}
$selectedIncoming = Select-IncomingReleasePullRequest `
    -Expected $expectedDraft `
    -Legacy $retargetedLegacy
Assert-Equal 6000 $selectedIncoming.Number `
    'A fully retargeted legacy branch unexpectedly replaced the normal servicing PR.'
$servicingSyncTopology = Get-SkiaSyncTopology -Maintenance $maintenance
Assert-Equal 'chrome/m152' $servicingSyncTopology.UpstreamRef `
    'The servicing line did not derive its Chrome milestone branch.'
Assert-Equal 'release/4.152.x' $servicingSyncTopology.SkiaBaseBranch `
    'The servicing line did not use the matching dotnet/skia release branch.'
$mainSyncTopology = Get-SkiaSyncTopology -Maintenance $mainMaintenance
Assert-Equal 'chrome/m154' $mainSyncTopology.UpstreamRef `
    'The current line did not derive its Chrome milestone branch.'
Assert-Equal 'skiasharp' $mainSyncTopology.SkiaBaseBranch `
    'The current line did not use the dotnet/skia integration branch.'
$pendingMilestone = Get-PendingMainMilestone `
    -Line '4.155' `
    -MainSha $mainMaintenance.Sha `
    -MainReleaseInfo ([pscustomobject] @{
        Version = $mainMaintenance.Version
        SkiaMilestone = $mainMaintenance.SkiaMilestone
    })
Assert-Equal 155 $pendingMilestone.Milestone `
    'The next Skia milestone was not recognized as a pending main line.'
Assert-Equal $null (Get-PendingMainMilestone `
    -Line '4.156' `
    -MainSha $mainMaintenance.Sha `
    -MainReleaseInfo ([pscustomobject] @{
        Version = $mainMaintenance.Version
        SkiaMilestone = $mainMaintenance.SkiaMilestone
    })) `
    'A line beyond the next Skia milestone was treated as pending.'
Assert-Equal $null (Get-PendingMainMilestone `
    -Line '4.155' `
    -MainSha $mainMaintenance.Sha `
    -MainReleaseInfo ([pscustomobject] @{
        Version = '4.153.0'
        SkiaMilestone = 154
    })) `
    'A mismatched main release line and Skia milestone produced a pending line.'
$pendingSyncTopology = Get-SkiaSyncTopology `
    -Maintenance $mainMaintenance `
    -TargetMilestone $pendingMilestone.Milestone
Assert-Equal 'chrome/m155' $pendingSyncTopology.UpstreamRef `
    'The pending line did not derive its future Chrome milestone branch.'
Assert-Equal 'skia-sync/m155' $pendingSyncTopology.SyncBranch `
    'The pending line did not derive its future milestone sync branch.'

$upstreamSha = 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
$skiaBaseSha = 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'
$skiaSyncSha = 'cccccccccccccccccccccccccccccccccccccccc'
$parentSkiaSha = 'dddddddddddddddddddddddddddddddddddddddd'
$script:AuditSkiaBranches = @{}
$script:AuditSkiaBranches[$maintenance.Branch] = $skiaBaseSha
$script:AuditBehindBy = 1
$script:AuditCompareHead = ''
function Get-RemoteBranchSha(
    [string] $Root,
    [string] $Remote,
    [string] $Branch
) {
    return $upstreamSha
}
function Get-RemoteBranchShas(
    [string] $Root,
    [string] $Remote,
    [string[]] $Branches
) {
    return $script:AuditSkiaBranches
}
function Get-GitHubComparison([string] $Repository, [string] $Base, [string] $Head) {
    $script:AuditCompareHead = $Head
    return [pscustomobject] @{ behind_by = $script:AuditBehindBy }
}
function Get-GitTreeEntrySha([string] $Root, [string] $Commit, [string] $Path) {
    return $parentSkiaSha
}
try {
    $upstreamChanges = Get-SkiaUpstreamStatus -Root . -Maintenance $maintenance
    Assert-Equal 1 $upstreamChanges.BehindBy `
        'New Chrome milestone commits were not reported.'
    Assert-Equal $maintenance.Branch $script:AuditCompareHead `
        'The upstream check did not fall back to the dotnet/skia base branch.'
    Assert-Equal $true $upstreamChanges.BlocksRelease `
        'New upstream commits did not block a release cut.'

    $script:AuditSkiaBranches = @{}
    $script:AuditSkiaBranches[$maintenance.Branch] = $skiaBaseSha
    $script:AuditSkiaBranches[$servicingSyncTopology.SyncBranch] = $skiaSyncSha
    $script:AuditBehindBy = 0
    $upstreamCurrent = Get-SkiaUpstreamStatus -Root . -Maintenance $maintenance
    Assert-Equal $servicingSyncTopology.SyncBranch $script:AuditCompareHead `
        'The existing dotnet/skia sync branch was not preferred for comparison.'
    Assert-Equal 'current' $upstreamCurrent.State `
        'An up-to-date sync branch was reported as having upstream work.'
} finally {
    Remove-Item Function:\Get-RemoteBranchSha
    Remove-Item Function:\Get-RemoteBranchShas
    Remove-Item Function:\Get-GitHubComparison
    Remove-Item Function:\Get-GitTreeEntrySha
}
$openSyncPullRequest = Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha $sha1 `
    -PullRequests @(
        New-AuditPullRequest 5062 'skia-sync/release-4.152.x' $sha1 $maintenance.Branch $maintenance.Sha
    ) `
    -Topology $servicingSyncTopology `
    -SkiaSyncBranchSha $skiaSyncSha `
    -ParentSyncSkiaSha $skiaSyncSha
Assert-Equal 'open' $openSyncPullRequest.State 'A ready incoming maintenance PR was not detected.'
Assert-Equal $true $openSyncPullRequest.BlocksRelease `
    'A ready incoming maintenance PR did not block a new release cut.'
$staleParentSyncPullRequest = Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha $sha1 `
    -PullRequests @(
        New-AuditPullRequest 5062 'skia-sync/release-4.152.x' $sha1 $maintenance.Branch $maintenance.Sha
    ) `
    -Topology $servicingSyncTopology `
    -SkiaSyncBranchSha $skiaSyncSha `
    -ParentSyncSkiaSha $parentSkiaSha
Assert-Equal 'inconsistent' $staleParentSyncPullRequest.State `
    'A parent sync PR with a stale dotnet/skia gitlink was reported as ready.'
Assert-True ($staleParentSyncPullRequest.Message -match 'expected') `
    'A stale parent sync PR did not explain the expected native commit.'
$mainSyncPullRequest = Get-IncomingReleasePullRequest `
    -Maintenance $mainMaintenance `
    -SyncBranchSha $sha1 `
    -PullRequests @(
        New-AuditPullRequest 5054 'skia-sync/m154' $sha1 'main' $sha0
    )
Assert-Equal 'skia-sync/m154' $mainSyncPullRequest.HeadBranch `
    'The current line inspected the upstream-tip sync branch instead of the milestone branch.'
Assert-Equal $true $mainSyncPullRequest.BlocksRelease `
    'A ready current-line milestone PR did not block a new release cut.'
$draftSyncPullRequest = Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha $sha1 `
    -PullRequests @(
        New-AuditPullRequest 5063 'skia-sync/release-4.152.x' $sha1 $maintenance.Branch $sha0 $true
    )
Assert-Equal 'draft' $draftSyncPullRequest.State 'A draft incoming sync PR was not identified.'
Assert-Equal $false $draftSyncPullRequest.BlocksRelease `
    'A draft incoming sync PR incorrectly blocked a release cut.'
$pendingSyncPullRequest = Get-IncomingReleasePullRequest `
    -Maintenance $mainMaintenance `
    -SyncBranchSha $sha1 `
    -PullRequests @(
        New-AuditPullRequest 5081 'skia-sync/m155' $sha1 'main' $sha0 $true
    ) `
    -Topology $pendingSyncTopology
Assert-Equal 'draft' $pendingSyncPullRequest.State `
    'The pending milestone pull request was not identified.'
$pendingUpstreamCurrent = [pscustomobject] @{
    Milestone = 155
    UpstreamRef = 'chrome/m155'
    UpstreamSha = $upstreamSha
    ParentBaseBranch = 'main'
    ParentSkiaSha = $parentSkiaSha
    SkiaBaseBranch = 'skiasharp'
    SkiaBaseSha = $skiaBaseSha
    SyncBranch = 'skia-sync/m155'
    SyncBranchSha = $skiaSyncSha
    CompareRef = 'skia-sync/m155'
    CompareSha = $skiaSyncSha
    BehindBy = 0
    HasChanges = $false
    State = 'current'
    BlocksRelease = $false
    Message = ''
}
$pendingState = Get-ReleaseAuditState `
    -Line '4.155' `
    -Maintenance $null `
    -Branches @() `
    -Packages @() `
    -TagShas @{} `
    -GitHubReleases @{} `
    -Delta (New-AuditDelta 'none') `
    -IncomingPullRequest $pendingSyncPullRequest `
    -UpstreamSync $pendingUpstreamCurrent `
    -PendingMilestone $pendingMilestone
Assert-True (@($pendingState.Actions.Kind) -contains 'review-sync') `
    'A draft next-milestone PR did not produce a completion action.'
Assert-True (@($pendingState.Actions.Kind) -notcontains 'start') `
    'The pending milestone incorrectly started a release before main advanced.'
$orphanedSyncBranch = Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha $sha1 `
    -PullRequests @()
Assert-Equal 'inconsistent' $orphanedSyncBranch.State `
    'A sync branch without an open pull request was not reported.'
Assert-Equal $null (Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha '' `
    -PullRequests $null) `
    'An absent sync branch and empty pull request query produced a phantom incoming PR.'
$incompleteNativeSync = Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha '' `
    -PullRequests $null `
    -Topology $servicingSyncTopology `
    -SkiaSyncBranchSha $skiaSyncSha `
    -ParentSkiaSha $parentSkiaSha
Assert-Equal 'inconsistent' $incompleteNativeSync.State `
    'A native-only sync was not reported as incomplete.'
Assert-Equal $true $incompleteNativeSync.BlocksRelease `
    'A native-only sync did not block a release cut.'
Assert-Equal $null (Get-IncomingReleasePullRequest `
    -Maintenance $maintenance `
    -SyncBranchSha '' `
    -PullRequests $null `
    -Topology $servicingSyncTopology `
    -SkiaSyncBranchSha $skiaSyncSha `
    -ParentSkiaSha $skiaSyncSha) `
    'A sync already integrated by the parent base was reported as incomplete.'

$bumpOnly = New-AuditDelta 'version bump only'
$state = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } -Delta $bumpOnly
Assert-Equal 0 $state.Actions.Count 'A maintenance-only version bump unexpectedly started a release.'
Assert-Equal 'version bump only' $state.MaintenanceDelta.Text 'The bump-only maintenance state was lost.'
Assert-Equal $sha0 $state.Releases[0].SourceCommit 'NuGet source provenance was omitted from the audit state.'

$realChanges = New-AuditDelta '2 queued release commits' 2
foreach ($publication in @($partialPublication, $anchorlessPublication, $unavailablePublication)) {
    $incompletePackage = New-AuditPackage '4.152.0' $stable.Name $sha0
    $incompletePackage.Publication = $publication
    $incompleteState = Get-ReleaseAuditState `
        -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($incompletePackage) `
        -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } -Delta $realChanges
    Assert-True ($incompleteState.Actions.Kind -notcontains 'finish' -and
        $incompleteState.Actions.Kind -notcontains 'start' -and
        $incompleteState.Actions.Kind -notcontains 'publish') `
        "$($publication.State) publication offered Finish, a new cut, or a fresh publication."
    Assert-True (@($incompleteState.Actions.Kind | Where-Object {
        $_ -in @('complete-publication', 'publication-unavailable')
    }).Count -gt 0) 'Incomplete publication did not direct completing/checking the existing shipment.'
    $incompleteReport = (Write-ReleaseAuditReport $incompleteState) -join "`n"
    Assert-True ($incompleteReport -match $publication.State -and $incompleteReport -match 'SkiaSharp') `
        'The human-readable report hid incomplete publication.'
}

$discoveryBranch = New-AuditBranch '4.152.0-rc.1' $sha0
$discoveryRegistry = @{}
foreach ($package in $expectedShipping) {
    $discoveryRegistry[$package.Id.ToLowerInvariant()] = @()
}
$discoveryRegistry['skiasharp.nativeassets.linux'] = @('4.152.0-rc.1.123.4')
$discoveryRegistry['harfbuzzsharp'] = @('14.2.1.300-rc.1.123.4')
function global:Invoke-RestMethod {
    param($Uri, $TimeoutSec)
    $id = ([uri] $Uri).Segments[-2].TrimEnd('/')
    return [pscustomobject] @{ versions = @($discoveryRegistry[$id]) }
}
try {
    & {
        function Get-ReleaseExpectedPackages {
            param($Root, $Commit, $PublicVersion)
            ConvertFrom-ReleasePackageVersions $shippingVersions $PublicVersion
        }
        function Get-ResolvedGitCommit { param($Root, $Reference) return $Reference }
        function Get-NuGetPackageSource {
            param($PackageId, $PackageVersion)
            [pscustomobject] @{ Branch = $discoveryBranch.Name; Commit = $discoveryBranch.Sha }
        }
        function Get-ReleasePackageBuild {
            param($Branch, $Commit)
            [pscustomobject] @{ Available = $true; BuildNumber = '' }
        }
        $discovered = @(Get-ReleaseAuditPackages -Root $repositoryRoot -Line '4.152' `
            -Branches @($discoveryBranch) -TagShas @{} -PackageBuilds @{})
        Assert-Equal 1 $discovered.Count 'A partial shipment without SkiaSharp was not discovered.'
        Assert-Equal '4.152.0-rc.1.123.4' $discovered[0].Version `
            'A HarfBuzz/native version was not mapped to its exact SkiaSharp shipment.'
        Assert-Equal 'partial' $discovered[0].Publication.State `
            'An anchorless shipment was not classified as partial.'
        Assert-Equal 2 $discovered[0].Publication.PublishedCount `
            'The anchorless shipment did not include both published families.'
        Assert-True ($discovered[0].Publication.MissingPackages.Id -contains 'SkiaSharp') `
            'The absent SkiaSharp anchor was omitted from missing packages.'

        $discoveryRegistry['skiasharp.nativeassets.linux'] = @()
        $harfBuzzOnly = @(Get-ReleaseAuditPackages -Root $repositoryRoot -Line '4.152' `
            -Branches @($discoveryBranch) -TagShas @{} -PackageBuilds @{})
        Assert-Equal 1 $harfBuzzOnly.Count 'A HarfBuzz-only partial shipment was hidden.'
        Assert-Equal 1 $harfBuzzOnly[0].Publication.PublishedCount `
            'A HarfBuzz-only partial shipment was counted incorrectly.'

        $discoveryRegistry['harfbuzzsharp'] = @()
        $tagOnly = @(Get-ReleaseAuditPackages -Root $repositoryRoot -Line '4.152' `
            -Branches @() -TagShas @{ 'v4.152.0-rc.1.123.4' = $sha0 } -PackageBuilds @{})
        Assert-Equal 1 $tagOnly.Count 'An exact tag with no anchor or live branch was not audited.'
        Assert-Equal 'missing' $tagOnly[0].Publication.State `
            'A tag was treated as proof that packages were public.'
        Assert-Equal $sha0 $tagOnly[0].Commit 'The tagged source commit was lost.'
    }
} finally {
    Remove-Item Function:\Invoke-RestMethod
}
$state = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } -Delta $realChanges
Assert-True (@($state.Actions.Kind) -contains 'start') 'Real maintenance changes did not recommend the next release.'
Assert-True ((@($state.Actions.Command) -join "`n") -match '4\.152\.1-stable') 'The stable/patch next identity was not derived.'
$blockedByUpstream = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -UpstreamSync $upstreamChanges
Assert-True (@($blockedByUpstream.Actions.Kind) -contains 'sync-skia') `
    'New upstream Skia commits did not produce a sync action.'
Assert-True (@($blockedByUpstream.Actions.Kind) -notcontains 'start') `
    'A release was recommended before newer upstream Skia commits were synchronized.'
Assert-True ((@($blockedByUpstream.Actions.Command) -join "`n") -match
    'auto-skia-sync\.lock\.yml.*target=152') `
    'The upstream action did not target the resolved milestone.'
$currentUpstreamAllowsRelease = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -UpstreamSync $upstreamCurrent
Assert-True (@($currentUpstreamAllowsRelease.Actions.Kind) -contains 'start') `
    'An up-to-date upstream branch incorrectly blocked a release cut.'
$greenMaintenanceBuild = New-AuditPackageBuild `
    -Branch $maintenance.Branch `
    -Commit $maintenance.Sha `
    -State green `
    -Ready $true
$greenMaintenanceBuilds = @{}
$greenMaintenanceBuilds[$maintenance.Branch] = $greenMaintenanceBuild
$greenMaintenanceAllowsRelease = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -UpstreamSync $upstreamCurrent `
    -PackageBuilds $greenMaintenanceBuilds
Assert-True (@($greenMaintenanceAllowsRelease.Actions.Kind) -contains 'start') `
    'A green exact-tip maintenance build did not allow the release cut.'
$failedMaintenanceBuild = New-AuditPackageBuild `
    -Branch $maintenance.Branch `
    -Commit $maintenance.Sha `
    -State failed `
    -Ready $false
$failedMaintenanceBuilds = @{}
$failedMaintenanceBuilds[$maintenance.Branch] = $failedMaintenanceBuild
$failedMaintenanceBlocksRelease = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -UpstreamSync $upstreamCurrent `
    -PackageBuilds $failedMaintenanceBuilds
Assert-True (@($failedMaintenanceBlocksRelease.Actions.Kind) -contains 'fix-build') `
    'A failed maintenance build did not produce a build repair action.'
Assert-True (@($failedMaintenanceBlocksRelease.Actions.Kind) -notcontains 'start') `
    'A failed maintenance build incorrectly allowed a release cut.'
$incompleteNativeSyncBlocksRelease = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -UpstreamSync $upstreamCurrent -IncomingPullRequest $incompleteNativeSync
Assert-True (@($incompleteNativeSyncBlocksRelease.Actions.Kind) -contains 'investigate-sync') `
    'A native-only sync did not produce an investigation action.'
Assert-True (@($incompleteNativeSyncBlocksRelease.Actions.Kind) -notcontains 'start') `
    'A release was recommended while a native-only sync was incomplete.'
$blockedBySync = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -IncomingPullRequest $openSyncPullRequest
Assert-True (@($blockedBySync.Actions.Kind) -contains 'merge-sync') `
    'An incoming maintenance PR did not produce a merge action.'
Assert-True (@($blockedBySync.Actions.Kind) -notcontains 'start') `
    'A new release was recommended before the incoming maintenance PR was merged.'
$draftDoesNotBlock = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{ $stableTag = $stableRelease } `
    -Delta $realChanges -IncomingPullRequest $draftSyncPullRequest
Assert-True (@($draftDoesNotBlock.Actions.Kind) -contains 'review-sync') `
    'A draft incoming sync PR was omitted from the next actions.'
Assert-True (
    @($draftDoesNotBlock.Actions | Where-Object Kind -eq 'review-sync')[0].Message -match
        "draft Skia sync PR #$($draftSyncPullRequest.Number)"
) 'A draft incoming sync PR did not identify the PR to review.'
Assert-True (@($draftDoesNotBlock.Actions.Kind) -contains 'start') `
    'A draft incoming sync PR incorrectly suppressed a release cut.'

$oldPreview = New-AuditBranch '4.153.0-preview.1' $sha0
$latestRc = New-AuditBranch '4.153.0-rc.1' $sha1
$latestUnpublished = Get-ReleaseAuditState `
    -Line '4.153' -Maintenance ([pscustomobject] @{ Branch = 'main'; Sha = $sha1; Version = '4.153.0' }) `
    -Branches @($oldPreview, $latestRc) -Packages @() -TagShas @{} -GitHubReleases @{} `
    -Delta (New-AuditDelta '1 queued release commit' 1)
Assert-Equal 'superseded' ($latestUnpublished.Releases | Where-Object Branch -eq $oldPreview.Name).State `
    'An older unpublished branch was not superseded.'
Assert-True (@($latestUnpublished.Actions.Kind) -contains 'publish') 'The latest unpublished branch was not publishable.'
Assert-True (@($latestUnpublished.Actions.Kind) -contains 'queued') 'Maintenance changes were not queued behind an unpublished branch.'
Assert-True (@($latestUnpublished.Actions.Kind) -notcontains 'start') 'An unpublished latest branch incorrectly started another release.'
$failedReleaseBuild = New-AuditPackageBuild `
    -Branch $latestRc.Name `
    -Commit $latestRc.Sha `
    -State failed `
    -Ready $false `
    -BuildId 201 `
    -BarId 0
$failedReleaseBuilds = @{}
$failedReleaseBuilds[$latestRc.Name] = $failedReleaseBuild
$failedReleaseBuildState = Get-ReleaseAuditState `
    -Line '4.153' -Maintenance ([pscustomobject] @{ Branch = 'main'; Sha = $sha1; Version = '4.153.0' }) `
    -Branches @($oldPreview, $latestRc) -Packages @() -TagShas @{} -GitHubReleases @{} `
    -Delta (New-AuditDelta '1 queued release commit' 1) `
    -PackageBuilds $failedReleaseBuilds
Assert-True (@($failedReleaseBuildState.Actions.Kind) -contains 'fix-build') `
    'A failed release-branch build did not block publication.'
Assert-True (@($failedReleaseBuildState.Actions.Kind) -notcontains 'publish') `
    'A failed release-branch build incorrectly allowed publication.'
$partialReleaseBuild = New-AuditPackageBuild `
    -Branch $latestRc.Name -Commit $latestRc.Sha -State partial -Ready $false `
    -BuildId 201 -BarId 330713
$partialReleaseBuilds = @{}
$partialReleaseBuilds[$latestRc.Name] = $partialReleaseBuild
$partialReleaseBuildState = Get-ReleaseAuditState `
    -Line '4.153' -Maintenance ([pscustomobject] @{ Branch = 'main'; Sha = $sha1; Version = '4.153.0' }) `
    -Branches @($oldPreview, $latestRc) -Packages @() -TagShas @{} -GitHubReleases @{} `
    -Delta (New-AuditDelta '1 queued release commit' 1) `
    -PackageBuilds $partialReleaseBuilds
Assert-True (@($partialReleaseBuildState.Actions.Kind) -contains 'review-build') `
    'A partial release-branch BAR was not flagged for review.'
Assert-True (@($partialReleaseBuildState.Actions.Kind) -notcontains 'publish') `
    'A partial release-branch BAR incorrectly allowed publication.'
Assert-Equal 'Review package build' ($partialReleaseBuildState.Releases |
    Where-Object Branch -eq $latestRc.Name).Action `
    'The partial build was displayed as a fix instead of a review.'
$greenReleaseBuild = New-AuditPackageBuild `
    -Branch $latestRc.Name `
    -Commit $latestRc.Sha `
    -State green `
    -Ready $true `
    -BuildId 202 `
    -BarId 330714
$greenReleaseBuild.NewerBuilds = @([pscustomobject] @{ BuildId = 203; State = 'canceled' })
$greenReleaseBuild.Message = 'Newer exact-tip attempt(s): #203 canceled.'
$greenReleaseBuilds = @{}
$greenReleaseBuilds[$latestRc.Name] = $greenReleaseBuild
$greenReleaseBuildState = Get-ReleaseAuditState `
    -Line '4.153' -Maintenance ([pscustomobject] @{ Branch = 'main'; Sha = $sha1; Version = '4.153.0' }) `
    -Branches @($oldPreview, $latestRc) -Packages @() -TagShas @{} -GitHubReleases @{} `
    -Delta (New-AuditDelta '1 queued release commit' 1) `
    -PackageBuilds $greenReleaseBuilds
Assert-True (@($greenReleaseBuildState.Actions.Kind) -contains 'publish') `
    'A green release-branch build did not allow publication.'
Assert-True ((@($greenReleaseBuildState.Actions.Message) -join "`n") -match
    'build #202 succeeded with BAR 330714') `
    'The publication action omitted exact build and BAR evidence.'
Assert-True ((@($greenReleaseBuildState.Actions | Where-Object Kind -eq 'publish').Message -join "`n") -match
    'Verify the matching producing Build/Tests runs and BAR before publication') `
    'The publication action did not require producing CI evidence.'
Assert-True ((@($greenReleaseBuildState.Actions | Where-Object Kind -eq 'publish').Message -join "`n") -notmatch
    'release-testing') `
    'The publication action still recommends retired local release testing.'
Assert-True ((@($greenReleaseBuildState.Actions.Message) -join "`n") -match
    'Newer exact-tip attempt.*#203 canceled') `
    'The publication action omitted the newer canceled rerun.'

$state = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{} -GitHubReleases @{ $stableTag = $stableRelease } -Delta (New-AuditDelta 'none')
Assert-True (@($state.Actions.Kind) -contains 'finish') 'A public package without a tag did not require Finish.'
$state = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha1 } -GitHubReleases @{ $stableTag = $stableRelease } -Delta (New-AuditDelta 'none')
Assert-True (@($state.Actions.Kind) -contains 'finish') 'A mismatched tag did not require Finish.'
$state = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{ $stableTag = $sha0 } -GitHubReleases @{} -Delta (New-AuditDelta 'none')
Assert-True (@($state.Actions.Kind) -contains 'finish') 'A missing GitHub Release did not require Finish.'
$stalePackage = New-AuditPackage '4.152.0' $stable.Name $sha1
$state = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stalePackage) `
    -TagShas @{ $stableTag = $sha1 } -GitHubReleases @{ $stableTag = (New-AuditRelease $stableTag $sha1) } `
    -Delta (New-AuditDelta 'none')
Assert-True (@($state.Actions.Kind) -contains 'investigate') `
    'A public package from another commit did not require provenance investigation.'
Assert-True (@($state.Actions.Kind) -notcontains 'publish') `
    'A public package from another commit incorrectly suggested republishing an immutable version.'

$preview = New-AuditBranch '4.153.0-preview.1' $sha0
$previewPackages = @(
    New-AuditPackage '4.153.0-preview.1.1' $preview.Name $sha0
    New-AuditPackage '4.153.0-preview.1.2' $preview.Name $sha0
)
$state = Get-ReleaseAuditState `
    -Line '4.153' -Maintenance $null -Branches @($preview) -Packages $previewPackages `
    -TagShas @{ 'v4.153.0-preview.1.1' = $sha0; 'v4.153.0-preview.1.2' = $sha0 } `
    -GitHubReleases @{
        'v4.153.0-preview.1.1' = New-AuditRelease 'v4.153.0-preview.1.1' $sha0 $true
        'v4.153.0-preview.1.2' = New-AuditRelease 'v4.153.0-preview.1.2' $sha0 $true
    } -Delta (New-AuditDelta 'none')
Assert-Equal 2 @($state.Releases | Where-Object NuGet -match 'preview').Count `
    'Exact public prerelease shipments were collapsed.'
$publicShipmentsState = $state

$mainPreview = New-AuditBranch '4.154.0-preview.1' $sha0
$mainPreviewPackage = New-AuditPackage '4.154.0-preview.1.1' $mainPreview.Name $sha0
$mainPreviewTag = 'v4.154.0-preview.1.1'
$state = Get-ReleaseAuditState `
    -Line '4.154' -Maintenance $mainMaintenance -Branches @($mainPreview) -Packages @($mainPreviewPackage) `
    -TagShas @{ $mainPreviewTag = $sha0 } `
    -GitHubReleases @{ $mainPreviewTag = (New-AuditRelease $mainPreviewTag $sha0 $true) } `
    -Delta (New-AuditDelta '1 queued release commit' 1)
Assert-True ((@($state.Actions.Command) -join "`n") -match '-Base main') `
    'Matching main was not used when no servicing branch exists.'
$inactive = Get-ReleaseAuditState `
    -Line '4.150' -Maintenance $null -Branches @() -Packages @() -TagShas @{} -GitHubReleases @{} `
    -Delta (New-AuditDelta 'none')
Assert-Equal 0 $inactive.Actions.Count 'An inactive old release line should not invent work.'
$firstRelease = Get-ReleaseAuditState `
    -Line '4.155' `
    -Maintenance ([pscustomobject] @{
        Branch = 'main'
        Sha = $sha1
        Version = '4.155.0'
        SkiaMilestone = 155
    }) `
    -Branches @() `
    -Packages @() `
    -TagShas @{} `
    -GitHubReleases @{} `
    -Delta (New-AuditDelta 'none')
Assert-True ((@($firstRelease.Actions.Command) -join "`n") -match '4\.155\.0-preview\.1') `
    'A maintained line with no release branch did not recommend its first preview.'
$latestUnpublishedReport = @(Write-ReleaseAuditReport $latestUnpublished) -join "`n"
$plainLatestUnpublishedReport = [regex]::Replace(
    $latestUnpublishedReport,
    "$([char] 0x1b)\[[0-9;]*m",
    '')
Assert-True ($latestUnpublishedReport -notmatch 'publish release branch; Publish release branch') `
    'The human-readable report duplicated equivalent state and action text.'
Assert-True ($plainLatestUnpublishedReport -match '(?m)^Release line:\s+4\.153$') `
    'The report summary fields were not aligned.'
Assert-True ($plainLatestUnpublishedReport -match
    '(?m)^On NuGet\s+Cut release\s+Build / BAR\s+Next release step\s*$') `
    'The report did not combine public shipment, cut branch, build, and next release step in one table.'
Assert-True ($plainLatestUnpublishedReport -match
    '(?m)^Release branch:\s+release/4\.153\.0-rc\.1$') `
    'The report did not identify the release branch awaiting publication.'
Assert-True ($plainLatestUnpublishedReport -notmatch 'release/4\.153\.0-preview\.1') `
    'A superseded unpublished branch cluttered the current shipment report.'

$gapBranches = @(5..7 | ForEach-Object { New-AuditBranch "4.152.$_" $sha0 })
$gapPackages = @(5..7 | ForEach-Object {
    $package = New-AuditPackage "4.152.$_" "release/4.152.$_" $sha0
    $package.Publication = [pscustomobject] @{
        State = if ($_ -eq 5) { 'complete' } elseif ($_ -eq 6) { 'missing' } else { 'partial' }
        PublishedCount = if ($_ -eq 5) { 40 } elseif ($_ -eq 6) { 0 } else { 14 }
        ExpectedCount = 40
        Available = $true
    }
    $package
})
$gapBuilds = @{}
foreach ($number in 6..7) {
    $gapBuilds["release/4.152.$number"] = New-AuditPackageBuild `
        -Branch "release/4.152.$number" -Commit $sha0 -State green -Ready $true `
        -BuildId (300 + $number) -BarId (330000 + $number)
}
$gapState = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches $gapBranches -Packages $gapPackages `
    -TagShas @{ 'v4.152.5' = $sha0 } `
    -GitHubReleases @{ 'v4.152.5' = (New-AuditRelease 'v4.152.5' $sha0) } `
    -Delta (New-AuditDelta 'none') -PackageBuilds $gapBuilds
$gapReport = @(Write-ReleaseAuditReport $gapState) -join "`n"
Assert-Equal @('4.152.5', '4.152.7') @((Get-ReleaseAuditPublicShipments $gapState).NuGet) `
    'A newer partial shipment hid the latest complete shipment.'
Assert-True ($gapReport -match '4\.152\.5' -and
    $gapReport -match 'Publication: complete; 40/40' -and
    $gapReport -match 'Publication: partial; 14/40') `
    'The release summary did not distinguish complete and partial public shipments.'
Assert-True ($gapReport -match '(?s)Release branch:\s+release/4\.152\.6.*?Publication: missing; 0/40' -and
    $gapReport -match '#306 succeeded / BAR 330006' -and
    $gapReport -match 'buildId=306') `
    'The report hid an older unpublished stable cut or borrowed another cut build/BAR.'
Assert-True ($gapReport -match 'Review why it was left unpublished; do not automatically publish it') `
    'The report treated an older missing cut as an instruction to publish it.'
Assert-True (@($gapState.Actions.Kind) -notcontains 'publish' -and
    @($gapState.Actions.Kind) -notcontains 'start' -and
    @($gapState.Actions.Kind) -notcontains 'finish') `
    'Reporting an older missing cut changed publication or release-cut gating.'

Assert-True ($plainLatestUnpublishedReport -match
    '(?m)^main\s+1\s+not checked') `
    'The report did not distinguish the next Prepare base from the release branch.'
Assert-True ($plainLatestUnpublishedReport -match
    '(?m)^Changes since cut:\s+1 merged commit\(s\) since release/4\.153\.0-rc\.1') `
    'The report did not explain where queued maintenance commits are counted from.'
$incomingPullRequestReport = [regex]::Replace(
    (@(Write-ReleaseAuditReport $blockedBySync) -join "`n"),
    "$([char] 0x1b)\[[0-9;]*m",
    '')
Assert-True ($incomingPullRequestReport -match '(?m)^Incoming sync PR:\s+#5062 ') `
    'The incoming maintenance PR was not shown in the report summary.'
$upstreamReport = [regex]::Replace(
    (@(Write-ReleaseAuditReport $blockedByUpstream) -join "`n"),
    "$([char] 0x1b)\[[0-9;]*m",
    '')
Assert-True ($upstreamReport -match
    'Compared with dotnet/skia:release/4\.152\.x\.') `
    'The report did not identify the branch used for the upstream comparison.'
Assert-True ($upstreamReport -match
    '1 missing') `
    'The report did not show the newer upstream Skia commit.'
Assert-True ($upstreamReport -match
    '(?m)^Base branch\s+Upstream commits\s+Sync PR\s+Sync build\s+Next sync step\s*$') `
    'The report did not render upstream status and its next sync step as a table.'
Assert-True ($upstreamReport.Substring(0, $upstreamReport.IndexOf('3. Upstream / sync')) -notmatch
    'Update Skia sync branch|auto-skia-sync|Sync 1 newer upstream') `
    'A sync action leaked into the next release step or release evidence.'
$pendingReport = [regex]::Replace(
    (@(Write-ReleaseAuditReport $pendingState) -join "`n"),
    "$([char] 0x1b)\[[0-9;]*m",
    '')
Assert-True ($pendingReport -match
    'Pending 4\.155: main is still 4\.154\.0/m154\.') `
    'The report did not explain the pending next milestone.'
Assert-True ($pendingReport -match '(?m)^Incoming sync PR:\s+#5081 ') `
    'The report did not show the pending next-milestone PR.'
Assert-True ($pendingReport -match 'No active source branch for this line') `
    'The report represented a pending milestone as an active release source.'

$failedReleaseBuildState.PackageBuilds['main'] = New-AuditPackageBuild `
    -Branch main -Commit $sha1 -State green -Ready $true -BuildId 204 -BarId 330715
$failedReport = @(Write-ReleaseAuditReport $failedReleaseBuildState) -join "`n"
Assert-True ($failedReport -match '(?m)^Release CI / BAR:\s+#201 failed$' -and
    $failedReport -match '(?m)^Base CI \(exact SHA\):\s+#204 succeeded / BAR 330715$' -and
    $failedReport.Substring(0, $failedReport.IndexOf('2. Branch readiness')) -notmatch '330715|resources\.pipelines\.skiaSharpBuild\.version=') `
    'The report confused a green base build/BAR with a failed release publication candidate.'
$partialReport = @(Write-ReleaseAuditReport $partialReleaseBuildState) -join "`n"
Assert-True ($partialReport -match '#201 partially succeeded - review required / BAR 330713' -and
    $partialReport -notmatch 'resources\.pipelines\.skiaSharpBuild\.version=') `
    'The report presented a partial BAR as ready to publish.'
$unavailableReportState = $partialReleaseBuildState.PSObject.Copy()
$unavailableReportState.PackageBuilds = @{ main = $unavailableBuild }
$unavailableReportState.Releases = @(
    $partialReleaseBuildState.Releases | Where-Object State -ne 'superseded' |
        ForEach-Object { $_.PSObject.Copy() }
)
$unavailableReportState.Releases[0].PackageBuild = $unavailableBuild
$unavailableReport = @(Write-ReleaseAuditReport $unavailableReportState) -join "`n"
Assert-True ($unavailableReport -match 'Release CI unavailable:' -and
    $unavailableReport -match 'Base CI unavailable:' -and
    $unavailableReport.Contains($unavailableBuild.Message)) `
    'The report hid why a required CI check was unavailable.'
$greenReleaseBuildState.UpstreamSync = $blockedByUpstream.UpstreamSync
$greenReleaseBuild.BuildNumber = '4.153.0-rc.1.26453.1+20261030.1'
$greenReport = @(Write-ReleaseAuditReport $greenReleaseBuildState) -join "`n"
Assert-True ($greenReport.Contains("resources.pipelines.skiaSharpBuild.version=$($greenReleaseBuild.BuildNumber)") -and
    $greenReport -match '#202 succeeded / BAR 330714 \(newer #203 canceled\)' -and
    $greenReport -match 'check existing 1715 parents and resolved producer resources before queueing') `
    'The report lost exact publication inputs or confused upstream work with existing publication.'
Assert-True ($greenReport -match 'skiasharp-nuget-release \(1715\)' -and
    $greenReport -match 'templateParameters.validateOnly=false' -and
    $greenReport -match 'Missing packages may still be propagating' -and
    $greenReport -match 'never auto-requeue or retry failed parent jobs' -and
    $greenReport -notmatch 'dotnet-maui-release|commitHash=|pushPackages=|nugetIncludeFilters=') `
    'The report must use the dedicated publisher contract without retired MAUI dispatch inputs.'
$greenReleaseBuild.BuildNumber = ''
$uncheckedProducerReport = @(Write-ReleaseAuditReport $greenReleaseBuildState) -join "`n"
Assert-True ($uncheckedProducerReport -match 'Producer Build number not checked' -and
    $uncheckedProducerReport -notmatch 'resources\.pipelines\.skiaSharpBuild\.version=') `
    'The report must not emit a publication resource version without a verified Build number.'
$greenReleaseBuild.BuildNumber = '4.153.0-rc.1.26453.1+20261030.1'
Assert-True ($greenReport.IndexOf('resources.pipelines.skiaSharpBuild.version=') -lt $greenReport.IndexOf('3. Upstream / sync')) `
    'Publication instructions were buried under future upstream work.'
Assert-True ($greenReport -match 'Verify\s+CI/BAR,\s+then\s+Publish' -and
    $failedReport -match 'Fix\s+release\s+build' -and
    $partialReport -match 'Review\s+partial\s+release\s+build') `
    'The release table did not give the release action appropriate to its own build.'
$prepareReport = @(Write-ReleaseAuditReport $greenMaintenanceAllowsRelease) -join "`n"
Assert-True ($prepareReport -match
    'Release - Prepare \(workflow ref=main\): base=release/4\.152\.x; release=4\.152\.1-stable; push=false') `
    'The report did not show the exact Prepare workflow inputs.'
$finishState = Get-ReleaseAuditState `
    -Line '4.152' -Maintenance $maintenance -Branches @($stable) -Packages @($stablePackage) `
    -TagShas @{} -GitHubReleases @{} -Delta (New-AuditDelta 'none')
$finishReport = @(Write-ReleaseAuditReport $finishState) -join "`n"
Assert-True ($finishReport -match '4\.152\.0 \(complete\)' -and
    $finishReport -match '(?m)^Release action:\s+Finish public shipment\s*$' -and
    $finishReport -match 'Release - Finish \(workflow ref=main\): version=4\.152\.0; push=false' -and
    $finishReport -match 'None awaiting publication') `
    'The report confused Finish for public packages with publishing a prepared branch.'
Assert-True ($finishReport -notmatch "$([char] 0x1b)\[") `
    'Redirected audit output contained ANSI styling.'
$draftDoesNotBlock.UpstreamSync = $upstreamCurrent
$draftDoesNotBlock.UpstreamSync = $draftDoesNotBlock.UpstreamSync.PSObject.Copy()
$draftDoesNotBlock.UpstreamSync.CompareRef = $draftSyncPullRequest.HeadBranch
$draftDoesNotBlock.UpstreamSync.SyncBranch = $draftSyncPullRequest.HeadBranch
$draftDoesNotBlock.UpstreamSync.SyncBranchSha = $sha1
$draftReport = @(Write-ReleaseAuditReport $draftDoesNotBlock) -join "`n"
Assert-True ($draftReport -match 'not proof it has landed in the release source' -and
    $draftReport.Contains('(draft,')) `
    'An up-to-date draft sync branch was presented as already merged.'
$linePr = [pscustomobject] @{
    Number = 9999; Title = 'Backport release fix'; Url = 'https://github.com/dotnet/SkiaSharp/pull/9999'
    BaseBranch = $maintenance.Branch; HeadBranch = 'backport/test'; IsDraft = $false
}
$draftDoesNotBlock.OpenPullRequests = @($linePr, $draftSyncPullRequest)
$draftDoesNotBlock.PackageBuilds = @{
    $maintenance.Branch = $greenMaintenanceBuild
    $draftSyncPullRequest.HeadBranch = New-AuditPackageBuild `
        -Branch $draftSyncPullRequest.HeadBranch -Commit $draftSyncPullRequest.HeadSha `
        -State failed -Ready $false -BuildId 205 -BarId 0
}
$originalAuditOutputWidth = ${function:Get-ReleaseAuditOutputWidth}
try {
    foreach ($reportWidth in @(80, 120)) {
        Set-Item Function:\Get-ReleaseAuditOutputWidth -Value { $reportWidth }
        $lineReport = @(Write-ReleaseAuditReport $draftDoesNotBlock) -join "`n"
        Assert-True ($lineReport -match '#9999 Backport release fix:' -and
            $lineReport.Contains($linePr.Url) -and
            $lineReport -match '(?m)^Base readiness:\s+.*review open PRs') `
            "The branch-readiness view hid pending line PRs at width $reportWidth."
    }
} finally {
    Set-Item Function:\Get-ReleaseAuditOutputWidth -Value $originalAuditOutputWidth
}
Assert-True ($lineReport -match '#205 failed' -and
    $lineReport.Substring($lineReport.IndexOf('3. Upstream / sync')) -notmatch "#$($greenMaintenanceBuild.BuildId) succeeded") `
    'The upstream view borrowed maintenance CI instead of displaying the sync branch build.'
$greenSyncBuild = New-AuditPackageBuild `
    -Branch $draftSyncPullRequest.HeadBranch -Commit $draftSyncPullRequest.HeadSha `
    -State green -Ready $true -BuildId 205 -BarId 330716
$greenSyncBuild.NewerBuilds = @(
    [pscustomobject] @{ BuildId = 206; State = 'failed' }
    [pscustomobject] @{ BuildId = 207; State = 'canceled' }
)
$draftDoesNotBlock.PackageBuilds[$draftSyncPullRequest.HeadBranch] = $greenSyncBuild
$syncRerunReport = @(Write-ReleaseAuditReport $draftDoesNotBlock) -join "`n"
$syncRerunSection = $syncRerunReport.Substring($syncRerunReport.IndexOf('3. Upstream / sync'))
Assert-True ($syncRerunSection -match
    '(?m)^Sync CI \(exact SHA\):\s+#205 succeeded / BAR 330716 \(newer #206 failed, #207 canceled\)$') `
    'The upstream view hid newer failed or canceled attempts after a succeeded exact-sync build.'

function Invoke-GitHubJsonWithRetry([string[]] $Arguments) {
    return @(
        [pscustomobject] @{ number = 1; base = @{ ref = 'release/4.152.x' }; head = @{ ref = 'fix/one' } }
        [pscustomobject] @{ number = 2; base = @{ ref = 'release/4.152.1' }; head = @{ ref = 'fix/two' } }
        [pscustomobject] @{ number = 3; base = @{ ref = 'release/4.153.x' }; head = @{ ref = 'fix/three' } }
        [pscustomobject] @{ number = 4; base = @{ ref = 'main' }; head = @{ ref = 'fix/four' } }
    )
}
try {
    Assert-Equal @(1, 2) @((Get-ReleaseLinePullRequests -Line '4.152').Number) `
        'Open line PRs did not include both maintenance/cut targets or included another release line.'
    Assert-Equal @(1, 2, 4) @((Get-ReleaseLinePullRequests -Line '4.152' -IncludeMain).Number) `
        'Main-targeted PRs were not included for a current/pending main line.'
} finally {
    Remove-Item Function:\Invoke-GitHubJsonWithRetry
}

$publicState = $publicShipmentsState
$publicState.Releases += [pscustomobject] @{
    Identity = $preview.Identity.Title; NuGet = '4.153.0-preview.1.10'; State = 'finished'
}
Assert-Equal @('4.153.0-preview.1.10') @((Get-ReleaseAuditPublicShipments $publicState).NuGet) `
    'The concise report selected a public build lexically rather than numerically.'
$publicState.Releases += [pscustomobject] @{
    Identity = '4.153.0-preview.2'; NuGet = '4.153.0-preview.2.1'; State = 'finished branch unavailable'
}
$publicState.Releases[0].State = 'finish shipment'
Assert-Equal @('4.153.0-preview.1.1', '4.153.0-preview.2.1') @(
    (Get-ReleaseAuditPublicShipments $publicState).NuGet
) 'The concise report hid an older unfinished shipment or a newer missing source branch.'
Assert-True ((@(Write-ReleaseAuditReport $inactive) -join "`n") -match
    'No active source branch for this line') 'The inactive-line report invented a release source.'
Assert-Equal 'main' $mainMaintenance.Branch 'A matching current main was not usable as maintenance.'
Assert-Equal '4.154.0-preview.1' (Get-NextReleaseIdentity '4.154' $null '4.154.0') `
    'A first release identity was not preview.1.'
Assert-Equal '4.154.0-preview.2' (Get-NextReleaseIdentity '4.154' (New-AuditBranch '4.154.0-preview.1' $sha0) '4.154.0') `
    'Preview.1 did not advance to preview.2.'
Assert-Equal '4.154.0-rc.1' (Get-NextReleaseIdentity '4.154' (New-AuditBranch '4.154.0-preview.2' $sha0) '4.154.0') `
    'Later previews did not advance to RC.1.'
Assert-Equal '4.154.0-stable' (Get-NextReleaseIdentity '4.154' (New-AuditBranch '4.154.0-rc.1' $sha0) '4.154.0') `
    'RC did not advance to stable.'

& {
    $calls = [Collections.Generic.List[string]]::new()
    $publicationState = 'complete'
    $baseReady = $true
    $upstreamBlocked = $false
    function Get-GitRepositoryRoot { return '.' }
    function Get-RemoteBranchSha {
        param($Root, $Remote, $Branch)
        if ($Branch -eq 'release/4.152.x') { return $sha1 }
        return $null
    }
    function Get-ResolvedGitCommit { param($Root, $Reference) return $sha1 }
    function Get-SkiaSharpReleaseInfoAtCommit {
        return [pscustomobject] @{ Version = '4.152.1'; SkiaMilestone = 152 }
    }
    function Get-LegacyTransitionSyncSelection { return $null }
    function Get-SkiaUpstreamStatus {
        $calls.Add('upstream')
        return [pscustomobject] @{
            State = if ($upstreamBlocked) { 'changes available' } else { 'current' }
            HasChanges = $upstreamBlocked; BlocksRelease = $upstreamBlocked
            BehindBy = if ($upstreamBlocked) { 1 } else { 0 }
            Milestone = 152; UpstreamRef = 'chrome/m152'; ParentBaseBranch = 'release/4.152.x'
        }
    }
    function Get-GitHubOpenPullRequests { $calls.Add('sync-prs'); return @() }
    function Get-ReleaseBranches { $calls.Add('cuts'); return @(New-AuditBranch '4.152.0' $sha0) }
    function Get-GitHubReleaseMap { $calls.Add('releases'); return @{} }
    function Get-RemoteTagMap { $calls.Add('tags'); return @{} }
    function Get-ReleaseAuditPackages {
        $calls.Add('nuget')
        $package = New-AuditPackage '4.152.0' 'release/4.152.0' $sha0
        $package.Publication = [pscustomobject] @{
            State = $publicationState; Available = $true; ExpectedCount = 40
            PublishedCount = if ($publicationState -eq 'complete') { 40 } else { 14 }
        }
        return @($package)
    }
    function Get-ReleasePackageBuild {
        param($Branch, $Commit)
        $calls.Add("build:$Branch")
        return New-AuditPackageBuild -Branch $Branch -Commit $Commit `
            -State $(if ($baseReady) { 'green' } else { 'failed' }) -Ready $baseReady
    }
    function Get-ReleaseLinePullRequests { $calls.Add('line-prs'); return @() }
    function Get-MaintenanceDelta { $calls.Add('delta'); return New-AuditDelta '1 queued release commit' 1 }

    $focused = Invoke-ReleaseLineAudit -Version '4.152' -Check Upstream
    Assert-Equal @('sync-prs', 'upstream') @($calls | Sort-Object) `
        'The upstream check fetched NuGet, cut branches, branch builds, or readiness data.'
    Assert-Equal $null $focused.releases 'Unrequested publication checks were reported as an empty/healthy set.'
    Assert-Equal $null $focused.maintenanceDelta 'Unrequested branch readiness was reported as checked.'
    $focusedReport = (Write-ReleaseAuditReport $focused) -join "`n"
    Assert-True ($focusedReport -match '3. Upstream / sync' -and
        $focusedReport -notmatch '1. Current release|2. Branch readiness') `
        'The upstream report included unrequested sections.'

    $calls.Clear()
    $focused = Invoke-ReleaseLineAudit -Version '4.152' -Check NuGet
    Assert-Equal @('cuts', 'nuget', 'tags') @($calls | Sort-Object) `
        'The NuGet check fetched GitHub Releases, readiness, or upstream data.'
    Assert-Equal 0 $focused.exitCode 'Complete package publication was blocked by unchecked GitHub Release state.'
    Assert-Equal 'complete publication' $focused.releases[0].State `
        'A package-only check claimed the shipment was finished.'
    Assert-Equal $null $focused.releases[0].GitHubRelease 'Unrequested GitHub Release state was called missing.'
    Assert-True ($focused.actions.Kind -notcontains 'finish' -and $focused.actions.Kind -notcontains 'start') `
        'A NuGet-only check offered Finish or Prepare without their prerequisite checks.'
    $packageReport = (Write-ReleaseAuditReport $focused) -join "`n"
    Assert-True ($packageReport -match 'Package publication' -and
        $packageReport -notmatch '1. Current release|2. Branch readiness|3. Upstream / sync') `
        'The NuGet-only report included unrelated release sections.'
    $publicationState = 'partial'
    $partialOnly = Invoke-ReleaseLineAudit -Version '4.152' -Check NuGet
    Assert-Equal 1 $partialOnly.exitCode 'A package-only partial shipment reported success.'
    Assert-Equal @('verify-publication') @($partialOnly.actions.Kind) `
        'A package-only partial check offered mutation or readiness actions.'

    $calls.Clear()
    $focused = Invoke-ReleaseLineAudit -Version '4.152' -Check Finish
    Assert-Equal @('build:release/4.152.0', 'cuts', 'nuget', 'releases', 'tags') @($calls | Sort-Object) `
        'The Finish check fetched base readiness or upstream data.'
    Assert-True ($focused.actions.Kind -notcontains 'finish' -and $focused.actions.Kind -notcontains 'start') `
        'An incomplete Finish check offered Finish or Prepare.'
    $publicationState = 'complete'
    $finishOnly = Invoke-ReleaseLineAudit -Version '4.152' -Check Finish
    Assert-Equal @('finish') @($finishOnly.actions.Kind) 'A complete untagged shipment did not need Finish.'

    $calls.Clear()
    $prepareOnly = Invoke-ReleaseLineAudit -Version '4.152' -Check Prepare
    Assert-Equal @('build:release/4.152.x', 'cuts', 'delta', 'line-prs', 'nuget', 'releases', 'sync-prs', 'tags', 'upstream') `
        @($calls | Sort-Object) 'Prepare did not collect every required release gate.'
    Assert-True ($null -ne $prepareOnly.openPullRequests -and $prepareOnly.openPullRequests.Count -eq 0) `
        'An empty checked PR list became an unchecked null value.'
    Assert-True ($prepareOnly.actions.Kind -notcontains 'start') `
        'Prepare was recommended while a public shipment still needed Finish.'
    function Get-GitHubReleaseMap { return @{ 'v4.152.0' = (New-AuditRelease 'v4.152.0' $sha0) } }
    function Get-RemoteTagMap { return @{ 'v4.152.0' = $sha0 } }
    $ready = Invoke-ReleaseLineAudit -Version '4.152' -Check Prepare
    Assert-Equal @('start') @($ready.actions.Kind) 'A fully checked ready base was not offered Prepare.'
    $upstreamBlocked = $true
    $blocked = Invoke-ReleaseLineAudit -Version '4.152' -Check Prepare
    Assert-True ($blocked.actions.Kind -contains 'sync-skia' -and $blocked.actions.Kind -notcontains 'start') `
        'Prepare ignored an upstream blocker.'
    $prepareReport = (Write-ReleaseAuditReport $blocked) -join "`n"
    Assert-True ($prepareReport -match '2. Branch readiness' -and $prepareReport -match 'Sync 1 newer' -and
        $prepareReport -notmatch '1. Current release|3. Upstream / sync') `
        'The Prepare report omitted prerequisite blockers or included unrelated full-detail sections.'
    $upstreamBlocked = $false
    $baseReady = $false
    $blocked = Invoke-ReleaseLineAudit -Version '4.152' -Check Prepare
    Assert-True ($blocked.actions.Kind -contains 'fix-build' -and $blocked.actions.Kind -notcontains 'start') `
        'Prepare ignored an unsuccessful base build.'
    $baseReady = $true
    $publicationState = 'partial'
    $blocked = Invoke-ReleaseLineAudit -Version '4.152' -Check Prepare
    Assert-True ($blocked.actions.Kind -contains 'complete-publication' -and $blocked.actions.Kind -notcontains 'start') `
        'Prepare ignored partial publication.'
    $defaultFull = Invoke-ReleaseLineAudit -Version '4.152'
    Assert-Equal @('Release', 'Readiness', 'Upstream') @($defaultFull.sections) `
        'The default invocation stopped collecting the full audit.'
    Assert-Equal @($blocked.actions.Kind) @($defaultFull.actions.Kind) `
        'Prepare and the full audit disagreed on prerequisite blockers.'
    function Get-ReleaseAuditPackages { throw 'NuGet service unavailable.' }
    $unaffected = Invoke-ReleaseLineAudit -Version '4.152' -Check Upstream
    Assert-Equal 0 $unaffected.exitCode 'An unrequested NuGet outage affected the upstream check.'
    $unavailable = @(Invoke-ReleaseAudit -Version '4.152' -Check NuGet)
    Assert-True ($unavailable[0].exitCode -eq 2 -and $unavailable[0].error -match 'NuGet service unavailable') `
        'A selected unavailable check lost its failure status or cause.'
}

& {
    function Invoke-ReleaseLineAudit {
        param($Version, $Check)
        if ($Version -eq '4.151') { throw 'NuGet service unavailable for this line.' }
        [pscustomobject] @{ line = $Version; check = $Check; exitCode = 0 }
    }
    $rangeResults = @(Invoke-ReleaseAudit -Version '4.150-4.152' -Check NuGet -IncludeUnsupported)
    Assert-Equal @('4.150', '4.151', '4.152') @($rangeResults.line) `
        'An unavailable line prevented later range checks from running.'
    Assert-Equal @(0, 2, 0) @($rangeResults.exitCode) 'Per-line unavailable results were lost.'
    Assert-Equal 'NuGet' $rangeResults[1].check 'A failed line lost the requested check identity.'
    Assert-True ($rangeResults[1].error -match 'service unavailable') 'A failed line hid its original service error.'
    function Get-ReleaseAuditMainLines { [pscustomobject] @{ Main = '4.160'; Pending = '4.161' } }
    function Get-ReleaseAuditSupportedLines { @('4.156', '4.158', '4.159') }
    $openResults = @(Invoke-ReleaseAudit -Version '4.155+' -Check Upstream)
    Assert-Equal @('4.155', '4.156', '4.157', '4.158', '4.159', '4.160', '4.161') @($openResults.line) `
        'An open-ended selector lost supported, skipped, main, or pending lines.'
    Assert-Equal @('unsupported (skipped)', 'unsupported (skipped)') `
        @($openResults | Where-Object { $_.state } | ForEach-Object { $_.state }) `
        'Unsupported lines were not reported as skipped.'
    Assert-Equal @('4.155', '4.157') @($openResults | Where-Object { $_.state } | ForEach-Object { $_.line }) `
        'The wrong lines were skipped.'
    Assert-Equal 0 ([int] ($openResults | Measure-Object exitCode -Maximum).Maximum) `
        'Skipped unsupported lines counted as work or unavailable.'
    Assert-Equal 7 @(Invoke-ReleaseAudit -Version '4.155+' -Check Upstream -IncludeUnsupported |
        Where-Object { !$_.state }).Count 'IncludeUnsupported did not audit every selected line.'
    Assert-Equal @('4.155') @((Invoke-ReleaseAudit -Version '4.155' -Check Upstream).line) `
        'An exact unsupported line was not audited.'
}

Write-Output "All $script:TestsRun publishing script tests passed."
