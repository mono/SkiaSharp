#!/usr/bin/env pwsh

<#
.SYNOPSIS
    Audits selected release data for one SkiaSharp line or milestone range.

.DESCRIPTION
    Reads the maintenance branch, release branches, public NuGet provenance,
    tags, GitHub Releases, exact-tip internal package builds, and newer commits
    on the matching upstream Skia milestone branches. Check selects the task:
    Upstream, Prepare, Finish, NuGet, or All (default). Prepare checks all release
    gates; other tasks skip unrelated checks. Version accepts A.B, an
    inclusive same-major range such as 4.150-4.156 or 4.150..4.156, an
    open-ended A.B+ (through current main and any pending skia-sync/mN -> main
    transition), or an A.B* minor prefix such as 4.15*. Ranges, A.B+ and A.B*
    skip lines missing from the scripts/infra/docs/versions.json support block
    (current main and the pending line are always kept) and report them as
    skipped; -IncludeUnsupported disables that filter. An exact A.B is always
    audited. Detailed release validation remains the responsibility of
    prepare-release.ps1 and finish-release.ps1.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidatePattern('^\d+\.\d+(?:(?:-|\.\.)\d+\.\d+|\+|\*)?$')]
    [string] $Version,

    [ValidateSet('All', 'Upstream', 'Prepare', 'Finish', 'NuGet')]
    [string] $Check = 'All',

    [switch] $IncludeUnsupported,

    [switch] $Json
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module (Join-Path $PSScriptRoot 'Git.Common.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'GitHub.Common.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'Publishing.Common.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'AzureDevOps.Common.psm1') -Force

# LastLine is the newest auditable line (pending main line, else current main); open-ended selectors need it.
function Expand-ReleaseAuditVersions([string] $Selector, [string] $LastLine = '') {
    if ($Selector -match '^\d+\.\d+$') {
        return @($Selector)
    }
    if ($Selector -match '^(?<major>\d+)\.(?<minor>\d+)(?<kind>[+*])$') {
        $major = [int] $Matches.major
        $prefix = $Matches.minor
        $kind = $Matches.kind
        if ($LastLine -notmatch '^(?<lastMajor>\d+)\.(?<lastMinor>\d+)$') {
            throw 'An open-ended selector requires the current main line.'
        }
        $lastMajor = [int] $Matches.lastMajor
        $lastMinor = [int] $Matches.lastMinor
        if ($major -ne $lastMajor) {
            throw "An open-ended selector must use the current main major version $lastMajor."
        }
        $lines = if ($kind -eq '+') {
            if ([int] $prefix -gt $lastMinor) { @() } else { @([int] $prefix..$lastMinor) }
        } else {
            @(0..$lastMinor | Where-Object { "$_".StartsWith($prefix) })
        }
        if (!$lines.Count) {
            throw "$Selector selects no line up to the current main line $LastLine."
        }
        return @($lines | ForEach-Object { "$major.$_" })
    }
    if ($Selector -notmatch '^(?<major>\d+)\.(?<first>\d+)(?:-|\.\.)(?<endMajor>\d+)\.(?<last>\d+)$') {
        throw 'Version must be A.B, an inclusive A.B-A.C range, A.B+ or A.B*.'
    }
    $major = [int] $Matches.major
    $first = [int] $Matches.first
    $last = [int] $Matches.last
    if ($major -ne [int] $Matches.endMajor -or $first -gt $last) {
        throw 'A release range must be ascending and stay within one major version.'
    }
    return @($first..$last | ForEach-Object { "$major.$_" })
}

# Reads support.stable + support.preview; an empty result means the legacy "every 3.x+ line" rule.
function Get-ReleaseAuditSupportedLines([string] $Root) {
    $path = Join-Path $Root 'scripts/infra/docs/versions.json'
    $support = (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json).support
    if ($null -eq $support) {
        return @()
    }
    return @(@($support.stable) + @($support.preview) | Where-Object { $_ } | ForEach-Object { [string] $_ })
}

# Splits selected lines into audited and skipped-unsupported lines.
function Select-ReleaseAuditSupportedLines(
    [string[]] $Lines,
    [string[]] $SupportedLines,
    [string[]] $AlwaysKeep = @()
) {
    $audit = @()
    $skipped = @()
    foreach ($line in $Lines) {
        $supported = if ($SupportedLines.Count) {
            $line -in $SupportedLines
        } else {
            [int] ($line -split '\.')[0] -ge 3
        }
        if ($supported -or $line -in $AlwaysKeep) {
            $audit += $line
        } else {
            $skipped += $line
        }
    }
    return [pscustomobject] @{ Audit = $audit; Skipped = $skipped }
}

# Finds current main's line and the pending next line when origin has its skia-sync/mN branch.
function Get-ReleaseAuditMainLines([string] $Root) {
    $mainSha = Get-ResolvedGitCommit -Root $Root -Reference 'main'
    $info = Get-SkiaSharpReleaseInfoAtCommit -Root $Root -Commit $mainSha
    if ($info.Version -notmatch '^(?<major>\d+)\.(?<minor>\d+)\.') {
        throw "Could not read the current main line from $($info.Version)."
    }
    $major = [int] $Matches.major
    $minor = [int] $Matches.minor
    $pending = $null
    if ($minor -eq $info.SkiaMilestone) {
        $next = $info.SkiaMilestone + 1
        if (Get-RemoteBranchSha -Root $Root -Remote origin -Branch "skia-sync/m$next") {
            $pending = "$major.$next"
        }
    }
    return [pscustomobject] @{ Main = "$major.$minor"; Pending = $pending }
}

function Get-ReleaseAuditSections([string] $Check) {
    switch ($Check) {
        'Upstream' { return @('Upstream') }
        { $_ -in @('Finish', 'NuGet') } { return @('Release') }
        default { return @('Release', 'Readiness', 'Upstream') }
    }
}

function Get-SkiaSharpReleaseInfoAtCommit([string] $Root, [string] $Commit) {
    $versions = Get-GitFileText -Root $Root -Commit $Commit -Path 'scripts/VERSIONS.txt'
    $versionMatch = [regex]::Match(
        $versions,
        '(?m)^\s*SkiaSharp\s+nuget\s+(?<version>\d+\.\d+\.\d+(?:\.\d+)?)\s*$')
    $milestoneMatch = [regex]::Match(
        $versions,
        '(?m)^\s*libSkiaSharp\s+milestone\s+(?<milestone>\d+)\s*$')
    if (!$versionMatch.Success -or !$milestoneMatch.Success) {
        throw "Could not read the SkiaSharp NuGet version and Skia milestone at $Commit."
    }
    return [pscustomobject] @{
        Version = $versionMatch.Groups['version'].Value
        SkiaMilestone = [int] $milestoneMatch.Groups['milestone'].Value
    }
}

function Get-ReleaseBranches([string] $Root, [string] $Line) {
    $branches = Get-RemoteBranchMap `
        -Root $Root `
        -Remote origin `
        -Pattern "refs/heads/release/$Line.*"
    $result = foreach ($branch in $branches.Keys) {
        $identity = ConvertTo-ReleaseMilestone ($branch -replace '^release/')
        if ($identity -and $branch -match "^release/$([regex]::Escape($Line))\.") {
            [pscustomobject] @{
                Name = $branch
                Sha = $branches[$branch]
                Identity = $identity
            }
        }
    }
    return @($result)
}

function Get-ReleaseAuditPackages(
    [string] $Root,
    [string] $Line,
    [object[]] $Branches,
    [hashtable] $TagShas,
    [hashtable] $PackageBuilds
) {
    $cache = @{}
    $packages = @{}
    $exactVersionPattern = '^\d+\.\d+\.\d+(?:\.\d+)?(?:-(?:preview|rc)\.[1-9]\d*\.\d+(?:\.\d+)?)?$'
    $anchor = Get-NuGetVersionIndex -PackageId 'SkiaSharp' -Cache $cache
    foreach ($version in $anchor.Versions) {
        if ($version -notmatch "^$([regex]::Escape($Line))\.\d+(?:\.\d+)?(?:-(?:preview|rc)\.[1-9]\d*\.\d+(?:\.\d+)?)?$") {
            continue
        }
        $source = Get-NuGetPackageSource -PackageId 'SkiaSharp' -PackageVersion $version
        $commit = Get-ResolvedGitCommit -Root $Root -Reference $source.Commit
        $expected = Get-ReleaseExpectedPackages -Root $Root -Commit $commit -PublicVersion $version
        $packages[$version] = [pscustomobject] @{
            Version = $version; Branch = $source.Branch; Commit = $commit
            Publication = Get-NuGetPublication -ExpectedPackages $expected -Cache $cache
        }
    }

    $discoveryBranches = @($Branches)
    foreach ($tag in $TagShas.Keys) {
        $candidate = $tag -replace '^v'
        if ($candidate -notmatch $exactVersionPattern) { continue }
        $identity = Get-ReleaseIdentity $candidate
        if ($identity.Branch -notin $Branches.Name) {
            $discoveryBranches += [pscustomobject] @{
                Name = $identity.Branch
                Sha = Get-ResolvedGitCommit -Root $Root -Reference $TagShas[$tag]
                Identity = ConvertTo-ReleaseMilestone ($identity.Branch -replace '^release/')
            }
        }
    }
    if (!$anchor.Available -and !$discoveryBranches.Count) {
        throw "NuGet discovery unavailable for ${Line}: $($anchor.Message)"
    }
    foreach ($branch in $discoveryBranches | Sort-Object { $_.Identity.SortKey } -Descending) {
        $numeric = $branch.Identity.Numeric
        $expected = @(Get-ReleaseExpectedPackages -Root $Root -Commit $branch.Sha -PublicVersion $numeric)
        $candidates = @{}
        foreach ($package in $expected | Sort-Object { $_.Id -notlike 'SkiaSharp*' }, Id) {
            $index = Get-NuGetVersionIndex -PackageId $package.Id -Cache $cache
            foreach ($version in $index.Versions) {
                if ($version -ne $package.Version -and !$version.StartsWith("$($package.Version)-", [StringComparison]::OrdinalIgnoreCase)) {
                    continue
                }
                $candidate = "$numeric$($version.Substring($package.Version.Length))"
                if ($candidate -notmatch $exactVersionPattern) { continue }
                $identity = Get-ReleaseIdentity $candidate
                if ($identity.Branch -eq $branch.Name -and !$packages.ContainsKey($candidate) -and !$candidates.ContainsKey($candidate)) {
                    $candidates[$candidate] = [pscustomobject] @{ Id = $package.Id; Version = $version }
                }
            }
        }
        # Tags and exact-cut builds also identify candidates when no anchor was pushed.
        foreach ($tag in $TagShas.Keys) {
            $candidate = $tag -replace '^v'
            if ($candidate -notmatch $exactVersionPattern) { continue }
            $identity = Get-ReleaseIdentity $candidate
            if ($identity.Branch -eq $branch.Name -and !$packages.ContainsKey($candidate)) {
                if (!$candidates.ContainsKey($candidate)) { $candidates[$candidate] = $null }
            }
        }
        if (!$branch.Identity.Channel -and !$packages.ContainsKey($numeric) -and !$candidates.ContainsKey($numeric)) {
            $candidates[$numeric] = $null
        }
        $hasShipment = @($packages.Values | Where-Object {
            (Get-ReleaseIdentity $_.Version).Branch -eq $branch.Name
        }).Count -gt 0
        if (!$hasShipment) {
            $build = Get-ReleasePackageBuild -Branch $branch.Name -Commit $branch.Sha
            $PackageBuilds[$branch.Name] = $build
            $candidate = ([string] $build.BuildNumber -split '\+', 2)[0]
            if ($candidate) {
                $identity = Get-ReleaseIdentity $candidate
                if ($identity.Branch -ne $branch.Name) {
                    throw "Build #$($build.BuildId) version $candidate does not match $($branch.Name)."
                }
                $candidates[$candidate] = $null
            }
        }
        foreach ($candidate in $candidates.Keys | Sort-Object) {
            $evidence = $candidates[$candidate]
            $source = if ($evidence) {
                Get-NuGetPackageSource -PackageId $evidence.Id -PackageVersion $evidence.Version
            } else {
                [pscustomobject] @{
                    Branch = $branch.Name
                    Commit = if ($TagShas.ContainsKey("v$candidate")) { $TagShas["v$candidate"] } else { $branch.Sha }
                }
            }
            # A reused HarfBuzz version can belong to a different Skia release.
            if ($source.Branch -ne $branch.Name) {
                if ($evidence.Id -like 'SkiaSharp*') {
                    throw "$($evidence.Id) $($evidence.Version) names $($source.Branch), expected $($branch.Name)."
                }
                $buildVersion = ([string] $PackageBuilds[$branch.Name].BuildNumber -split '\+', 2)[0]
                if ($candidate -ne $numeric -and !$TagShas.ContainsKey("v$candidate") -and $candidate -ne $buildVersion) { continue }
                $source = [pscustomobject] @{
                    Branch = $branch.Name
                    Commit = if ($TagShas.ContainsKey("v$candidate")) { $TagShas["v$candidate"] } else { $branch.Sha }
                }
            }
            $commit = Get-ResolvedGitCommit -Root $Root -Reference $source.Commit
            $shipmentPackages = Get-ReleaseExpectedPackages -Root $Root -Commit $commit -PublicVersion $candidate
            $packages[$candidate] = [pscustomobject] @{
                Version = $candidate; Branch = $source.Branch; Commit = $commit
                Publication = Get-NuGetPublication -ExpectedPackages $shipmentPackages -Cache $cache
            }
        }
        if (!@($packages.Values | Where-Object {
            (Get-ReleaseIdentity $_.Version).Branch -eq $branch.Name
        }).Count) {
            $unavailable = @($expected | Where-Object { !$cache[$_.Id].Available })
            $branch | Add-Member -NotePropertyName Publication -NotePropertyValue ([pscustomobject] @{
                State = if ($unavailable.Count) { 'unavailable' } else { 'missing' }
                Available = !$unavailable.Count
                ExpectedCount = $expected.Count; PublishedCount = 0
                MissingPackages = @()
                UnavailablePackages = @($unavailable | ForEach-Object {
                    [pscustomobject] @{ Id = $_.Id; Message = $cache[$_.Id].Message }
                })
                Message = 'No exact shipment version was discovered; no Finish recommendation is possible.'
            })
        }
    }
    return @($packages.Values | Sort-Object Version)
}

function Get-ReleaseLinePullRequests([string] $Line, [switch] $IncludeMain) {
    $pages = Invoke-GitHubJsonWithRetry -Arguments @(
        'api', '--paginate', '--slurp', "repos/$ReleaseRepository/pulls?state=open&per_page=100"
    )
    return @(foreach ($pr in Expand-GitHubPages $pages) {
        if ($pr.base.ref.StartsWith("release/$Line.", [StringComparison]::Ordinal) -or
            ($IncludeMain -and $pr.base.ref -eq 'main')) {
            [pscustomobject] @{
                Number = $pr.number
                Title = $pr.title
                Url = $pr.html_url
                BaseBranch = $pr.base.ref
                HeadBranch = $pr.head.ref
                IsDraft = [bool] $pr.draft
            }
        }
    })
}

function Get-MaintenanceUniqueCommits(
    [string] $Root,
    [string] $MaintenanceSha,
    [string] $ReleaseSha
) {
    if (!$MaintenanceSha -or !$ReleaseSha) {
        return @()
    }
    $output = (Invoke-Git -Root $Root -Arguments @(
        'log', '--cherry-pick', '--right-only', '--no-merges',
        '--format=%H%x1f%s', "$ReleaseSha...$MaintenanceSha"
    )).Output
    $commits = foreach ($line in @($output -split "`r?`n" | Where-Object { $_ })) {
        $parts = $line -split [char] 0x1f, 2
        if ($parts.Count -eq 2) {
            [pscustomobject] @{ Sha = $parts[0]; Subject = $parts[1] }
        }
    }
    return @($commits)
}

function Test-AutomaticVersionBump([string] $Root, [pscustomobject] $Commit) {
    if (!$Commit -or !$Commit.Subject.StartsWith('Bump to the next version (', [StringComparison]::Ordinal)) {
        return $false
    }
    $paths = @(
        (Invoke-Git -Root $Root -Arguments @(
            'diff-tree', '--no-commit-id', '--name-only', '-r', $Commit.Sha
        )).Output -split "`r?`n" | Where-Object { $_ }
    )
    return @($paths | Sort-Object) -join "`n" -eq @(
        'scripts/VERSIONS.txt'
        'scripts/azure-templates-variables.yml'
    ) -join "`n"
}

function Get-MaintenanceDelta(
    [string] $Root,
    [string] $MaintenanceSha,
    [string] $ReleaseSha
) {
    $commits = @(Get-MaintenanceUniqueCommits -Root $Root -MaintenanceSha $MaintenanceSha -ReleaseSha $ReleaseSha)
    $ignoredBump = @($commits | Where-Object {
        Test-AutomaticVersionBump -Root $Root -Commit $_
    } | Select-Object -First 1)
    $queued = @($commits | Where-Object { $_ -notin $ignoredBump })
    return [pscustomobject] @{
        Commits = $commits
        Queued = $queued
        VersionBumpOnly = $commits.Count -eq 1 -and $ignoredBump.Count -eq 1
        Text = if (!$commits.Count) {
            'none'
        } elseif ($commits.Count -eq 1 -and $ignoredBump.Count -eq 1) {
            'version bump only'
        } else {
            "$($queued.Count) queued release commit$(if ($queued.Count -eq 1) { '' } else { 's' })"
        }
    }
}

function Get-NextReleaseIdentity(
    [string] $Line,
    [pscustomobject] $Latest,
    [string] $MaintenanceVersion
) {
    if (!$Latest) {
        return "$Line.0-preview.1"
    }
    $identity = $Latest.Identity
    if ($identity.Channel -eq 'preview') {
        if ($identity.Title -match '-preview\.1$') {
            return "$($identity.Numeric)-preview.2"
        }
        return "$($identity.Numeric)-rc.1"
    }
    if ($identity.Channel -eq 'rc') {
        return "$($identity.Numeric)-stable"
    }
    if ($MaintenanceVersion -match "^$([regex]::Escape($Line))\.\d+(?:\.\d+)?$") {
        return "$MaintenanceVersion-stable"
    }
    return $null
}

function Get-ExpectedSyncBranch(
    [pscustomobject] $Maintenance,
    [int] $TargetMilestone = 0
) {
    if (!$Maintenance) {
        return $null
    }
    if ($Maintenance.Branch -eq 'main') {
        $milestone = if ($TargetMilestone -gt 0) {
            $TargetMilestone
        } else {
            [int] $Maintenance.SkiaMilestone
        }
        if ($milestone -lt 1) {
            throw 'The current main line does not have a valid Skia milestone.'
        }
        return "skia-sync/m$milestone"
    }
    if ($Maintenance.Branch -match '^release/\d+\.\d+\.x$') {
        return "skia-sync/$($Maintenance.Branch.Replace('/', '-'))"
    }
    return $null
}

function Get-SkiaSyncTopology(
    [pscustomobject] $Maintenance,
    [int] $TargetMilestone = 0
) {
    $milestone = if ($TargetMilestone -gt 0) {
        $TargetMilestone
    } else {
        [int] $Maintenance.SkiaMilestone
    }
    $syncBranch = Get-ExpectedSyncBranch `
        -Maintenance $Maintenance `
        -TargetMilestone $milestone
    if (!$syncBranch) {
        return $null
    }
    return [pscustomobject] @{
        Milestone = $milestone
        UpstreamRef = "chrome/m$milestone"
        ParentBaseBranch = $Maintenance.Branch
        SkiaBaseBranch = if ($Maintenance.Branch -eq 'main') {
            'skiasharp'
        } else {
            $Maintenance.Branch
        }
        SyncBranch = $syncBranch
    }
}

# Finds a main-line sync pair that remained open after its milestone moved to a servicing branch.
function Get-LegacyTransitionSyncSelection([pscustomobject] $Maintenance) {
    if (
        !$Maintenance -or
        $Maintenance.Branch -notmatch '^release/\d+\.\d+\.x$' -or
        [int] $Maintenance.SkiaMilestone -lt 1
    ) {
        return $null
    }

    $milestone = [int] $Maintenance.SkiaMilestone
    $headBranch = "skia-sync/m$milestone"
    $parentPullRequests = @(
        Get-GitHubOpenPullRequests `
            -Repository $ReleaseRepository `
            -Head $headBranch `
            -Base $Maintenance.Branch
        Get-GitHubOpenPullRequests `
            -Repository $ReleaseRepository `
            -Head $headBranch `
            -Base main
    )
    $nativePullRequests = @(
        Get-GitHubOpenPullRequests `
            -Repository 'dotnet/skia' `
            -Head $headBranch `
            -Base $Maintenance.Branch
        Get-GitHubOpenPullRequests `
            -Repository 'dotnet/skia' `
            -Head $headBranch `
            -Base skiasharp
    )
    if (!$parentPullRequests.Count -and !$nativePullRequests.Count) {
        return $null
    }

    return [pscustomobject] @{
        Topology = [pscustomobject] @{
            Milestone = $milestone
            UpstreamRef = "chrome/m$milestone"
            ParentBaseBranch = $Maintenance.Branch
            SkiaBaseBranch = $Maintenance.Branch
            SyncBranch = $headBranch
        }
        ParentPullRequests = $parentPullRequests
        NativePullRequests = $nativePullRequests
    }
}

function Get-LegacyTransitionIncomingPullRequest(
    [pscustomobject] $Maintenance,
    [pscustomobject] $Selection,
    [string] $SyncBranchSha,
    [string] $SkiaSyncBranchSha,
    [string] $ParentSkiaSha,
    [string] $ParentSyncSkiaSha
) {
    if (!$Selection) {
        return $null
    }
    $incoming = Get-IncomingReleasePullRequest `
        -Maintenance $Maintenance `
        -SyncBranchSha $SyncBranchSha `
        -PullRequests $Selection.ParentPullRequests `
        -Topology $Selection.Topology `
        -SkiaSyncBranchSha $SkiaSyncBranchSha `
        -ParentSkiaSha $ParentSkiaSha `
        -ParentSyncSkiaSha $ParentSyncSkiaSha
    if (!$incoming) {
        return $null
    }

    $wrongParentBases = @(
        $Selection.ParentPullRequests |
            Where-Object { [string] $_.baseRefName -ne $Maintenance.Branch } |
            ForEach-Object { "SkiaSharp PR #$($_.number) targets $($_.baseRefName)" }
    )
    $wrongNativeBases = @(
        $Selection.NativePullRequests |
            Where-Object { [string] $_.baseRefName -ne $Maintenance.Branch } |
            ForEach-Object { "dotnet/skia PR #$($_.number) targets $($_.baseRefName)" }
    )
    $wrongBases = @($wrongParentBases) + @($wrongNativeBases)
    if ($wrongBases.Count) {
        $existingDetail = [string] $incoming.Message
        $incoming.State = 'inconsistent'
        $incoming.BlocksRelease = $true
        $incoming.Message = (
            "Pre-transition m$($Maintenance.SkiaMilestone) sync remains open after the line moved " +
            "to $($Maintenance.Branch): $($wrongBases -join '; '). Retarget the reciprocal PR pair " +
            "to $($Maintenance.Branch), or close it if the changes are already integrated." +
            $(if ($existingDetail) { " $existingDetail" } else { '' }))
    }
    return $incoming
}

function Select-IncomingReleasePullRequest(
    [pscustomobject] $Expected,
    [pscustomobject] $Legacy
) {
    if ($Legacy -and $Legacy.State -eq 'inconsistent' -and $Legacy.BlocksRelease) {
        return $Legacy
    }
    if ($Expected) {
        return $Expected
    }
    return $Legacy
}

function Get-PendingMainMilestone(
    [string] $Line,
    [string] $MainSha,
    [pscustomobject] $MainReleaseInfo
) {
    $lineMatch = [regex]::Match($Line, '^(?<major>\d+)\.(?<minor>\d+)$')
    $versionMatch = [regex]::Match(
        [string] $MainReleaseInfo.Version,
        '^(?<major>\d+)\.(?<minor>\d+)\.')
    if (!$lineMatch.Success -or !$versionMatch.Success) {
        return $null
    }
    $requestedMajor = [int] $lineMatch.Groups['major'].Value
    $requestedMinor = [int] $lineMatch.Groups['minor'].Value
    $mainMajor = [int] $versionMatch.Groups['major'].Value
    $mainMinor = [int] $versionMatch.Groups['minor'].Value
    $mainMilestone = [int] $MainReleaseInfo.SkiaMilestone
    if (
        $requestedMajor -ne $mainMajor -or
        $mainMinor -ne $mainMilestone -or
        $requestedMinor -ne ($mainMinor + 1) -or
        $requestedMinor -ne ($mainMilestone + 1)
    ) {
        return $null
    }
    return [pscustomobject] @{
        Line = $Line
        Milestone = $requestedMinor
        BaseBranch = 'main'
        BaseSha = $MainSha
        CurrentVersion = $MainReleaseInfo.Version
        CurrentMilestone = $mainMilestone
    }
}

function Get-SkiaUpstreamStatus(
    [string] $Root,
    [pscustomobject] $Maintenance,
    [pscustomobject] $Topology = $null
) {
    $topology = if ($Topology) {
        $Topology
    } else {
        Get-SkiaSyncTopology -Maintenance $Maintenance
    }
    if (!$topology) {
        return $null
    }
    $parentSkiaSha = Get-GitTreeEntrySha `
        -Root $Root `
        -Commit $Maintenance.Sha `
        -Path 'externals/skia'
    $upstreamSha = Get-RemoteBranchSha `
        -Root $Root `
        -Remote 'https://github.com/google/skia.git' `
        -Branch $topology.UpstreamRef
    $skiaBranches = Get-RemoteBranchShas `
        -Root $Root `
        -Remote 'https://github.com/dotnet/skia.git' `
        -Branches @($topology.SkiaBaseBranch, $topology.SyncBranch)
    $skiaBaseSha = $skiaBranches[$topology.SkiaBaseBranch]
    $syncBranchSha = $skiaBranches[$topology.SyncBranch]
    $compareRef = if ($syncBranchSha) {
        $topology.SyncBranch
    } else {
        $topology.SkiaBaseBranch
    }
    $compareSha = if ($syncBranchSha) { $syncBranchSha } else { $skiaBaseSha }

    if (!$upstreamSha) {
        return [pscustomobject] @{
            Milestone = $topology.Milestone
            UpstreamRef = $topology.UpstreamRef
            UpstreamSha = ''
            ParentBaseBranch = $topology.ParentBaseBranch
            ParentSkiaSha = $parentSkiaSha
            SkiaBaseBranch = $topology.SkiaBaseBranch
            SkiaBaseSha = $skiaBaseSha
            SyncBranch = $topology.SyncBranch
            SyncBranchSha = $syncBranchSha
            CompareRef = $compareRef
            CompareSha = $compareSha
            BehindBy = $null
            HasChanges = $false
            State = 'inconsistent'
            BlocksRelease = $true
            Message = "google/skia branch $($topology.UpstreamRef) does not exist."
        }
    }
    if (!$skiaBaseSha) {
        return [pscustomobject] @{
            Milestone = $topology.Milestone
            UpstreamRef = $topology.UpstreamRef
            UpstreamSha = $upstreamSha
            ParentBaseBranch = $topology.ParentBaseBranch
            ParentSkiaSha = $parentSkiaSha
            SkiaBaseBranch = $topology.SkiaBaseBranch
            SkiaBaseSha = ''
            SyncBranch = $topology.SyncBranch
            SyncBranchSha = $syncBranchSha
            CompareRef = $compareRef
            CompareSha = $compareSha
            BehindBy = $null
            HasChanges = $false
            State = 'inconsistent'
            BlocksRelease = $true
            Message = "dotnet/skia base branch $($topology.SkiaBaseBranch) does not exist."
        }
    }

    $comparison = Get-GitHubComparison `
        -Repository 'dotnet/skia' `
        -Base $upstreamSha `
        -Head $compareRef
    if ($null -eq $comparison -or $null -eq $comparison.behind_by) {
        throw "GitHub comparison for $($topology.UpstreamRef)...$compareRef did not report behind_by."
    }
    $behindBy = [int] $comparison.behind_by
    return [pscustomobject] @{
        Milestone = $topology.Milestone
        UpstreamRef = $topology.UpstreamRef
        UpstreamSha = $upstreamSha
        ParentBaseBranch = $topology.ParentBaseBranch
        ParentSkiaSha = $parentSkiaSha
        SkiaBaseBranch = $topology.SkiaBaseBranch
        SkiaBaseSha = $skiaBaseSha
        SyncBranch = $topology.SyncBranch
        SyncBranchSha = $syncBranchSha
        CompareRef = $compareRef
        CompareSha = $compareSha
        BehindBy = $behindBy
        HasChanges = $behindBy -gt 0
        State = if ($behindBy -gt 0) { 'changes available' } else { 'current' }
        BlocksRelease = $behindBy -gt 0
        Message = ''
    }
}

function Get-IncomingReleasePullRequest(
    [pscustomobject] $Maintenance,
    [string] $SyncBranchSha,
    [object[]] $PullRequests,
    [pscustomobject] $Topology = $null,
    [string] $SkiaSyncBranchSha = '',
    [string] $ParentSkiaSha = '',
    [string] $ParentSyncSkiaSha = ''
) {
    if (!$Maintenance) {
        return $null
    }
    $headBranch = if ($Topology) {
        $Topology.SyncBranch
    } else {
        Get-ExpectedSyncBranch -Maintenance $Maintenance
    }
    if (!$headBranch) {
        return $null
    }
    $pullRequests = @($PullRequests | Where-Object { $null -ne $_ })
    if (!$SyncBranchSha -and !$pullRequests.Count) {
        if ($SkiaSyncBranchSha -and $SkiaSyncBranchSha -ne $ParentSkiaSha) {
            return [pscustomobject] @{
                Number = $null
                Title = ''
                Url = ''
                HeadBranch = $headBranch
                HeadSha = ''
                BaseBranch = $Maintenance.Branch
                BaseSha = $Maintenance.Sha
                IsDraft = $false
                MergeState = 'UNKNOWN'
                State = 'inconsistent'
                BlocksRelease = $true
                Message = "dotnet/skia branch $headBranch is at $SkiaSyncBranchSha, but " +
                    "$($Maintenance.Branch) points to $ParentSkiaSha and no SkiaSharp sync branch or pull request exists."
            }
        }
        return $null
    }
    if ($pullRequests.Count -ne 1) {
        $message = if ($pullRequests.Count) {
            "$($pullRequests.Count) open pull requests use $headBranch -> $($Maintenance.Branch)."
        } else {
            "$headBranch exists at $SyncBranchSha without an open pull request to $($Maintenance.Branch)."
        }
        return [pscustomobject] @{
            Number = $null
            Title = ''
            Url = ''
            HeadBranch = $headBranch
            HeadSha = $SyncBranchSha
            BaseBranch = $Maintenance.Branch
            BaseSha = $Maintenance.Sha
            IsDraft = $false
            MergeState = 'UNKNOWN'
            State = 'inconsistent'
            BlocksRelease = $true
            Message = $message
        }
    }

    $pullRequest = $pullRequests[0]
    $issues = [Collections.Generic.List[string]]::new()
    if (!$SyncBranchSha) {
        $issues.Add("$headBranch does not exist on origin.")
    } elseif ([string] $pullRequest.headRefOid -ne $SyncBranchSha) {
        $issues.Add("PR head $($pullRequest.headRefOid) does not match $headBranch at $SyncBranchSha.")
    } elseif ($SkiaSyncBranchSha -and $ParentSyncSkiaSha -ne $SkiaSyncBranchSha) {
        $issues.Add(
            "Parent sync branch points to dotnet/skia $ParentSyncSkiaSha, " +
            "expected $SkiaSyncBranchSha.")
    }
    if ([string] $pullRequest.baseRefName -ne $Maintenance.Branch) {
        $issues.Add("PR targets $($pullRequest.baseRefName), expected $($Maintenance.Branch).")
    }
    $isDraft = [bool] $pullRequest.isDraft
    return [pscustomobject] @{
        Number = [int] $pullRequest.number
        Title = [string] $pullRequest.title
        Url = [string] $pullRequest.url
        HeadBranch = [string] $pullRequest.headRefName
        HeadSha = [string] $pullRequest.headRefOid
        BaseBranch = [string] $pullRequest.baseRefName
        BaseSha = [string] $pullRequest.baseRefOid
        IsDraft = $isDraft
        MergeState = [string] $pullRequest.mergeStateStatus
        State = if ($issues.Count) { 'inconsistent' } elseif ($isDraft) { 'draft' } else { 'open' }
        BlocksRelease = $issues.Count -gt 0 -or !$isDraft
        Message = $issues -join ' '
    }
}

function New-ReleaseAuditAction([string] $Kind, [string] $Message, [string] $Command = '') {
    return [pscustomobject] @{
        Kind = $Kind
        Message = $Message
        Command = $Command
    }
}

function Format-ReleasePackageBuild([pscustomobject] $Build, [switch] $HideBar, [switch] $Compact) {
    if (!$Build) {
        return 'not checked'
    }
    if (!$Build.Available) {
        return 'unavailable'
    }
    if (!$Build.BuildId) {
        return 'not built'
    }
    $result = switch ($Build.State) {
        'green' { 'succeeded' }
        'partial' { if ($Compact) { 'partial' } else { 'partially succeeded - review required' } }
        default { $Build.State }
    }
    $summary = "#$($Build.BuildId) $result"
    if ($Build.BarId -and !$HideBar) {
        $summary += "$(if ($Compact) { "`n" } else { ' / ' })BAR $($Build.BarId)"
    }
    if ($Build.NewerBuilds -and !$Compact) {
        $newer = @($Build.NewerBuilds | ForEach-Object {
            "#$($_.BuildId) $($_.State)"
        }) -join ', '
        $summary += " (newer $newer)"
    }
    return $summary
}

function New-ReleasePackageBuildAction(
    [pscustomobject] $Build,
    [string] $Purpose
) {
    if (!$Build -or !$Build.Available) {
        $message = if ($Build) { $Build.Message } else { 'The build was not checked.' }
        return New-ReleaseAuditAction `
            -Kind 'build-unavailable' `
            -Message "Internal package build check for $Purpose is unavailable: $message"
    }
    if ($Build.State -eq 'running') {
        return New-ReleaseAuditAction `
            -Kind 'wait-build' `
            -Message "Wait for skiasharp-package build #$($Build.BuildId) for $Purpose to complete: $($Build.Url)"
    }
    if ($Build.State -eq 'not built') {
        return New-ReleaseAuditAction `
            -Kind 'build' `
            -Message "Build $Purpose with skiasharp-package; no exact-tip build exists for $($Build.Branch)@$($Build.Commit)."
    }
    if ($Build.State -eq 'partial' -and $Build.BarId) {
        return New-ReleaseAuditAction `
            -Kind 'review-build' `
            -Message "Review the partially succeeded skiasharp-package build for ${Purpose}: $($Build.Message) $($Build.Url)"
    }
    $message = "Fix or rerun skiasharp-package for ${Purpose}: $($Build.Message) $($Build.Url)"
    return New-ReleaseAuditAction `
        -Kind 'fix-build' `
        -Message $message.Trim()
}

function Get-ReleaseAuditState(
    [string] $Line,
    [pscustomobject] $Maintenance,
    [object[]] $Branches,
    [object[]] $Packages,
    [hashtable] $TagShas,
    [hashtable] $GitHubReleases,
    [pscustomobject] $Delta,
    [pscustomobject] $IncomingPullRequest = $null,
    [pscustomobject] $UpstreamSync = $null,
    [pscustomobject] $PendingMilestone = $null,
    [hashtable] $PackageBuilds = $null,
    [object[]] $OpenPullRequests = $null,
    [string] $Check = 'All'
) {
    $Sections = @(Get-ReleaseAuditSections $Check)
    $checkRelease = 'Release' -in $Sections
    $checkReadiness = 'Readiness' -in $Sections
    $checkUpstream = 'Upstream' -in $Sections
    $specific = @($Branches | Where-Object {
        $_.Name -match "^release/$([regex]::Escape($Line))\.\d+(?:\.\d+)?(?:-(?:preview|rc)\.[1-9]\d*)?$"
    } | Sort-Object { $_.Identity.SortKey })
    $latest = $specific | Select-Object -Last 1
    $actions = [Collections.Generic.List[object]]::new()
    $rows = [Collections.Generic.List[object]]::new()
    $publicByBranch = @{}
    $buildChecksEnabled = $null -ne $PackageBuilds

    if (!$checkRelease) { $Packages = @() }
    $reportedBranches = if ($checkRelease) { $specific } else { @() }
    foreach ($package in @($Packages | Sort-Object Version)) {
        $release = Get-ReleaseIdentity $package.Version
        if (!$publicByBranch.ContainsKey($release.Branch)) {
            $publicByBranch[$release.Branch] = [Collections.Generic.List[object]]::new()
        }
        $publicByBranch[$release.Branch].Add([pscustomobject] @{
            Package = $package
            Release = $release
        })
    }

    foreach ($branch in $reportedBranches) {
        $shipments = if ($publicByBranch.ContainsKey($branch.Name)) {
            @($publicByBranch[$branch.Name])
        } else {
            @()
        }
        if (!$shipments.Count) {
            $branchBuild = if ($buildChecksEnabled) { $PackageBuilds[$branch.Name] } else { $null }
            $state = if ($Check -eq 'NuGet') {
                "$($branch.Publication.State) publication"
            } elseif ($branch.Publication.State -eq 'unavailable') {
                'publication unavailable'
            } elseif ($branch -eq $latest) { 'publish release branch' } else { 'superseded' }
            $action = if ($Check -eq 'NuGet') {
                'Check exact publication version'
            } elseif ($branch -ne $latest) {
                '-'
            } elseif ($branch.Publication.State -eq 'unavailable') {
                'Restore publication checks'
            } elseif (!$buildChecksEnabled -or ($branchBuild -and $branchBuild.Ready)) {
                'Publish release branch'
            } elseif ($branchBuild -and $branchBuild.State -eq 'running') {
                'Wait for package build'
            } elseif ($branchBuild -and $branchBuild.State -eq 'partial' -and $branchBuild.BarId) {
                'Review package build'
            } else {
                'Fix package build'
            }
            $rows.Add([pscustomobject] @{
                Identity = $branch.Identity.Title
                Branch = $branch.Name
                BranchSha = $branch.Sha
                NuGet = '-'
                SourceBranch = '-'
                SourceCommit = '-'
                PackageBuild = $branchBuild
                Publication = $branch.Publication
                Tag = '-'
                GitHubRelease = '-'
                State = $state
                Action = $action
            })
            continue
        }

        foreach ($shipment in $shipments) {
            $package = $shipment.Package
            $release = $shipment.Release
            $tag = $release.Tag
            $tagSha = $TagShas[$tag]
            $githubRelease = $GitHubReleases[$tag]
            $sourceMatches = $package.Branch -eq $branch.Name -and $package.Commit -eq $branch.Sha
            $releaseConsistent = $githubRelease -and
                $githubRelease.tagName -eq $tag -and
                ([bool] $githubRelease.isPrerelease) -eq ([bool] $release.IsPrerelease)
            $needsFinish = $Check -ne 'NuGet' -and (!$tagSha -or $tagSha -ne $package.Commit -or !$releaseConsistent)
            $publication = $package.Publication
            $complete = $publication.State -eq 'complete'
            $superseded = $publication.State -eq 'missing' -and $branch -ne $latest -and !$tagSha
            $branchBuild = if ($buildChecksEnabled) { $PackageBuilds[$branch.Name] } else { $null }
            $state = if ($Check -eq 'NuGet') {
                "$($publication.State) publication"
            } elseif ($superseded) {
                'superseded'
            } elseif (!$complete) {
                "$($publication.State) publication"
            } elseif ($needsFinish) {
                'finish shipment'
            } elseif (!$sourceMatches) {
                'public source differs from branch'
            } else {
                'finished'
            }
            $action = if ($superseded) {
                '-'
            } elseif (!$complete) {
                if ($publication.State -eq 'unavailable') { 'Restore publication checks' } else { 'Complete existing shipment' }
            } elseif ($needsFinish) {
                'Finish shipment'
            } elseif (!$sourceMatches) {
                'Investigate provenance'
            } else {
                '-'
            }
            $rows.Add([pscustomobject] @{
                Identity = $release.Branch -replace '^release/'
                Branch = $branch.Name
                BranchSha = $branch.Sha
                NuGet = $package.Version
                SourceBranch = $package.Branch
                SourceCommit = $package.Commit
                PackageBuild = if (!$complete) { $branchBuild } else { $null }
                Publication = $publication
                Tag = if ($Check -eq 'NuGet') { $null } elseif ($tagSha) { "$tag@$($tagSha.Substring(0, 12))" } else { "$tag (missing)" }
                GitHubRelease = if ($Check -eq 'NuGet') { $null } elseif ($githubRelease) { if ($releaseConsistent) { 'present' } else { 'inconsistent' } } else { 'missing' }
                State = $state
                Action = $action
            })
            if ($superseded -and $Check -ne 'NuGet') {
                continue
            } elseif ($Check -eq 'NuGet' -and !$complete) {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind $(if ($publication.State -eq 'unavailable') { 'publication-unavailable' } else { 'verify-publication' }) `
                    -Message "$($package.Version): $($publication.State), $($publication.PublishedCount)/$($publication.ExpectedCount) expected packages public."))
            } elseif ($publication.State -eq 'missing' -and $branch -eq $latest) {
                if (!$buildChecksEnabled -or ($branchBuild -and $branchBuild.Ready)) {
                    $actions.Add((New-ReleaseAuditAction -Kind 'publish' `
                        -Message "No packages from $($package.Version) are public. Verify the exact producing Build/Tests and BAR for $($branch.Name)@$($branch.Sha), check the existing publication run, then publish this existing shipment."))
                } else {
                    $actions.Add((New-ReleasePackageBuildAction -Build $branchBuild -Purpose $branch.Name))
                }
            } elseif (!$complete) {
                $kind = if ($publication.State -eq 'unavailable') { 'publication-unavailable' } else { 'complete-publication' }
                $actions.Add((New-ReleaseAuditAction -Kind $kind `
                    -Message "$action $($package.Version) from $($package.Branch)@$($package.Commit): $($publication.State), $($publication.PublishedCount)/$($publication.ExpectedCount) packages public. Investigate the existing producing BAR/publication run; do not prepare a replacement or Finish."))
            } elseif ($needsFinish) {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'finish' `
                    -Message "Finish public shipment $($package.Version)." `
                    -Command "pwsh ./scripts/infra/publishing/finish-release.ps1 -Version $($package.Version) -Mode DryRun"))
            }
            if (!$sourceMatches) {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'investigate' `
                    -Message "Investigate public shipment $($package.Version): NuGet names $($package.Branch)@$($package.Commit), but $($branch.Name) is at $($branch.Sha)."))
            }
        }
    }

    foreach ($branchName in $publicByBranch.Keys | Where-Object { $_ -notin $specific.Name }) {
        foreach ($shipment in $publicByBranch[$branchName]) {
            $package = $shipment.Package
            $release = $shipment.Release
            $tagSha = $TagShas[$release.Tag]
            $githubRelease = $GitHubReleases[$release.Tag]
            $releaseConsistent = $githubRelease -and $tagSha -eq $package.Commit -and
                ([bool] $githubRelease.isPrerelease) -eq ([bool] $release.IsPrerelease)
            $needsFinish = $Check -ne 'NuGet' -and (!$tagSha -or !$releaseConsistent)
            $publication = $package.Publication
            $complete = $publication.State -eq 'complete'
            $rows.Add([pscustomobject] @{
                Identity = $release.Branch -replace '^release/'
                Branch = $branchName
                BranchSha = '-'
                NuGet = $package.Version
                SourceBranch = $package.Branch
                SourceCommit = $package.Commit
                PackageBuild = $null
                Publication = $publication
                Tag = if ($Check -eq 'NuGet') { $null } elseif ($tagSha) { "$($release.Tag)@$($tagSha.Substring(0, 12))" } else { "$($release.Tag) (missing)" }
                GitHubRelease = if ($Check -eq 'NuGet') { $null } elseif ($githubRelease) { if ($releaseConsistent) { 'present' } else { 'inconsistent' } } else { 'missing' }
                State = if (!$complete -or $Check -eq 'NuGet') { "$($publication.State) publication" } elseif ($needsFinish) { 'finish shipment' } else { 'finished branch unavailable' }
                Action = if (!$complete) { 'Investigate publication' } elseif ($Check -eq 'NuGet') { '-' } elseif ($needsFinish) { 'Finish shipment' } else { 'Investigate branch' }
            })
            if ($Check -eq 'NuGet') {
                if (!$complete) {
                    $actions.Add((New-ReleaseAuditAction -Kind 'verify-publication' `
                        -Message "$($package.Version): $($publication.State), $($publication.PublishedCount)/$($publication.ExpectedCount) expected packages public."))
                }
            } elseif (!$complete) {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind $(if ($publication.State -eq 'unavailable') { 'publication-unavailable' } else { 'complete-publication' }) `
                    -Message "Investigate $($publication.State) publication $($package.Version): $($publication.PublishedCount)/$($publication.ExpectedCount) packages public; complete the existing shipment before Finish."))
            } elseif ($needsFinish) {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'finish' `
                    -Message "Finish public shipment $($package.Version)." `
                    -Command "pwsh ./scripts/infra/publishing/finish-release.ps1 -Version $($package.Version) -Mode DryRun"))
            }
            if ($Check -ne 'NuGet') {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'investigate' `
                    -Message "Investigate public shipment $($package.Version): source branch $branchName is not available."))
            }
        }
    }

    $latestShipments = if ($latest -and $publicByBranch.ContainsKey($latest.Name)) {
        @($publicByBranch[$latest.Name])
    } else {
        @()
    }
    $latestPublic = if ($latestShipments.Count) {
        @($latestShipments | Where-Object {
            $_.Package.Branch -eq $latest.Name -and $_.Package.Commit -eq $latest.Sha -and
                $_.Package.Publication.State -eq 'complete'
        })
    } else {
        @()
    }
    $latestFinished = $latestPublic.Count -gt 0 -and !@($rows | Where-Object {
        $_.Branch -eq $latest.Name -and $_.State -eq 'finish shipment'
    }).Count
    $latestBuild = if ($buildChecksEnabled -and $latest) {
        $PackageBuilds[$latest.Name]
    } else {
        $null
    }
    if ($checkRelease -and $latest -and !$latestShipments.Count -and $Check -eq 'NuGet') {
        $actions.Add((New-ReleaseAuditAction -Kind 'verify-publication' `
            -Message "No exact public shipment version discovered for $($latest.Name)."))
    } elseif ($checkRelease -and $latest -and !$latestShipments.Count) {
        if ($latest.Publication.State -eq 'unavailable') {
            $actions.Add((New-ReleaseAuditAction -Kind 'publication-unavailable' `
                -Message "Restore publication checks for $($latest.Name) before recommending publication or Finish."))
        } elseif (!$buildChecksEnabled -or ($latestBuild -and $latestBuild.Ready)) {
            $buildEvidence = if ($latestBuild) {
                " Exact-tip build #$($latestBuild.BuildId) succeeded with BAR $($latestBuild.BarId).$(if ($latestBuild.Message) { " $($latestBuild.Message)" })"
            } else {
                ''
            }
            $actions.Add((New-ReleaseAuditAction `
                -Kind 'publish' `
                -Message "Publish packages from $($latest.Name) through the protected BAR-to-NuGet process.$buildEvidence Verify the matching producing Build/Tests runs and BAR before publication."))
        } else {
            $actions.Add((New-ReleasePackageBuildAction `
                -Build $latestBuild `
                -Purpose $latest.Name))
        }
    }
    if ($checkUpstream) {
        if ($UpstreamSync -and $UpstreamSync.BlocksRelease) {
            if ($UpstreamSync.HasChanges) {
                $count = [int] $UpstreamSync.BehindBy
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'sync-skia' `
                    -Message "Sync $count newer upstream Skia commit$(if ($count -eq 1) { '' } else { 's' }) from $($UpstreamSync.UpstreamRef) into $($UpstreamSync.ParentBaseBranch) before its next release cut." `
                    -Command "gh workflow run auto-skia-sync.lock.yml --repo $ReleaseRepository --ref main -f target=$($UpstreamSync.Milestone)"))
            } else {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'investigate-upstream' `
                    -Message "Investigate upstream Skia state: $($UpstreamSync.Message)"))
            }
        }
        if ($IncomingPullRequest -and $IncomingPullRequest.BlocksRelease) {
            if ($IncomingPullRequest.Number -and $IncomingPullRequest.State -ne 'inconsistent') {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'merge-sync' `
                    -Message "Review and merge incoming Skia sync PR #$($IncomingPullRequest.Number): $($IncomingPullRequest.Title)." `
                    -Command "gh pr view $($IncomingPullRequest.Number) --repo $ReleaseRepository --web"))
            } else {
                $message = if ($IncomingPullRequest.Number) {
                    "Investigate incoming maintenance PR #$($IncomingPullRequest.Number): $($IncomingPullRequest.Message)"
                } else {
                    $IncomingPullRequest.Message
                }
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'investigate-sync' `
                    -Message $message))
            }
        } elseif ($PendingMilestone -and $IncomingPullRequest) {
            $actions.Add((New-ReleaseAuditAction `
                -Kind 'review-sync' `
                -Message "Complete incoming milestone PR #$($IncomingPullRequest.Number) before $($PendingMilestone.Line) becomes the active main line: $($IncomingPullRequest.Title)." `
                -Command "gh pr view $($IncomingPullRequest.Number) --repo $ReleaseRepository --web"))
        } elseif ($IncomingPullRequest -and $IncomingPullRequest.State -eq 'draft') {
            $actions.Add((New-ReleaseAuditAction `
                -Kind 'review-sync' `
                -Message "Review draft Skia sync PR #$($IncomingPullRequest.Number) before it can be merged: $($IncomingPullRequest.Title)." `
                -Command "gh pr view $($IncomingPullRequest.Number) --repo $ReleaseRepository --web"))
        } elseif (
            $PendingMilestone -and
            $UpstreamSync -and
            $UpstreamSync.State -eq 'current'
        ) {
            $actions.Add((New-ReleaseAuditAction `
                -Kind 'investigate-sync' `
                -Message "$($UpstreamSync.UpstreamRef) is synchronized in dotnet/skia, but no SkiaSharp pull request is open to activate $($PendingMilestone.Line)."))
        }
    }
    $releaseBlocked = [bool] (
        ($IncomingPullRequest -and $IncomingPullRequest.BlocksRelease) -or
        ($UpstreamSync -and $UpstreamSync.BlocksRelease) -or
        @($rows | Where-Object { $_.Publication -and $_.Publication.State -ne 'complete' -and $_.State -ne 'superseded' }).Count
    )
    $maintenanceBuild = if ($buildChecksEnabled -and $Maintenance) {
        $PackageBuilds[$Maintenance.Branch]
    } else {
        $null
    }
    if ($checkRelease -and $checkReadiness -and $checkUpstream) {
        if ($Maintenance -and !$latest) {
            if (!$releaseBlocked) {
                if (!$buildChecksEnabled -or ($maintenanceBuild -and $maintenanceBuild.Ready)) {
                    $next = Get-NextReleaseIdentity -Line $Line -Latest $null -MaintenanceVersion $Maintenance.Version
                    $actions.Add((New-ReleaseAuditAction `
                        -Kind 'start' `
                        -Message "Start the first release from $($Maintenance.Branch)." `
                        -Command "pwsh ./scripts/infra/publishing/prepare-release.ps1 -Base $($Maintenance.Branch) -Release $next -Mode DryRun"))
                } else {
                    $actions.Add((New-ReleasePackageBuildAction `
                        -Build $maintenanceBuild `
                        -Purpose "$($Maintenance.Branch) before its first release cut"))
                }
            }
        } elseif ($Maintenance -and $Delta.Queued.Count) {
            if ($latest -and !$latestPublic.Count) {
                $actions.Add((New-ReleaseAuditAction `
                    -Kind 'queued' `
                    -Message "$($Delta.Queued.Count) newer maintenance commit(s) are queued until $($latest.Name) is published."))
            } elseif (!$releaseBlocked -and (!$latest -or $latestFinished)) {
                if (!$buildChecksEnabled -or ($maintenanceBuild -and $maintenanceBuild.Ready)) {
                    $next = Get-NextReleaseIdentity -Line $Line -Latest $latest -MaintenanceVersion $Maintenance.Version
                    if ($next) {
                        $actions.Add((New-ReleaseAuditAction `
                            -Kind 'start' `
                            -Message "Start the next release from $($Maintenance.Branch)." `
                            -Command "pwsh ./scripts/infra/publishing/prepare-release.ps1 -Base $($Maintenance.Branch) -Release $next -Mode DryRun"))
                    } else {
                        $actions.Add((New-ReleaseAuditAction `
                            -Kind 'prepare' `
                            -Message "Prepare the next release from $($Maintenance.Branch); its identity cannot be derived safely."))
                    }
                } else {
                    $actions.Add((New-ReleasePackageBuildAction `
                        -Build $maintenanceBuild `
                        -Purpose "$($Maintenance.Branch) before its next release cut"))
                }
            }
        }
    }
    return [pscustomobject] @{
        Line = $Line
        Check = $Check
        Sections = $Sections
        Maintenance = $Maintenance
        LatestSpecificBranch = $latest
        MaintenanceDelta = if ($checkReadiness) { $Delta } else { $null }
        IncomingPullRequest = $IncomingPullRequest
        UpstreamSync = $UpstreamSync
        PendingMilestone = $PendingMilestone
        PackageBuilds = $PackageBuilds
        OpenPullRequests = $OpenPullRequests
        Releases = if ($checkRelease) { ,@($rows) } else { $null }
        Actions = @($actions)
    }
}

function Format-ReleaseAuditField(
    [string] $Label,
    [string] $Value,
    [string] $ValueStyle = ''
) {
    $labelText = '{0,-19}' -f "${Label}:"
    if (!(Test-ReleaseAuditStyling)) {
        return "$labelText $Value"
    }
    return "$($PSStyle.Bold)$labelText$($PSStyle.Reset) $ValueStyle$Value$($PSStyle.Reset)"
}

function Test-ReleaseAuditStyling {
    if ([Console]::IsOutputRedirected -or $null -eq $PSStyle) {
        return $false
    }
    return [string] $PSStyle.OutputRendering -ne 'PlainText'
}

function Get-ReleaseAuditOutputWidth {
    try {
        $width = [int] $Host.UI.RawUI.BufferSize.Width
        if ($width -gt 0) {
            return [Math]::Max(80, [Math]::Min(120, $width - 1))
        }
    } catch {
        # Non-interactive hosts may not expose terminal dimensions.
    }
    return 100
}

function Get-ReleaseAuditPublicShipments([pscustomobject] $State) {
    $public = @($State.Releases | Where-Object {
        $_.NuGet -ne '-' -and (!$_.Publication -or $_.Publication.PublishedCount -gt 0 -or $_.Publication.State -eq 'complete')
    })
    if (!$public.Count) {
        return @()
    }
    $latestIdentity = $public |
        Sort-Object { (ConvertTo-ReleaseMilestone $_.Identity).SortKey } |
        Select-Object -Last 1
    $latestTag = Get-ShippedTag -Title $latestIdentity.Identity -Tags @(
        $public | ForEach-Object { "v$($_.NuGet)" }
    )
    $complete = @($public | Where-Object { !$_.Publication -or $_.Publication.State -eq 'complete' })
    $latestComplete = $complete |
        Sort-Object { (ConvertTo-ReleaseMilestone $_.Identity).SortKey } |
        Select-Object -Last 1
    $completeTag = if ($latestComplete) {
        Get-ShippedTag -Title $latestComplete.Identity -Tags @(
            $complete | ForEach-Object { "v$($_.NuGet)" }
        )
    }
    return @($public | Where-Object {
        "v$($_.NuGet)" -eq $latestTag -or "v$($_.NuGet)" -eq $completeTag -or $_.State -ne 'finished'
    })
}

function Format-ReleaseAuditNextSteps([object[]] $Actions, [switch] $BeforePrepare) {
    $steps = @($Actions | ForEach-Object {
        switch ($_.Kind) {
            'finish' { 'Finish public shipment' }
            'publish' { 'Verify CI/BAR, then Publish' }
            'complete-publication' { 'Complete existing shipment before Finish' }
            'publication-unavailable' { 'Restore publication checks and rerun audit' }
            'start' { 'Prepare next release' }
            'prepare' { 'Resolve next release identity' }
            'investigate' { 'Investigate release provenance' }
            'build' { if ($BeforePrepare) { 'Build base before Prepare' } else { 'Build cut release' } }
            'wait-build' { if ($BeforePrepare) { 'Wait for base CI before Prepare' } else { 'Wait for release build' } }
            'review-build' { if ($BeforePrepare) { 'Review base CI before Prepare' } else { 'Review partial release build' } }
            'fix-build' { if ($BeforePrepare) { 'Fix base CI before Prepare' } else { 'Fix release build' } }
            'build-unavailable' { 'Restore CI access and rerun audit' }
            'sync-skia' { 'Update Skia sync branch' }
            'merge-sync' { 'Review and merge sync PR' }
            'review-sync' { 'Review sync PR' }
            'investigate-sync' { 'Investigate sync state' }
            'investigate-upstream' { 'Investigate upstream state' }
            default { $_.Message }
        }
    } | Select-Object -Unique)
    if (!$steps.Count) {
        return 'None offered'
    }
    return $steps -join '; '
}

function Write-ReleaseAuditReport([pscustomobject] $State) {
    $sections = if ($State.Sections) { $State.Sections } else { @('Release', 'Readiness', 'Upstream') }
    $check = if ($State.Check) { $State.Check } else { 'All' }
    if ($check -eq 'Prepare') { $sections = @('Readiness') }
    Write-Output (Format-ReleaseAuditField `
        -Label 'Release line' `
        -Value $State.Line `
        -ValueStyle $PSStyle.Foreground.BrightCyan)
    Write-Output ''
    if ($check -eq 'Prepare') {
        Write-Output '   Prepare check: publication, base readiness, and upstream gates checked together.'
        foreach ($action in $State.Actions) {
            Write-Output "   $($action.Message)"
            if ($action.Command) { Write-Output "   $($action.Command)" }
        }
        Write-Output ''
    } elseif (@($sections).Count -lt 3) {
        Write-Output "   Focused audit: $($sections -join ', '). Other sections were not checked; run the full audit before Prepare."
        Write-Output ''
    }
    if ($check -eq 'NuGet') {
        Write-Output 'Package publication'
        $table = $State.Releases | Select-Object Identity, @{
            Name = 'Version'; Expression = { $_.NuGet }
        }, @{
            Name = 'Publication'; Expression = { $_.Publication.State }
        }, @{
            Name = 'Public / expected'; Expression = { "$($_.Publication.PublishedCount)/$($_.Publication.ExpectedCount)" }
        } | Format-Table -AutoSize -Wrap | Out-String -Width (Get-ReleaseAuditOutputWidth)
        Write-Output $table.TrimEnd()
        foreach ($release in $State.Releases) {
            if ($release.Publication.Message) { Write-Output "   $($release.Identity): $($release.Publication.Message)" }
            foreach ($package in $release.Publication.MissingPackages) {
                Write-Output "   Missing: $($package.Id) $($package.Version) - $($package.Url)"
            }
            foreach ($package in $release.Publication.UnavailablePackages) {
                Write-Output "   Unavailable: $($package.Id) $($package.Version) - $($package.Message)"
            }
        }
        if (!$State.Releases.Count) { Write-Output '   No shipment candidates discovered for this line.' }
        Write-Output '   Tag/Release consistency, branch readiness, and upstream gates were not checked.'
        return
    }
    if ('Release' -in $sections) {
        Write-ReleaseAuditCurrentReport $State
    }
    if ('Readiness' -in $sections) {
        Write-ReleaseAuditReadinessReport $State
    }
    if ('Upstream' -in $sections) {
        Write-ReleaseAuditUpstreamReport $State
    }
}

function Write-ReleaseAuditCurrentReport([pscustomobject] $State) {
    $syncKinds = @('sync-skia', 'review-sync', 'merge-sync', 'investigate-sync', 'investigate-upstream')
    Write-Output '1. Current release (ship the existing cut)'
    $releaseActions = @($State.Actions | Where-Object { $_.Kind -notin $syncKinds -and $_.Kind -ne 'queued' })
    $public = @(Get-ReleaseAuditPublicShipments $State)
    $candidate = @($State.Releases | Where-Object {
        ($_.NuGet -eq '-' -or ($_.Publication -and $_.Publication.State -ne 'complete')) -and $_.State -ne 'superseded'
    })
    $olderUnpublished = @($State.Releases | Where-Object {
        $_.State -eq 'superseded' -and $_.Identity -match '^\d+\.\d+\.\d+(?:\.\d+)?$'
    })
    $reportedCuts = @(@($candidate) + @($olderUnpublished) |
        Sort-Object { (ConvertTo-ReleaseMilestone $_.Identity).SortKey })
    $summary = [pscustomobject] [ordered] @{
        'On NuGet' = if ($public.Count) {
            @($public | ForEach-Object {
                if ($_.Publication -and $_.Publication.State -ne 'complete') {
                    "$($_.NuGet) ($($_.Publication.State): $($_.Publication.PublishedCount)/$($_.Publication.ExpectedCount))"
                } else { "$($_.NuGet) (complete)" }
            }) -join "`n"
        } else { 'None' }
        'Cut release' = if ($reportedCuts.Count) {
            @($reportedCuts | ForEach-Object {
                if ($_.Publication) {
                    "$($_.Identity) ($($_.Publication.State): $($_.Publication.PublishedCount)/$($_.Publication.ExpectedCount))"
                } else { $_.Identity }
            }) -join "`n"
        } else { 'None' }
        'Build / BAR' = if ($reportedCuts.Count) {
            @($reportedCuts | ForEach-Object { Format-ReleasePackageBuild $_.PackageBuild -Compact }) -join "`n"
        } else {
            'N/A'
        }
        'Next release step' = Format-ReleaseAuditNextSteps $releaseActions -BeforePrepare:(!$candidate.Count)
    }
    $width = Get-ReleaseAuditOutputWidth
    $columnWidth = [int] [Math]::Floor(($width - 3) / 4)
    $columns = @($summary.PSObject.Properties.Name | ForEach-Object {
        @{ Expression = [string] $_; Width = $columnWidth }
    })
    $table = $summary | Format-Table -Property $columns -Wrap | Out-String -Width $width
    Write-Output $table.TrimEnd()
    Write-Output (Format-ReleaseAuditField -Label 'Release action' -Value $summary.'Next release step')
    Write-Output ''
    foreach ($action in $releaseActions) {
        Write-Output "   $($action.Message)"
        if ($action.Kind -eq 'start') {
            $next = Get-NextReleaseIdentity `
                -Line $State.Line `
                -Latest $State.LatestSpecificBranch `
                -MaintenanceVersion $State.Maintenance.Version
            Write-Output "   Release - Prepare (workflow ref=main): base=$($State.Maintenance.Branch); release=$next; push=false"
        } elseif ($action.Kind -eq 'publish') {
            Write-Output '   AzDO skiasharp-nuget-release (1715): verify live publisher/tooling production refs and SHAs.'
            $producer = if ($State.PackageBuilds) { $State.PackageBuilds[$State.LatestSpecificBranch.Name] }
            if ($producer -and $producer.BuildNumber) {
                Write-Output "   resources.pipelines.skiaSharpBuild.version=$($producer.BuildNumber)"
            } else {
                Write-Output '   Producer Build number not checked; verify exact Build/Tests/BAR before selecting skiaSharpBuild.'
            }
            Write-Output '   Use the exact producing Build number, not numeric build ID; templateParameters.validateOnly=false.'
            Write-Output '   Follow documentation/dev/releasing.md step 4 (Runs API); protected ESRP approval remains required.'
        } elseif ($action.Kind -ne 'finish' -and $action.Command) {
            Write-Output "   $($action.Command)"
        }
    }
    foreach ($release in $State.Releases | Where-Object State -eq 'finish shipment') {
        Write-Output "   Release - Finish (workflow ref=main): version=$($release.NuGet); push=false"
    }
    if (@($releaseActions.Kind | Where-Object { $_ -in @('start', 'finish') }).Count) {
        Write-Output '   Prepare/Finish: review push=false before confirming push=true.'
    }
    if ($releaseActions.Kind -contains 'publish') {
        Write-Output '   Publish: verify producing Build/Tests and BAR; check existing 1715 parents and resolved producer resources before queueing.'
        Write-Output '   Missing packages may still be propagating. Monitor the existing publication; report failures with run/ESRP IDs, never auto-requeue or retry failed parent jobs.'
    }

    if ($public.Count) {
        foreach ($release in $public) {
            Write-Output "   $($release.NuGet) source: $($release.SourceBranch)@$($release.SourceCommit)"
            if ($release.Publication) {
                Write-Output "   Publication: $($release.Publication.State); $($release.Publication.PublishedCount)/$($release.Publication.ExpectedCount) exact ID/version pairs public."
                foreach ($missing in $release.Publication.MissingPackages) {
                    Write-Output "   Missing: $($missing.Id) $($missing.Version) - $($missing.Url)"
                }
                foreach ($unavailable in $release.Publication.UnavailablePackages) {
                    Write-Output "   Unavailable: $($unavailable.Id) $($unavailable.Version) - $($unavailable.Message)"
                }
            }
            if ($release.State -ne 'finished') {
                Write-Output "   Tag: $($release.Tag); GitHub Release: $($release.GitHubRelease); $($release.Action)."
            }
        }
        Write-Output '   Latest complete and latest public shipments, plus older unfinished/inconsistent shipments shown; full history: -Json.'
        Write-Output '   Finish completes the tag and GitHub Release; it does not publish packages.'
    }

    if ($reportedCuts.Count) {
        foreach ($release in $reportedCuts) {
            Write-Output (Format-ReleaseAuditField -Label 'Release branch' -Value $release.Branch)
            Write-Output (Format-ReleaseAuditField -Label 'Release SHA' -Value $release.BranchSha)
            if ($release.State -eq 'superseded') {
                Write-Output '   Older unpublished cut: a newer cut exists. Review why it was left unpublished; do not automatically publish it.'
            }
            if ($release.Publication) {
                Write-Output "   Publication: $($release.Publication.State); $($release.Publication.PublishedCount)/$($release.Publication.ExpectedCount) exact ID/version pairs public."
                if ($release.Publication.Message) {
                    Write-Output "   $($release.Publication.Message)"
                }
                if ($release.NuGet -ne '-') {
                    Write-Output "   Expected shipment version: $($release.NuGet)"
                }
                if ($release.Publication.PublishedCount -eq 0) {
                    foreach ($missing in $release.Publication.MissingPackages) {
                        Write-Output "   Missing: $($missing.Id) $($missing.Version) - $($missing.Url)"
                    }
                }
            }
            Write-Output (Format-ReleaseAuditField `
                -Label 'Release CI / BAR' `
                -Value (Format-ReleasePackageBuild $release.PackageBuild))
            if ($release.PackageBuild.Url) {
                Write-Output (Format-ReleaseAuditField -Label 'Release CI URL' -Value $release.PackageBuild.Url)
            }
            if ($release.PackageBuild -and !$release.PackageBuild.Available) {
                Write-Output "   Release CI unavailable: $($release.PackageBuild.Message)"
            }
            foreach ($unavailable in $release.Publication.UnavailablePackages) {
                Write-Output "   Publication unavailable: $($unavailable.Id) - $($unavailable.Message)"
            }
        }
        Write-Output '   Publication actions apply only to their named cut and exact SHA/BAR; older unpublished cuts are shown for review, not automatic publication.'
        Write-Output '   Package CI alone is not approval.'
    } else {
        Write-Output '   None awaiting publication.'
    }

    Write-Output ''
}

function Write-ReleaseAuditReadinessReport([pscustomobject] $State) {
    Write-Output '2. Branch readiness (get the base ready for Prepare)'
    if ($State.Maintenance) {
        $maintenanceBuild = if ($State.PackageBuilds) {
            $State.PackageBuilds[$State.Maintenance.Branch]
        } else {
            $null
        }
        $sourceVersion = $State.Maintenance.Version
        if ($State.Maintenance.Label) {
            $sourceVersion += " ($($State.Maintenance.Label))"
        }
        $changes = if (!$State.LatestSpecificBranch) {
            'no release cut yet'
        } elseif ($State.MaintenanceDelta.Queued.Count) {
            "$($State.MaintenanceDelta.Queued.Count) merged commit(s) since $($State.LatestSpecificBranch.Name), excluding the automatic version bump"
        } elseif ($State.MaintenanceDelta.Text -eq 'version bump only') {
            'automatic version bump only; no release changes queued'
        } else {
            'no release changes queued'
        }
        $baseSteps = if ($maintenanceBuild -and $maintenanceBuild.Ready) {
            if ($State.LatestSpecificBranch -and !$State.MaintenanceDelta.Queued.Count) {
                'No new merged release changes'
            } else {
                'Base CI ready'
            }
        } else {
            $baseBuildAction = New-ReleasePackageBuildAction -Build $maintenanceBuild -Purpose $State.Maintenance.Branch
            Format-ReleaseAuditNextSteps @($baseBuildAction) -BeforePrepare
        }
        $ordinaryPullRequests = @($State.OpenPullRequests | Where-Object {
            $_.Number -ne $State.IncomingPullRequest.Number -and $_.BaseBranch -eq $State.Maintenance.Branch
        })
        if ($ordinaryPullRequests.Count) {
            $baseSteps += '; review open PRs'
        }
        $baseSummary = [pscustomobject] [ordered] @{
            'Base branch' = $State.Maintenance.Branch
            'Additional commits' = if ($State.LatestSpecificBranch) { $State.MaintenanceDelta.Queued.Count } else { 'No cut yet' }
            'Build / BAR' = Format-ReleasePackageBuild $maintenanceBuild -Compact
            'Open PRs' = if ($null -eq $State.OpenPullRequests) {
                'Not checked'
            } elseif ($State.OpenPullRequests.Count) {
                @($State.OpenPullRequests | ForEach-Object { "#$($_.Number)" }) -join "`n"
            } else {
                'None'
            }
            'Readiness action' = $baseSteps
        }
        $table = $baseSummary | Format-Table -AutoSize -Wrap | Out-String -Width (Get-ReleaseAuditOutputWidth)
        Write-Output $table.TrimEnd()
        Write-Output (Format-ReleaseAuditField -Label 'Base SHA' -Value $State.Maintenance.Sha)
        Write-Output (Format-ReleaseAuditField -Label 'Version in source' -Value $sourceVersion)
        Write-Output (Format-ReleaseAuditField -Label 'Changes since cut' -Value $changes)
        Write-Output (Format-ReleaseAuditField `
            -Label 'Base CI (exact SHA)' `
            -Value (Format-ReleasePackageBuild $maintenanceBuild))
        Write-Output (Format-ReleaseAuditField -Label 'Base readiness' -Value $baseSteps)
        if ($maintenanceBuild.Url) {
            Write-Output (Format-ReleaseAuditField -Label 'Base CI URL' -Value $maintenanceBuild.Url)
        }
        if ($maintenanceBuild -and !$maintenanceBuild.Available) {
            Write-Output "   Base CI unavailable: $($maintenanceBuild.Message)"
        }
        Write-Output '   Base readiness is not approval to cut: current-shipment and sync gates still apply.'
        Write-Output '   The base BAR is not the cut release BAR. Open PRs are not counted as merged commits.'
    } else {
        $table = [pscustomobject] [ordered] @{
            'Base branch' = 'None'
            'Additional commits' = 'N/A'
            'Build / BAR' = 'N/A'
            'Open PRs' = if ($null -eq $State.OpenPullRequests) { 'Not checked' } else {
                if ($State.OpenPullRequests.Count) {
                    @($State.OpenPullRequests | ForEach-Object { "#$($_.Number)" }) -join "`n"
                } else { 'None' }
            }
            'Readiness action' = if ($State.PendingMilestone) { 'Activate milestone first' } else { 'None' }
        } | Format-Table -AutoSize -Wrap | Out-String -Width (Get-ReleaseAuditOutputWidth)
        Write-Output $table.TrimEnd()
        Write-Output '   No active source branch for this line.'
    }
    foreach ($pr in $State.OpenPullRequests) {
        Write-Output "   #$($pr.Number) $($pr.Title)$(if ($pr.IsDraft) { ' (draft)' }): $($pr.Url)"
        Write-Output "   $($pr.HeadBranch) -> $($pr.BaseBranch)"
    }
    if ($State.PendingMilestone) {
        Write-Output "   Pending $($State.PendingMilestone.Line): main is still $($State.PendingMilestone.CurrentVersion)/m$($State.PendingMilestone.CurrentMilestone)."
    }

    Write-Output ''
}

function Write-ReleaseAuditUpstreamReport([pscustomobject] $State) {
    $syncKinds = @('sync-skia', 'review-sync', 'merge-sync', 'investigate-sync', 'investigate-upstream')
    $syncActions = @($State.Actions | Where-Object Kind -in $syncKinds)
    Write-Output '3. Upstream / sync (land upstream changes)'
    $upstream = $State.UpstreamSync
    $incoming = $State.IncomingPullRequest
    $syncBuild = if ($incoming.HeadBranch -and $State.PackageBuilds) {
        $State.PackageBuilds[$incoming.HeadBranch]
    } else {
        $null
    }
    $syncSummary = [pscustomobject] [ordered] @{
        'Base branch' = if ($incoming.BaseBranch) { $incoming.BaseBranch } elseif ($upstream.ParentBaseBranch) {
            $upstream.ParentBaseBranch
        } else { 'None' }
        'Upstream commits' = if (!$upstream) {
            'Not checked'
        } elseif ($upstream.State -eq 'inconsistent') {
            'Inconsistent'
        } else {
            "$($upstream.UpstreamRef)`n$($upstream.BehindBy) missing"
        }
        'Sync PR' = if ($incoming.Number) {
            "#$($incoming.Number) $($incoming.State)"
        } elseif ($incoming) {
            'Inconsistent'
        } else {
            'None'
        }
        'Sync build' = if ($incoming.HeadBranch) {
            Format-ReleasePackageBuild $syncBuild -HideBar -Compact
        } else {
            'N/A'
        }
        'Next sync step' = Format-ReleaseAuditNextSteps $syncActions
    }
    $table = $syncSummary | Format-Table -AutoSize -Wrap | Out-String -Width (Get-ReleaseAuditOutputWidth)
    Write-Output $table.TrimEnd()
    Write-Output '   These checks do not block publishing or finishing an already-cut release.'
    if ($State.UpstreamSync) {
        $upstream = $State.UpstreamSync
        if ($upstream.State -eq 'inconsistent') {
            Write-Output "   Inconsistent: $($upstream.Message)"
        } else {
            Write-Output "   Compared with dotnet/skia:$($upstream.CompareRef)."
            if ($upstream.CompareRef -eq $upstream.SyncBranch -and $upstream.SyncBranchSha) {
                Write-Output '   This comparison is against the sync branch, not proof it has landed in the release source.'
            }
        }
    } else {
        Write-Output '   No upstream comparison for this line.'
    }
    if ($State.IncomingPullRequest) {
        $incoming = $State.IncomingPullRequest
        if ($incoming.Number) {
            Write-Output (Format-ReleaseAuditField `
                -Label 'Incoming sync PR' `
                -Value "#$($incoming.Number) $($incoming.Title) ($($incoming.State), $($incoming.MergeState))")
            Write-Output "   $($incoming.HeadBranch) -> $($incoming.BaseBranch): $($incoming.Url)"
        }
        if ($incoming.Message) {
            Write-Output "   $($incoming.Message)"
        }
        Write-Output (Format-ReleaseAuditField `
            -Label 'PR blocks new cut' `
            -Value $(if ($incoming.BlocksRelease) { 'yes' } else { 'no; review still needed before merging' }))
    } else {
        Write-Output '   No incoming sync PR.'
    }
    if ($incoming.HeadBranch) {
        Write-Output "   Sync CI is skiasharp-package at $($incoming.HeadBranch)@$($incoming.HeadSha), not PR merge CI."
        Write-Output (Format-ReleaseAuditField `
            -Label 'Sync CI (exact SHA)' `
            -Value (Format-ReleasePackageBuild $syncBuild))
        if ($syncBuild.Url) {
            Write-Output "   $($syncBuild.Url)"
        }
        if ($syncBuild -and !$syncBuild.Available) {
            Write-Output "   Sync CI unavailable: $($syncBuild.Message)"
        }
    }
    foreach ($action in $syncActions) {
        Write-Output "   $($action.Message)"
        if ($action.Command) {
            Write-Output "   $($action.Command)"
        }
    }
}

function Invoke-ReleaseLineAudit(
    [string] $Version,
    [string] $Check = 'All'
) {
    $Sections = @(Get-ReleaseAuditSections $Check)
    $checkRelease = 'Release' -in $Sections
    $checkReadiness = 'Readiness' -in $Sections
    $checkUpstream = 'Upstream' -in $Sections
    $root = Get-GitRepositoryRoot -Path $PSScriptRoot
    $maintenance = $null
    $pendingMilestone = $null
    $syncBase = $null
    $upstreamSync = $null
    $incomingPullRequest = $null
    $mainSha = $null
    $mainReleaseInfo = $null
    if ($checkReadiness -or $checkUpstream) {
        $maintenanceBranch = "release/$Version.x"
        $maintenanceSha = Get-RemoteBranchSha -Root $root -Remote origin -Branch $maintenanceBranch
        if ($maintenanceSha) {
            $maintenanceSha = Get-ResolvedGitCommit `
                -Root $root `
                -Reference $maintenanceBranch
            $releaseInfo = Get-SkiaSharpReleaseInfoAtCommit -Root $root -Commit $maintenanceSha
            $maintenance = [pscustomobject] @{
                Branch = $maintenanceBranch
                Sha = $maintenanceSha
                Version = $releaseInfo.Version
                SkiaMilestone = $releaseInfo.SkiaMilestone
                Label = 'servicing'
            }
        } else {
            $mainSha = Get-ResolvedGitCommit -Root $root -Reference 'main'
            $mainReleaseInfo = Get-SkiaSharpReleaseInfoAtCommit -Root $root -Commit $mainSha
            $maintenance = if ($mainReleaseInfo.Version -match "^$([regex]::Escape($Version))\.") {
                [pscustomobject] @{
                    Branch = 'main'
                    Sha = $mainSha
                    Version = $mainReleaseInfo.Version
                    SkiaMilestone = $mainReleaseInfo.SkiaMilestone
                    Label = 'current main'
                }
            } else {
                $null
            }
        }
        $pendingMilestone = if (!$maintenance -and $mainReleaseInfo) {
            Get-PendingMainMilestone `
                -Line $Version `
                -MainSha $mainSha `
                -MainReleaseInfo $mainReleaseInfo
        } else {
            $null
        }
        $syncBase = if ($maintenance) {
            $maintenance
        } elseif ($pendingMilestone) {
            [pscustomobject] @{
                Branch = 'main'
                Sha = $pendingMilestone.BaseSha
                Version = $pendingMilestone.CurrentVersion
                SkiaMilestone = $pendingMilestone.CurrentMilestone
                Label = 'current main'
            }
        } else {
            $null
        }
    }
    if ($checkUpstream) {
        $syncTopology = if ($syncBase) {
            Get-SkiaSyncTopology `
                -Maintenance $syncBase `
                -TargetMilestone $(if ($pendingMilestone) { $pendingMilestone.Milestone } else { 0 })
        } else {
            $null
        }
        $upstreamSync = if ($syncBase) {
            Get-SkiaUpstreamStatus `
                -Root $root `
                -Maintenance $syncBase `
                -Topology $syncTopology
        } else {
            $null
        }
        $incomingPullRequest = $null
        if ($syncBase) {
            $syncBranch = $syncTopology.SyncBranch
            if ($syncBranch) {
                $syncSha = Get-RemoteBranchSha -Root $root -Remote origin -Branch $syncBranch
                $parentSyncSkiaSha = if ($syncSha) {
                    $resolvedSyncSha = Get-ResolvedGitCommit `
                        -Root $root `
                        -Reference $syncBranch
                    Get-GitTreeEntrySha `
                        -Root $root `
                        -Commit $resolvedSyncSha `
                        -Path 'externals/skia'
                } else {
                    ''
                }
                $syncPullRequests = Get-GitHubOpenPullRequests `
                    -Repository $ReleaseRepository `
                    -Head $syncBranch `
                    -Base $syncBase.Branch
                $incomingPullRequest = Get-IncomingReleasePullRequest `
                    -Maintenance $syncBase `
                    -SyncBranchSha $syncSha `
                    -PullRequests $syncPullRequests `
                    -Topology $syncTopology `
                    -SkiaSyncBranchSha $upstreamSync.SyncBranchSha `
                    -ParentSkiaSha $upstreamSync.ParentSkiaSha `
                    -ParentSyncSkiaSha $parentSyncSkiaSha
            }
        }
        $legacyIncomingPullRequest = $null
        if ($maintenance) {
            $legacySelection = Get-LegacyTransitionSyncSelection -Maintenance $maintenance
            if ($legacySelection) {
                $legacySyncBranch = $legacySelection.Topology.SyncBranch
                $legacySyncSha = Get-RemoteBranchSha `
                    -Root $root `
                    -Remote origin `
                    -Branch $legacySyncBranch
                $legacyParentSyncSkiaSha = if ($legacySyncSha) {
                    $resolvedLegacySyncSha = Get-ResolvedGitCommit `
                        -Root $root `
                        -Reference $legacySyncBranch
                    Get-GitTreeEntrySha `
                        -Root $root `
                        -Commit $resolvedLegacySyncSha `
                        -Path 'externals/skia'
                } else {
                    ''
                }
                $legacySkiaBranches = Get-RemoteBranchShas `
                    -Root $root `
                    -Remote 'https://github.com/dotnet/skia.git' `
                    -Branches @($legacySyncBranch)
                $legacyIncomingPullRequest = Get-LegacyTransitionIncomingPullRequest `
                    -Maintenance $maintenance `
                    -Selection $legacySelection `
                    -SyncBranchSha $legacySyncSha `
                    -SkiaSyncBranchSha $legacySkiaBranches[$legacySyncBranch] `
                    -ParentSkiaSha $upstreamSync.ParentSkiaSha `
                    -ParentSyncSkiaSha $legacyParentSyncSkiaSha
            }
        }
        $incomingPullRequest = Select-IncomingReleasePullRequest `
            -Expected $incomingPullRequest `
            -Legacy $legacyIncomingPullRequest
    }
    $branches = if ($checkRelease -or $checkReadiness) {
        @(Get-ReleaseBranches -Root $root -Line $Version)
    } else { @() }
    $githubReleases = @{}
    $tagShas = @{}
    $latest = @($branches | Where-Object {
        $_.Name -match "^release/$([regex]::Escape($Version))\.\d+(?:\.\d+)?(?:-(?:preview|rc)\.[1-9]\d*)?$"
    } | Sort-Object { $_.Identity.SortKey } | Select-Object -Last 1)
    $packageBuilds = @{}
    $linePackages = @()
    if ($checkRelease) {
        if ($Check -ne 'NuGet') {
            $githubReleases = Get-GitHubReleaseMap -Repository $ReleaseRepository
        }
        $tagShas = Get-RemoteTagMap -Root $root -Remote origin -Pattern "refs/tags/v$Version.*"
        $linePackages = @(Get-ReleaseAuditPackages -Root $root -Line $Version -Branches $branches `
            -TagShas $tagShas -PackageBuilds $packageBuilds)
    }
    if ($checkReadiness -and $maintenance) {
        $packageBuilds[$maintenance.Branch] = Get-ReleasePackageBuild `
            -Branch $maintenance.Branch `
            -Commit $maintenance.Sha
    }
    $latestHasShipment = if ($latest) {
        @($linePackages | Where-Object {
            (Get-ReleaseIdentity $_.Version).Branch -eq $latest.Name -and $_.Publication.State -eq 'complete'
        }).Count -gt 0
    } else {
        $false
    }
    if ($checkRelease -and $Check -ne 'NuGet' -and $latest -and !$latestHasShipment -and !$packageBuilds.ContainsKey($latest.Name)) {
        $packageBuilds[$latest.Name] = Get-ReleasePackageBuild `
            -Branch $latest.Name `
            -Commit $latest.Sha
    }
    if ($checkUpstream -and $incomingPullRequest.HeadBranch -and $incomingPullRequest.HeadSha) {
        if ($packageBuilds.ContainsKey($incomingPullRequest.HeadBranch) -and
            $packageBuilds[$incomingPullRequest.HeadBranch].Commit -ne $incomingPullRequest.HeadSha) {
            throw "Conflicting audited commits for sync branch $($incomingPullRequest.HeadBranch)."
        }
        $packageBuilds[$incomingPullRequest.HeadBranch] = Get-ReleasePackageBuild `
            -Branch $incomingPullRequest.HeadBranch `
            -Commit $incomingPullRequest.HeadSha
    }
    $openPullRequests = $null
    if ($checkReadiness) {
        $openPullRequests = @(Get-ReleaseLinePullRequests `
            -Line $Version `
            -IncludeMain:($syncBase -and $syncBase.Branch -eq 'main'))
    }
    $delta = if ($checkReadiness -and $maintenance -and $latest) {
        Get-MaintenanceDelta -Root $root -MaintenanceSha $maintenance.Sha -ReleaseSha $latest.Sha
    } else {
        [pscustomobject] @{ Commits = @(); Queued = @(); VersionBumpOnly = $false; Text = 'none' }
    }
    $state = Get-ReleaseAuditState `
        -Line $Version `
        -Maintenance $maintenance `
        -Branches $branches `
        -Packages $linePackages `
        -TagShas $tagShas `
        -GitHubReleases $githubReleases `
        -Delta $delta `
        -IncomingPullRequest $incomingPullRequest `
        -UpstreamSync $upstreamSync `
        -PendingMilestone $pendingMilestone `
        -PackageBuilds $packageBuilds `
        -OpenPullRequests $openPullRequests `
        -Check $Check
    $buildCheckUnavailable = @($packageBuilds.Values | Where-Object {
        !$_.Available
    }).Count -gt 0
    $publicationUnavailable = @($state.Releases | Where-Object { $_.Publication.State -eq 'unavailable' }).Count -gt 0
    $exitCode = if ($buildCheckUnavailable -or $publicationUnavailable) {
        2
    } elseif ($state.Actions.Count) {
        1
    } else {
        0
    }
    return [pscustomobject] [ordered] @{
        line = $state.Line
        check = $Check
        sections = $state.Sections
        maintenance = $state.Maintenance
        latestSpecificBranch = $state.LatestSpecificBranch
        maintenanceDelta = $state.MaintenanceDelta
        incomingPullRequest = $state.IncomingPullRequest
        upstreamSync = $state.UpstreamSync
        pendingMilestone = $state.PendingMilestone
        packageBuilds = $state.PackageBuilds
        openPullRequests = $state.OpenPullRequests
        releases = $state.Releases
        actions = $state.Actions
        exitCode = $exitCode
    }
}

function Invoke-ReleaseAudit(
    [string] $Version,
    [string] $Check = 'All',
    [switch] $IncludeUnsupported
) {
    $lines = @($Version)
    $skipped = @()
    if ($Version -notmatch '^\d+\.\d+$') {
        $root = Get-GitRepositoryRoot -Path $PSScriptRoot
        $mainLines = if ($Version -match '[+*]$' -or !$IncludeUnsupported) {
            Get-ReleaseAuditMainLines -Root $root
        } else {
            $null
        }
        $lastLine = if ($mainLines) {
            if ($mainLines.Pending) { $mainLines.Pending } else { $mainLines.Main }
        } else {
            ''
        }
        $lines = @(Expand-ReleaseAuditVersions -Selector $Version -LastLine $lastLine)
        if (!$IncludeUnsupported) {
            $selection = Select-ReleaseAuditSupportedLines `
                -Lines $lines `
                -SupportedLines @(Get-ReleaseAuditSupportedLines -Root $root) `
                -AlwaysKeep @($mainLines.Main, $mainLines.Pending | Where-Object { $_ })
            $lines = @($selection.Audit)
            $skipped = @($selection.Skipped)
        }
    }
    $results = @{}
    foreach ($line in $skipped) {
        $results[$line] = [pscustomobject] [ordered] @{
            line = $line
            check = $Check
            state = 'unsupported (skipped)'
            exitCode = 0
        }
    }
    foreach ($line in $lines) {
        $results[$line] = try {
            Invoke-ReleaseLineAudit -Version $line -Check $Check
        } catch {
            [pscustomobject] @{ line = $line; check = $Check; error = $_.Exception.Message; exitCode = 2 }
        }
    }
    foreach ($line in $results.Keys | Sort-Object { [version] "$_" }) {
        $results[$line]
    }
}

try {
    $results = @(Invoke-ReleaseAudit -Version $Version -Check $Check -IncludeUnsupported:$IncludeUnsupported)
} catch {
    $failure = [pscustomobject] @{
        line = $Version
        error = $_.Exception.Message
        exitCode = 2
    }
    if ($Json) {
        $failure | ConvertTo-Json -Depth 4
    } else {
        Write-Error "Release-state audit unavailable: $($_.Exception.Message)" -ErrorAction Continue
    }
    exit 2
}

$exitCode = ($results | Measure-Object exitCode -Maximum).Maximum
if ($Json) {
    if ($Version -match '^\d+\.\d+$') {
        $results[0] | ConvertTo-Json -Depth 10
    } else {
        ConvertTo-Json -InputObject $results -Depth 10
    }
} else {
    foreach ($result in $results) {
        if ($result.error) {
            Write-Error "Release-state audit unavailable: $($result.line): $($result.error)" -ErrorAction Continue
        } elseif (!$result.state) {
            Write-ReleaseAuditReport $result
        }
    }
    $skippedLines = @($results | Where-Object { $_.state } | ForEach-Object { $_.line })
    if ($skippedLines.Count) {
        Write-Output ''
        Write-Output "Skipped unsupported lines (not in versions.json support): $($skippedLines -join ', '). Use -IncludeUnsupported or an exact -Version to audit them."
    }
}
exit $exitCode
