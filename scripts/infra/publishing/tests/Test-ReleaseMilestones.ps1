#!/usr/bin/env pwsh

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$publishingRoot = Split-Path $PSScriptRoot
Import-Module (Join-Path $publishingRoot 'Git.Common.psm1') -Force
Import-Module (Join-Path $publishingRoot 'GitHub.Common.psm1') -Force
Import-Module (Join-Path $publishingRoot 'Publishing.Common.psm1') -Force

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

Invoke-Expression (Get-ScriptFunctionText (Join-Path $publishingRoot 'reconcile-release-assignments.ps1'))
Invoke-Expression (Get-ScriptFunctionText (Join-Path $publishingRoot 'update-release-milestones.ps1'))
$Push = $false
$writeRemote = $false
$moveSettleAttempts = 5
$moveSettleDelaySeconds = 0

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

$branches = @(
    ConvertTo-ReleaseMilestone 'release/4.152.0'
    ConvertTo-ReleaseMilestone 'release/4.152.0-rc.1'
    ConvertTo-ReleaseMilestone 'release/4.152.0-preview.2'
    ConvertTo-ReleaseMilestone 'release/4.152.0.1-preview.1'
    ConvertTo-ReleaseMilestone 'release/4.152.0.1'
) | Sort-Object SortKey
Assert-Equal @(
    '4.152.0-preview.2',
    '4.152.0-rc.1',
    '4.152.0',
    '4.152.0.1-preview.1',
    '4.152.0.1'
) @($branches.Title) 'Release branches were not sorted in shipping order.'

$rollForwardBranches = @(
    ConvertTo-ReleaseMilestone 'release/4.152.0-preview.1'
    ConvertTo-ReleaseMilestone 'release/4.152.0-preview.2'
    ConvertTo-ReleaseMilestone 'release/4.152.0-rc.1'
)
$effective = Get-EffectiveMilestoneTitles -Branches $rollForwardBranches -Tags @('v4.152.0-preview.2.1', 'v4.152.0-rc.1.1')
Assert-Equal @(
    '4.152.0-preview.2',
    '4.152.0-preview.2',
    '4.152.0-rc.1'
) @($effective) 'An unshipped preview did not roll forward.'

$greatestTag = Get-ShippedTag '4.152.0-preview.1' @(
    'v4.152.0-preview.1.10',
    'v4.152.0-preview.1.26426.14',
    'v4.152.0-preview.1.26426.2',
    'v4.152.0-preview.1.invalid'
)
Assert-Equal 'v4.152.0-preview.1.26426.14' $greatestTag 'The greatest dnceng build tuple was not selected.'
Assert-Equal 'v4.152.0' (Get-ShippedTag '4.152.0' @('v4.152.0')) 'A stable exact tag was not detected.'

$plannedShipment = [pscustomobject] @{
    Version = '4.152.0'
    Tag = 'v4.152.0-preview.2.26426.14'
    SourceCommit = 'a' * 40
    IsVirtual = $true
}
$plannedTags = Add-PlannedReleaseShipmentTag -Tags @('v4.152.0-preview.1.26426.13') -Shipment $plannedShipment
Assert-Equal @(
    'v4.152.0-preview.1.26426.13',
    'v4.152.0-preview.2.26426.14'
) $plannedTags 'A dry run did not add its explicitly virtual package shipment.'
$virtualRelease = Get-ShippedReleases -Tags $plannedTags -PlannedShipment $plannedShipment |
    Where-Object Tag -eq $plannedShipment.Tag
Assert-Equal $plannedShipment.SourceCommit (Get-ReleaseReference $virtualRelease) `
    'A virtual release shipment did not use its planned package source commit.'

$topologyTags = @(
    'v4.152.0-preview.1.1',
    'v4.153.0-preview.1.1',
    'v4.153.0-rc.1.1',
    'v4.154.0-preview.1.1'
)
$shippedTopology = @(Get-ShippedReleases -Tags $topologyTags)
Assert-Equal @(
    '4.152.0-preview.1',
    '4.153.0-preview.1',
    '4.153.0-rc.1',
    '4.154.0-preview.1'
) @($shippedTopology.Title) 'Shipped releases were not ordered by release identity.'
$sameMilestoneTags = @(Get-ShippedReleases -Tags @(
    'v4.153.0-preview.1.1',
    'v4.153.0-preview.1.2'
))
Assert-Equal 2 $sameMilestoneTags.Count `
    'Multiple exact tags for one shipped milestone were not preserved as topology inputs.'

$boundaryRoot = Join-Path $PSScriptRoot ".boundary-test-$([guid]::NewGuid().ToString('N'))"
try {
    $null = New-Item -ItemType Directory -Path $boundaryRoot
    & git -C $boundaryRoot init --quiet
    & git -C $boundaryRoot config user.name 'Release Boundary Tests'
    & git -C $boundaryRoot config user.email 'release-boundaries@example.invalid'
    Assert-Equal @('4.153.0-preview.1', '4.153.0-rc.1') @(
        (Get-ReleaseMilestones `
            -Root $boundaryRoot `
            -Version '4.153.0' `
            -ShippedReleases $shippedTopology).Title
    ) 'Shipped tag identities disappeared when their release branches were absent.'
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Previous release boundary'
    & git -C $boundaryRoot tag v4.152.0-preview.1.1
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Shared m153 line work (#4826)'
    $m153LinePoint = (& git -C $boundaryRoot rev-parse HEAD).Trim()
    & git -C $boundaryRoot branch m153-servicing
    & git -C $boundaryRoot branch m153-preview
    & git -C $boundaryRoot switch --quiet m153-preview
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Create m153 preview release branch'
    & git -C $boundaryRoot tag v4.153.0-preview.1.1
    & git -C $boundaryRoot switch --quiet m153-servicing
    & git -C $boundaryRoot branch m154-preview
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Later m153 servicing work (#5000)'
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Create later m153 RC release branch'
    & git -C $boundaryRoot tag v4.153.0-rc.1.1
    & git -C $boundaryRoot switch --quiet m154-preview
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'm154-only work (#4945)'
    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Create m154 preview release branch'
    & git -C $boundaryRoot tag v4.154.0-preview.1.1

    $m153Preview = $shippedTopology | Where-Object Title -eq '4.153.0-preview.1'
    $m153PreviewBoundary = Get-PreviousShippedBoundary `
        -Root $boundaryRoot `
        -Releases $shippedTopology `
        -CurrentRelease $m153Preview
    Assert-Equal 'v4.152.0-preview.1.1' $m153PreviewBoundary.Tag `
        'A later numeric release became the boundary for an earlier release line.'
    Assert-Equal @(4826) @(Get-ReleasePullRequests `
        -Root $boundaryRoot `
        -Releases $shippedTopology `
        -CurrentRelease $m153Preview) `
        'The m153 preview range did not begin at the previous release-line branch commit.'

    $m154Preview = $shippedTopology | Where-Object Title -eq '4.154.0-preview.1'
    $m154Boundary = Get-PreviousShippedBoundary `
        -Root $boundaryRoot `
        -Releases $shippedTopology `
        -CurrentRelease $m154Preview
    Assert-Equal $m153LinePoint $m154Boundary.Start `
        'A parallel m153 release did not preserve the shared m154 branch commit boundary.'
    Assert-Equal @(4945) @(Get-ReleasePullRequests `
        -Root $boundaryRoot `
        -Releases $shippedTopology `
        -CurrentRelease $m154Preview) `
        'The m154 range included work from its parallel m153 release branch.'

    & git -C $boundaryRoot commit --quiet --allow-empty -m 'Virtual m154 RC fix (#4990)'
    $virtualCommit = (& git -C $boundaryRoot rev-parse HEAD).Trim()
    $virtualShipment = [pscustomobject] @{
        Version = '4.154.0'
        Tag = 'v4.154.0-rc.1.26455.1'
        SourceCommit = $virtualCommit
        IsVirtual = $true
    }
    $virtualTopology = @(Get-ShippedReleases `
        -Tags (Add-PlannedReleaseShipmentTag -Tags $topologyTags -Shipment $virtualShipment) `
        -PlannedShipment $virtualShipment)
    $virtualRc = $virtualTopology | Where-Object Tag -eq $virtualShipment.Tag
    Assert-Equal @('4.154.0-preview.1', '4.154.0-rc.1') @(
        (Get-ReleaseMilestones `
            -Root $boundaryRoot `
            -Version $virtualShipment.Version `
            -ShippedReleases $virtualTopology).Title
    ) 'A virtual shipment did not make its release identity available for dry-run reconciliation.'
    Assert-Equal @(4990) @(Get-ReleasePullRequests `
        -Root $boundaryRoot `
        -Releases $virtualTopology `
        -CurrentRelease $virtualRc) `
        'Dry-run reconciliation did not calculate the virtual shipment range from its planned commit.'

    $m153Rc = $shippedTopology | Where-Object Title -eq '4.153.0-rc.1'
    $m153RcBoundary = Get-PreviousShippedBoundary `
        -Root $boundaryRoot `
        -Releases $shippedTopology `
        -CurrentRelease $m153Rc
    Assert-Equal @(5000) @(Get-ReleasePullRequests `
        -Root $boundaryRoot `
        -Releases $shippedTopology `
        -CurrentRelease $m153Rc) `
        'A later m153 RC did not retain its own servicing-branch range.'
} finally {
    if (Test-Path -LiteralPath $boundaryRoot) {
        Remove-Item -LiteralPath $boundaryRoot -Recurse -Force
    }
}

$assignmentMilestones = @{
    '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
    '4.154.0-preview.1' = [pscustomobject] @{ number = 75; state = 'closed' }
}
$assignmentTags = @(
    'v4.153.0-preview.1.26454.6',
    'v4.154.0-preview.1.26454.9',
    'v4.153.0-rc.1.26455.1'
)
$pullAssignment = Get-ReleaseAssignmentPlan `
    -Kind 'pull-request' `
    -Number 4826 `
    -ViaPullRequest $null `
    -CurrentMilestone '4.154.0-preview.1' `
    -TargetMilestone '4.153.0-preview.1' `
    -Milestones $assignmentMilestones `
    -Tags $assignmentTags
Assert-Equal 'assign' $pullAssignment.Status 'A pull request could not be repaired to its first shipped milestone.'
Assert-Equal 74 $pullAssignment.Operation.ToMilestoneNumber 'A pull request repair targeted the wrong milestone.'

$issueAssignment = Get-ReleaseAssignmentPlan `
    -Kind 'issue' `
    -Number 1234 `
    -ViaPullRequest 4826 `
    -CurrentMilestone '4.154.0-preview.1' `
    -TargetMilestone '4.153.0-preview.1' `
    -Milestones $assignmentMilestones `
    -Tags $assignmentTags
Assert-Equal 'assign' $issueAssignment.Status 'A linked issue could not be repaired to its first shipped milestone.'
Assert-Equal 4826 $issueAssignment.Operation.ViaPullRequest 'A linked issue lost its source pull request.'

$unshippedRollForward = Get-ReleaseAssignmentPlan `
    -Kind 'pull-request' `
    -Number 2000 `
    -ViaPullRequest $null `
    -CurrentMilestone '4.152.0-preview.1' `
    -TargetMilestone '4.152.0-rc.1' `
    -Milestones @{
        '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
        '4.152.0-rc.1' = [pscustomobject] @{ number = 73; state = 'closed' }
    } `
    -Tags @('v4.152.0-rc.1.26426.14')
Assert-Equal 'assign' $unshippedRollForward.Status `
    'An unshipped preview could not roll forward to the next shipped milestone in its numeric line.'

$unsafe = Get-ReleaseAssignmentPlan `
    -Kind 'pull-request' `
    -Number 4826 `
    -ViaPullRequest $null `
    -CurrentMilestone '4.153.0-preview.1' `
    -TargetMilestone '4.154.0-preview.1' `
    -Milestones $assignmentMilestones `
    -Tags $assignmentTags
Assert-Equal 'blocked' $unsafe.Status `
    'A pull request forward move out of an earlier shipped milestone was not blocked.'
Assert-True ($unsafe.Warning -match 'Refusing to move .* from earlier milestone') `
    'A blocked assignment did not explain the safety invariant.'

# An issue fixed by backports into several lines keeps its first shipped milestone.
$backportedIssue = Get-ReleaseAssignmentPlan `
    -Kind 'issue' `
    -Number 1234 `
    -ViaPullRequest 4826 `
    -CurrentMilestone '4.153.0-preview.1' `
    -TargetMilestone '4.154.0-preview.1' `
    -Milestones $assignmentMilestones `
    -Tags $assignmentTags
Assert-Equal 'kept' $backportedIssue.Status `
    'An issue on an earlier shipped milestone was not kept there.'
Assert-Equal $null $backportedIssue.Warning 'A kept issue blocked reconciliation.'
Assert-Equal $null $backportedIssue.Operation 'A kept issue was reassigned.'

$closedOnlyGuard = Get-ReleaseAssignmentPlan `
    -Kind 'issue' `
    -Number 4321 `
    -ViaPullRequest 2000 `
    -CurrentMilestone '4.152.0-preview.1' `
    -TargetMilestone '4.153.0-preview.1' `
    -Milestones @{
        '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'closed' }
        '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
    } `
    -Tags @('v4.153.0-preview.1.26454.6')
Assert-Equal 'kept' $closedOnlyGuard.Status `
    'An issue on an earlier closed milestone was not kept there without a shipped tag.'

$schedule = [pscustomobject] @{
    branch_point = '2026-07-27T00:00:00Z'
    earliest_beta = '2026-07-29T00:00:00Z'
    early_stable_cut = '2026-08-04T00:00:00Z'
    stable_cut = '2026-08-11T00:00:00Z'
    stable_date = '2026-08-18T00:00:00Z'
}
$desired = New-DesiredReleaseMilestones -Schedule $schedule -Milestone 152 -Major 4
Assert-Equal @(
    '4.152.0-preview.1',
    '4.152.0-preview.2',
    '4.152.0-rc.1',
    '4.152.0'
) @($desired.Title) 'Chromium stages were not mapped to release milestones.'
Assert-Equal @(
    '2026-07-29T23:59:59Z',
    '2026-08-04T23:59:59Z',
    '2026-08-11T23:59:59Z',
    '2026-08-18T23:59:59Z'
) @($desired.DueOn) 'Chromium schedule dates were not mapped to end-of-day GitHub deadlines.'
Assert-Equal @(
    'Skia m152 preview.1 · Start Mon, Jul 27, 2026 · Merge Skia sync PR and ship preview.',
    'Skia m152 preview.2 · Start Wed, Jul 29, 2026 · Bug fixes and API additions from preview.1 feedback.',
    'Skia m152 RC 1 · Start Tue, Aug 04, 2026 · Critical bug fixes only, no new features.',
    'Skia m152 stable · Start Tue, Aug 11, 2026 · Ship to NuGet.org, tag and create GitHub Release.'
) @($desired.Description) 'Milestone descriptions did not preserve the SkiaSharp release windows.'
Assert-True ($desired[0].Description.Contains([char] 0x00b7)) 'Milestone descriptions lost their separators.'

$matchingSchedule = @{
    '4.152.0-preview.1' = [pscustomobject] @{
        number = 1
        state = 'open'
        due_on = [datetime] '2026-07-29T00:00:00Z'
        description = $desired[0].Description
    }
}
$matchingOperation = Get-ScheduleOperations -Desired @($desired[0]) -Existing $matchingSchedule
Assert-Equal 'none' $matchingOperation[0].Action 'An already-current DateTime due date planned a redundant update.'

$existing = @{
    '4.152.0-preview.1' = [pscustomobject] @{ number = 1; state = 'open' }
    '4.152.0-preview.2' = [pscustomobject] @{ number = 2; state = 'open' }
}
$releaseMilestones = @(
    ConvertTo-ReleaseMilestone '4.152.0-preview.1'
    ConvertTo-ReleaseMilestone '4.152.0-preview.2'
    ConvertTo-ReleaseMilestone '4.152.0-rc.1'
    ConvertTo-ReleaseMilestone '4.152.0'
)
$closure = Get-MilestoneClosureOperations -Existing $existing -Milestones $releaseMilestones `
    -Tags @('v4.152.0-preview.1.2') -CreatableTitles @() -OpenItemsFor {
        @([pscustomobject] @{ Number = 99; Kind = 'issue' })
    }
Assert-Equal '4.152.0-preview.2' $closure.Operations[0].MoveTo 'Open work did not move to the next unshipped milestone.'
Assert-Equal 0 $closure.Warnings.Count 'A valid rollover unexpectedly produced a warning.'

$blocked = Get-MilestoneClosureOperations -Existing @{ '4.152.0' = [pscustomobject] @{ number = 4; state = 'open' } } `
    -Milestones @(ConvertTo-ReleaseMilestone '4.152.0') -Tags @('v4.152.0') -CreatableTitles @() `
    -OpenItemsFor { @([pscustomobject] @{ Number = 100; Kind = 'issue' }) }
Assert-Equal 'blocked' $blocked.Operations[0].Status 'A rollover without a destination was not blocked.'
Assert-Equal 1 $blocked.Warnings.Count 'A blocked rollover did not report exactly one warning.'

$emptyFinal = Get-MilestoneClosureOperations -Existing @{ '4.152.0' = [pscustomobject] @{ number = 4; state = 'open' } } `
    -Milestones @(ConvertTo-ReleaseMilestone '4.152.0') -Tags @('v4.152.0') -CreatableTitles @() -OpenItemsFor { @() }
Assert-Equal 'pending' $emptyFinal.Operations[0].Status 'An empty final milestone was not closable.'
Assert-Equal $null $emptyFinal.Operations[0].MoveTo 'An empty final milestone unexpectedly required a destination.'

$gitRoot = Join-Path $PSScriptRoot ".git-test-$([guid]::NewGuid().ToString('N'))"
try {
    $null = New-Item -ItemType Directory -Path $gitRoot
    & git -C $gitRoot init --quiet
    & git -C $gitRoot config user.name 'Release Milestone Tests'
    & git -C $gitRoot config user.email 'release-milestones@example.invalid'
    & git -C $gitRoot commit --quiet --allow-empty -m 'Boundary'
    $defaultBranch = (& git -C $gitRoot branch --show-current).Trim()
    & git -C $gitRoot tag v1.0.0
    & git -C $gitRoot commit --quiet --allow-empty -m 'Merge feature (#42)'
    & git -C $gitRoot branch nested-pr
    & git -C $gitRoot switch --quiet nested-pr
    & git -C $gitRoot commit --quiet --allow-empty -m 'Nested shipped change (#44)'
    & git -C $gitRoot switch --quiet $defaultBranch
    & git -C $gitRoot merge --quiet --no-ff nested-pr -m 'Merge pull request #43 from test/nested-pr'
    & git -C $gitRoot commit --quiet --allow-empty -m 'Commit without pull request'
    & git -C $gitRoot commit --quiet --allow-empty -m 'Revert "Feature (#4087)" (#4091)'
    & git -C $gitRoot tag v1.1.0
    $releaseDag = @(Get-ShippedReleases -Tags @('v1.0.0', 'v1.1.0'))
    $currentDagRelease = $releaseDag | Where-Object Title -eq '1.1.0'
    Assert-Equal @(42, 43, 44, 4091) @(Get-ReleasePullRequests `
        -Root $gitRoot `
        -Releases $releaseDag `
        -CurrentRelease $currentDagRelease) `
        'Release membership did not include squash, merge, and nested DAG pull requests.'

    & git -C $gitRoot commit --quiet --allow-empty -m 'Initial preview fix (#45)'
    & git -C $gitRoot tag v1.2.0-preview.2.1
    & git -C $gitRoot commit --quiet --allow-empty -m 'Relanded later preview fix (#45)'
    & git -C $gitRoot tag v1.2.0-preview.10.1
    & git -C $gitRoot commit --quiet --allow-empty -m 'Relanded stable fix (#45)'
    & git -C $gitRoot tag v1.2.0
    $previewDag = @(Get-ShippedReleases -Tags @(
        'v1.0.0',
        'v1.1.0',
        'v1.2.0-preview.2.1',
        'v1.2.0-preview.10.1',
        'v1.2.0'
    ))
    Assert-Equal @(
        '1.2.0-preview.2',
        '1.2.0-preview.10',
        '1.2.0'
    ) @($previewDag | Where-Object NumericKey -eq $previewDag[-1].NumericKey | ForEach-Object Title) `
        'Multi-digit preview iterations were not ordered semantically before stable.'
    $previewOwners = Get-ReleasePullRequestOwners -Root $gitRoot -Releases $previewDag
    Assert-Equal '1.2.0-preview.2' $previewOwners[45].Title `
        'A later preview or stable reland overrode the first shipped preview owner.'
} finally {
    if (Test-Path -LiteralPath $gitRoot) {
        Remove-Item -LiteralPath $gitRoot -Recurse -Force
    }
}

$script:FakeGhCalls = [System.Collections.Generic.List[string]]::new()
$script:FakeGhScenario = 'read'
$script:FakeMilestoneState = 'open'
$script:FakeItemMilestone = '4.152.0-preview.1'
$script:FakeLiveReleaseTags = @()
$script:FakeLiveReleaseTagReads = 0
$script:FakeTargetOwnsRelease = $true
$script:FakeOwnershipKind = ''
$script:FakeCreatedMilestone = $false
$script:LinkedIssueBody = ''
$script:FallbackFailure = 'original API failure (HTTP 403)'
function Get-CurrentRemoteReleaseTags([string] $Root) {
    $script:FakeLiveReleaseTagReads++
    if (
        $script:FakeGhScenario -in @('post-write-shipment-race', 'post-write-unassigned-race') -and
        $script:FakeLiveReleaseTagReads -gt 1
    ) {
        return @(
            'v4.152.0-preview.1.26426.14',
            'v4.153.0-preview.1.26454.6'
        )
    }
    return $script:FakeLiveReleaseTags
}
function Test-LiveReleaseAssignmentOwnership(
    [string] $Root,
    [string] $Repository,
    [string[]] $Tags,
    [string] $TargetMilestone,
    [string] $Kind,
    [int] $Number,
    [object] $ViaPullRequest
) {
    $script:FakeOwnershipKind = $Kind
    return $script:FakeTargetOwnsRelease
}
function global:gh {
    $command = $args -join ' '
    $script:FakeGhCalls.Add($command)
    $global:LASTEXITCODE = 0
    if ($script:FakeGhScenario -eq 'create-milestone') {
        if ($command -match 'repos/dotnet/SkiaSharp/milestones .*POST .*title=4\.152\.1') {
            $script:FakeCreatedMilestone = $true
            return '{"number":98,"title":"4.152.1","state":"open"}'
        } elseif ($command -match 'milestones\?state=all') {
            if ($script:FakeCreatedMilestone) {
                return '[[{"number":98,"title":"4.152.1","state":"open"}]]'
            }
            return '[[]]'
        }
    }
    if ($script:FakeGhScenario -eq 'create-milestone-race') {
        if ($command -match 'repos/dotnet/SkiaSharp/milestones .*POST .*title=4\.152\.1') {
            throw 'gh failed (1): Validation Failed (HTTP 422)'
        } elseif ($command -match 'milestones\?state=all') {
            return '[[{"number":98,"title":"4.152.1","state":"open"}]]'
        }
    }
    if ($script:FakeGhScenario -eq 'apply') {
        if ($command -match 'issues/99 .*PATCH') {
            $script:FakeItemMilestone = '4.152.0-preview.2'
            return '{"number":99}'
        } elseif ($command -match 'issues/99$') {
            return '{"number":99,"milestone":{"title":"4.152.0-preview.2"}}'
        } elseif ($command -match 'issues\?milestone=1') {
            return '[[]]'
        } elseif ($command -match 'milestones/1 .*PATCH') {
            $script:FakeMilestoneState = 'closed'
            return '{"number":1,"state":"closed"}'
        } elseif ($command -match 'milestones\?state=all') {
            return @"
[
  [
    {"number":1,"title":"4.152.0-preview.1","state":"$script:FakeMilestoneState"},
    {"number":2,"title":"4.152.0-preview.2","state":"open"}
  ]
]
"@
        }
    }
    if ($script:FakeGhScenario -eq 'new-item' -and $command -match 'issues\?milestone=1') {
        return '[[{"number":101,"title":"New issue","html_url":"url"}]]'
    }
    if ($script:FakeGhScenario -eq 'duplicate' -and $command -match 'milestones\?state=all') {
        return '[[{"number":1,"title":"duplicate"},{"number":2,"title":"duplicate"}]]'
    }
    if ($script:FakeGhScenario -eq 'assignment-race') {
        if ($command -match 'issues/4826 .*PATCH') {
            throw 'Unsafe raced assignment reached PATCH.'
        } elseif ($command -match 'issues/4826$') {
            return '{"number":4826,"milestone":{"number":74,"title":"4.153.0-preview.1","state":"closed"}}'
        }
    }
    if ($script:FakeGhScenario -eq 'closure-race') {
        if ($command -match 'issues/6000 .*PATCH') {
            throw 'Unsafe closure-raced assignment reached PATCH.'
        } elseif ($command -match 'issues/6000$') {
            return '{"number":6000,"milestone":{"number":72,"title":"4.152.0-preview.1","state":"closed"}}'
        }
    }
    if ($script:FakeGhScenario -eq 'shipment-race') {
        if ($command -match 'issues/6001 .*PATCH') {
            throw 'Unsafe shipment-raced assignment reached PATCH.'
        } elseif ($command -match 'issues/6001$') {
            return '{"number":6001,"milestone":{"number":72,"title":"4.152.0-preview.1","state":"open"}}'
        }
    }
    if ($script:FakeGhScenario -eq 'post-write-shipment-race') {
        if ($command -match 'issues/6002 .*PATCH.*milestone=74') {
            $script:FakeItemMilestone = '4.153.0-preview.1'
            return '{"number":6002}'
        } elseif ($command -match 'issues/6002 .*PATCH.*milestone=72') {
            $script:FakeItemMilestone = '4.152.0-preview.1'
            return '{"number":6002}'
        } elseif ($command -match 'issues/6002$') {
            $milestoneNumber = if ($script:FakeItemMilestone -eq '4.152.0-preview.1') { 72 } else { 74 }
            return [pscustomobject] @{
                number = 6002
                milestone = [pscustomobject] @{
                    number = $milestoneNumber
                    title = $script:FakeItemMilestone
                    state = 'open'
                }
            } | ConvertTo-Json -Compress
        } elseif ($command -match 'milestones\?state=all') {
            return @'
[[{"number":72,"title":"4.152.0-preview.1","state":"open"},{"number":74,"title":"4.153.0-preview.1","state":"closed"}]]
'@
        }
    }
    if ($script:FakeGhScenario -eq 'ownership-race') {
        if ($command -match 'issues/6003 .*PATCH') {
            throw 'Unsafe ownership-raced assignment reached PATCH.'
        } elseif ($command -match 'issues/6003$') {
            return '{"number":6003,"milestone":null}'
        }
    }
    if ($script:FakeGhScenario -eq 'issue-ownership-race') {
        if ($command -match 'issues/6005 .*PATCH') {
            throw 'Unsafe issue ownership-raced assignment reached PATCH.'
        } elseif ($command -match 'issues/6005$') {
            return '{"number":6005,"milestone":null}'
        }
    }
    if ($script:FakeGhScenario -eq 'post-write-unassigned-race') {
        if ($command -match 'issues/6004 .*PATCH.*milestone=74') {
            $script:FakeItemMilestone = '4.153.0-preview.1'
            return '{"number":6004}'
        } elseif ($command -match 'issues/6004 .*PATCH.*milestone=null') {
            $script:FakeItemMilestone = ''
            return '{"number":6004}'
        } elseif ($command -match 'issues/6004$') {
            if ($script:FakeItemMilestone) {
                return '{"number":6004,"milestone":{"number":74,"title":"4.153.0-preview.1","state":"closed"}}'
            }
            return '{"number":6004,"milestone":null}'
        }
    }
    if ($command -match 'milestones\?state=all') {
        @'
[[{"number":70,"title":"4.152.0-preview.1","state":"open"}]]
'@
    } elseif ($command -match 'issues\?milestone=70') {
        @'
[
  [
    {"number":10,"title":"Issue","html_url":"https://example/issues/10"},
    {
      "number":20,
      "title":"PR",
      "html_url":"https://example/pull/20",
      "pull_request":{"url":"https://api.example/pulls/20"}
    }
  ]
]
'@
    } elseif ($command -match 'graphql') {
        if ($command -match 'closedByPullRequestsReferences') {
            return @'
[
  {"data":{"repository":{"issue":{"closedByPullRequestsReferences":{"nodes":[
    {"number":77,"repository":{"nameWithOwner":"dotnet/SkiaSharp"}},
    {"number":88,"repository":{"nameWithOwner":"dotnet/SkiaSharp"}},
    {"number":99,"repository":{"nameWithOwner":"other/repository"}}
  ]}}}}}
]
'@
        }
        @'
[
  {"data":{"repository":{"pullRequest":{"closingIssuesReferences":{"nodes":[
    {"number":12,"repository":{"nameWithOwner":"dotnet/SkiaSharp"}},
    {"number":410,"repository":{"nameWithOwner":"appium/appium-mac2-driver"}}
  ]}}}}},
  {"data":{"repository":{"pullRequest":{"closingIssuesReferences":{"nodes":[
    {"number":13,"repository":{"nameWithOwner":"dotnet/SkiaSharp"}}
  ]}}}}}
]
'@
    } elseif ($command -match 'pulls/77') {
        '{"body":"Fixes #34 and resolved: #56\n<!-- \"Fixes #123\" / \"Closes #123\" template example -->\n<!--\nResolves #789\n-->"}'
    } elseif ($command -match 'pulls/78') {
        '{"body":"Fixes #64\n<!-- Closes #456"}'
    } elseif ($command -match 'pulls/5213$') {
        [pscustomobject] @{
            body = @'
The read-only Release - Finish run for `4.155.0-preview.2.26479.13` passed package/source verification but failed during milestone reconciliation: #5155 retained the PR template's hidden `"Fixes #123"` example. The body scanner treated it as a real closing reference, then queried #123 as an issue even though it is a pull request. Ignore HTML comments when scanning PR-body closing keywords, while retaining GitHub closing references and visible closing text. Regression tests cover inline, multiline, and unterminated comments.
'@
        } | ConvertTo-Json -Compress
    } elseif ($command -match 'pulls/79$') {
        [pscustomobject] @{ body = $script:LinkedIssueBody } | ConvertTo-Json -Compress
    } elseif ($command -match 'issues/(?<number>\d+)$') {
        $number = [int] $Matches['number']
        if ($number -eq 90) {
            return '{"number":90,"pull_request":{"url":"https://api.github.com/repos/dotnet/SkiaSharp/pulls/90"}}'
        }
        if ($number -eq 91) {
            $global:LASTEXITCODE = 1
            Write-Error 'gh: Not Found (HTTP 404)' -ErrorAction Continue
            return '{"message":"Not Found","status":"404"}'
        }
        if ($number -eq 92) {
            $global:LASTEXITCODE = 1
            Write-Error $script:FallbackFailure -ErrorAction Continue
            return '{"message":"request failed"}'
        }
        if ($number -notin @(34, 56, 64, 65, 66)) {
            throw "Unexpected fallback issue lookup: $number"
        }
        [pscustomobject] @{ number = $number } | ConvertTo-Json -Compress
    } else {
        throw "Unexpected fake gh command: $command"
    }
}

$map = Get-GitHubMilestoneMap -Repository 'dotnet/SkiaSharp'
Assert-Equal 70 $map['4.152.0-preview.1'].number 'The fake-gh milestone response was not parsed.'
$dryRunMilestones = @{}
$callsBeforeMilestonePlan = $script:FakeGhCalls.Count
$dryRunMilestoneOutput = @(
    Ensure-GitHubReleaseMilestone `
        -Repository 'dotnet/SkiaSharp' `
        -Title '4.152.1' `
        -Milestones $dryRunMilestones `
        -VirtualNumber -42 6>&1
) -join "`n"
Assert-Equal $callsBeforeMilestonePlan $script:FakeGhCalls.Count `
    'A dry-run missing-milestone plan invoked gh.'
Assert-Equal ([int] -42) $dryRunMilestones['4.152.1'].number `
    'A dry-run missing milestone did not receive its projected number.'
Assert-True ($dryRunMilestoneOutput -match 'Skipping: gh api .*milestones .*POST.*requires -Push') `
    'A dry-run did not report the missing release milestone creation.'
$dryRunAssignment = Get-ReleaseAssignmentPlan `
    -Kind 'pull-request' `
    -Number 123 `
    -ViaPullRequest $null `
    -CurrentMilestone '' `
    -TargetMilestone '4.152.1' `
    -Milestones $dryRunMilestones `
    -Tags @('v4.152.1')
$callsBeforeProjectedAssignment = $script:FakeGhCalls.Count
$dryRunAssignmentOutput = @(
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $dryRunAssignment.Operation `
        -Milestones $dryRunMilestones `
        -PlanningTags @('v4.152.1') 6>&1
) -join "`n"
Assert-Equal $callsBeforeProjectedAssignment $script:FakeGhCalls.Count `
    'A projected dry-run assignment invoked gh.'
Assert-True ($dryRunAssignmentOutput -match
    'Skipping assignment until release milestone 4\.152\.1 is created') `
    'A projected assignment did not explain its missing-milestone dependency.'
Assert-True ($dryRunAssignmentOutput -notmatch 'milestone=-42') `
    'A projected assignment emitted an invalid numeric milestone mutation.'

$script:FakeGhScenario = 'create-milestone'
$script:FakeCreatedMilestone = $false
$pushMilestoneMap = @{}
$pushMilestoneOutput = @(
    Ensure-GitHubReleaseMilestone `
        -Repository 'dotnet/SkiaSharp' `
        -Title '4.152.1' `
        -Milestones $pushMilestoneMap `
        -Push 6>&1
) -join "`n"
Assert-True $script:FakeCreatedMilestone 'A push did not create the missing release milestone.'
Assert-Equal 98 $pushMilestoneMap['4.152.1'].number `
    'A pushed missing milestone was not refreshed into the planning map.'
Assert-True ($pushMilestoneOutput -match 'Create milestone 4\.152\.1 verified') `
    'A pushed missing milestone was not verified.'
$callsBeforeExistingMilestone = $script:FakeGhCalls.Count
$null = Ensure-GitHubReleaseMilestone `
    -Repository 'dotnet/SkiaSharp' `
    -Title '4.152.1' `
    -Milestones $pushMilestoneMap `
    -Push
Assert-Equal $callsBeforeExistingMilestone $script:FakeGhCalls.Count `
    'An existing release milestone triggered another GitHub request.'
$script:FakeGhScenario = 'create-milestone-race'
$racedMilestoneMap = @{}
$racedMilestoneOutput = @(
    Ensure-GitHubReleaseMilestone `
        -Repository 'dotnet/SkiaSharp' `
        -Title '4.152.1' `
        -Milestones $racedMilestoneMap `
        -Push 6>&1
) -join "`n"
Assert-Equal 98 $racedMilestoneMap['4.152.1'].number `
    'A concurrently created milestone was not refreshed into the planning map.'
Assert-True ($racedMilestoneOutput -match 'created concurrently and verified') `
    'A concurrent milestone creation was not reported as verified.'
$script:FakeGhScenario = 'read'

$openItems = Get-OpenMilestoneItems -Repository 'dotnet/SkiaSharp' -MilestoneNumber 70
Assert-Equal @('issue', 'pull-request') @($openItems.Kind) 'Issues and pull requests were not distinguished.'
Assert-Equal @(12, 13, 34, 56) @(Get-LinkedIssues -Repository 'dotnet/SkiaSharp' -PullRequest 77) `
    'GitHub references and visible closing keywords were not combined without HTML comment examples.'
Assert-Equal @(12, 13, 64) @(Get-LinkedIssues -Repository 'dotnet/SkiaSharp' -PullRequest 78) `
    'An unterminated HTML comment was treated as a closing reference.'
Assert-Equal @(12, 13) @(Get-LinkedIssues -Repository 'dotnet/SkiaSharp' -PullRequest 5213) `
    'The PR #5213 description treated its inline example as a real closing reference.'

foreach ($bodyCase in @(
    [pscustomobject] @{
        Name = 'inline code spans with variable delimiters'
        Body = 'Fixes #34; `Fixes #123`; ``Closes #124 with `nested` ticks``; ```Resolves #125```. Resolved: #56'
        Expected = @(12, 13, 34, 56)
    },
    [pscustomobject] @{
        Name = 'multiline code spans'
        Body = "``Fixes`n#123`` and Closes #64"
        Expected = @(12, 13, 64)
    },
    [pscustomobject] @{
        Name = 'backtick fences with shorter embedded delimiters'
        Body = @'
Fixes #34
````markdown
Fixes #123
```
Closes #124
`````
Resolves #56
'@
        Expected = @(12, 13, 34, 56)
    },
    [pscustomobject] @{
        Name = 'tilde fences with indentation and mismatched fence characters'
        Body = @'
Closes #64
  ~~~~text
Fixes #123
`````
Resolves #124
~~~
Closes #125
  ~~~~~
Fixes #65
'@
        Expected = @(12, 13, 64, 65)
    },
    [pscustomobject] @{
        Name = 'unterminated fences'
        Body = "Fixes #66`n~~~`nCloses #123"
        Expected = @(12, 13, 66)
    },
    [pscustomobject] @{
        Name = 'comments and inline examples together'
        Body = '<!-- Fixes #123 --> Fixes #34; `Closes #124`; <!-- Resolves #125'
        Expected = @(12, 13, 34)
    },
    [pscustomobject] @{
        Name = 'unmatched inline backticks remain visible text'
        Body = 'A stray ` character. Fixes #34'
        Expected = @(12, 13, 34)
    }
)) {
    $script:LinkedIssueBody = $bodyCase.Body
    Assert-Equal $bodyCase.Expected @(Get-LinkedIssues -Repository 'dotnet/SkiaSharp' -PullRequest 79) `
        "Closing reference scanning failed for $($bodyCase.Name)."
}
$script:LinkedIssueBody = 'Fixes #34, fixes #34, closes #12; resolves #90; fixes #91.'
$callsBeforeFallbackValidation = $script:FakeGhCalls.Count
$fallbackResults = @(Get-LinkedIssues -Repository 'dotnet/SkiaSharp' -PullRequest 79 3>&1)
$fallbackWarnings = @($fallbackResults | Where-Object { $_ -is [Management.Automation.WarningRecord] })
Assert-Equal @(12, 13, 34) @($fallbackResults | Where-Object { $_ -is [int] }) `
    'A fallback closing directive accepted a pull request or nonexistent issue.'
Assert-Equal 2 $fallbackWarnings.Count 'Skipped fallback targets were not explicitly warned about.'
Assert-True (($fallbackWarnings -join "`n") -match 'pull request #79.*#90.*pull request' -and
    ($fallbackWarnings -join "`n") -match 'pull request #79.*#91.*HTTP 404') `
    'Fallback warnings did not identify the source PR, invalid target, and reason.'
$fallbackCalls = @($script:FakeGhCalls | Select-Object -Skip $callsBeforeFallbackValidation)
Assert-Equal 1 @($fallbackCalls | Where-Object { $_ -match 'issues/34$' }).Count `
    'Duplicate fallback references triggered repeated issue validation.'
Assert-Equal 0 @($fallbackCalls | Where-Object { $_ -match 'issues/(12|13)$' }).Count `
    'Authoritative GraphQL references were unnecessarily revalidated as fallback candidates.'

$script:LinkedIssueBody = 'Fixes #92'
foreach ($failure in @(
    'original authentication failure (HTTP 401)',
    'original authorization failure (HTTP 403)',
    'original server failure (HTTP 500)',
    'original network failure: connection refused'
)) {
    $script:FallbackFailure = $failure
    Assert-Throws {
        Get-LinkedIssues -Repository 'dotnet/SkiaSharp' -PullRequest 79
    } ([regex]::Escape($failure)) 'A fallback lookup silently ignored an operational GitHub failure.'
}
$linkedIssueOwner = Get-LinkedIssueOwner `
    -Repository 'dotnet/SkiaSharp' `
    -Issue 12 `
    -ViaPullRequest 77 `
    -PullRequestOwners @{
        77 = [pscustomobject] @{ Title = '4.153.0-preview.1'; SortKey = '153'; Tag = 'm153' }
        88 = [pscustomobject] @{ Title = '4.152.0-rc.1'; SortKey = '152'; Tag = 'm152' }
    }
Assert-Equal '4.152.0-rc.1' $linkedIssueOwner.Title `
    'A linked issue did not select its lowest semantic owner across closing pull requests.'

$callsBeforeDryRun = $script:FakeGhCalls.Count
$dryRunOutput = @(
    Invoke-GitHubMutation -Arguments @('api', 'repos/dotnet/SkiaSharp/milestones/70', '-X', 'PATCH', '-f', 'state=closed') `
        -Description 'Close milestone' 6>&1
) -join "`n"
Assert-Equal $callsBeforeDryRun $script:FakeGhCalls.Count 'A dry-run mutation invoked gh.'
Assert-True ($dryRunOutput -match 'Skipping: gh api .*state=closed.*requires -Push') `
    'A dry-run did not log the exact skipped mutation.'

$script:FakeGhScenario = 'apply'
$pushOperation = [pscustomobject] @{
    Title = '4.152.0-preview.1'
    Number = 1
    OpenItems = @([pscustomobject] @{ Number = 99; Kind = 'issue' })
    MoveTo = '4.152.0-preview.2'
}
$pushMilestones = @{
    '4.152.0-preview.1' = [pscustomobject] @{ number = 1; state = 'open' }
    '4.152.0-preview.2' = [pscustomobject] @{ number = 2; state = 'open' }
}
$Push = $true
$writeRemote = $true
try {
    Complete-GitHubMilestone -Repository 'dotnet/SkiaSharp' -Operation $pushOperation -Milestones $pushMilestones
} finally {
    $Push = $false
    $writeRemote = $false
}
Assert-Equal '4.152.0-preview.2' $script:FakeItemMilestone 'The fake-gh apply path did not move open work.'
Assert-Equal 'closed' $script:FakeMilestoneState 'The fake-gh apply path did not close the emptied milestone.'

$script:FakeGhScenario = 'assignment-race'
$script:FakeLiveReleaseTags = @(
    'v4.153.0-preview.1.26454.6',
    'v4.154.0-preview.1.26454.9'
)
$racedOperation = [pscustomobject] @{
    Kind = 'pull-request'
    Number = 4826
    ViaPullRequest = $null
    FromMilestone = ''
    ToMilestone = '4.154.0-preview.1'
    ToMilestoneNumber = 75
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $racedOperation `
        -PlanningTags $script:FakeLiveReleaseTags `
        -Milestones @{
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
            '4.154.0-preview.1' = [pscustomobject] @{ number = 75; state = 'closed' }
        } `
        -Push
} 'Refusing to move pull-request #4826' `
    'A concurrent earlier shipped assignment was not revalidated before PATCH.'

$script:FakeGhScenario = 'closure-race'
$script:FakeLiveReleaseTags = @('v4.153.0-preview.1.26454.6')
$closureRacedOperation = [pscustomobject] @{
    Kind = 'pull-request'
    Number = 6000
    ViaPullRequest = $null
    FromMilestone = '4.152.0-preview.1'
    ToMilestone = '4.153.0-preview.1'
    ToMilestoneNumber = 74
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $closureRacedOperation `
        -PlanningTags $script:FakeLiveReleaseTags `
        -Milestones @{
            '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
        } `
        -Push
} 'Refusing to move pull-request #6000' `
    'A source milestone closed after planning was not revalidated before PATCH.'

$script:FakeGhScenario = 'shipment-race'
$script:FakeLiveReleaseTags = @(
    'v4.152.0-preview.1.26426.14',
    'v4.153.0-preview.1.26454.6'
)
$shipmentRacedOperation = [pscustomobject] @{
    Kind = 'pull-request'
    Number = 6001
    ViaPullRequest = $null
    FromMilestone = '4.152.0-preview.1'
    ToMilestone = '4.153.0-preview.1'
    ToMilestoneNumber = 74
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $shipmentRacedOperation `
        -PlanningTags @('v4.153.0-preview.1.26454.6') `
        -Milestones @{
            '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
        } `
        -Push
} 'Refusing to move pull-request #6001.*shipped as v4.152.0-preview.1.26426.14' `
    'A source milestone shipped after planning was not revalidated before PATCH.'

$script:FakeGhScenario = 'post-write-shipment-race'
$script:FakeItemMilestone = '4.152.0-preview.1'
$script:FakeLiveReleaseTagReads = 0
$script:FakeLiveReleaseTags = @('v4.153.0-preview.1.26454.6')
$script:FakeTargetOwnsRelease = $false
$postWriteRacedOperation = [pscustomobject] @{
    Kind = 'pull-request'
    Number = 6002
    ViaPullRequest = $null
    FromMilestone = '4.152.0-preview.1'
    FromMilestoneNumber = 72
    ToMilestone = '4.153.0-preview.1'
    ToMilestoneNumber = 74
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $postWriteRacedOperation `
        -PlanningTags $script:FakeLiveReleaseTags `
        -Milestones @{
            '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
        } `
        -Push
} 'Release ownership changed during mutation.*assignment was restored' `
    'A source milestone shipped between revalidation and PATCH without restoring the assignment.'
Assert-Equal '4.152.0-preview.1' $script:FakeItemMilestone `
    'A raced assignment was not restored to its newly shipped source milestone.'

$script:FakeGhScenario = 'ownership-race'
$script:FakeLiveReleaseTags = @(
    'v4.152.0-preview.1.26426.14',
    'v4.153.0-preview.1.26454.6'
)
$script:FakeTargetOwnsRelease = $false
$ownershipRacedOperation = [pscustomobject] @{
    Kind = 'pull-request'
    Number = 6003
    ViaPullRequest = $null
    FromMilestone = ''
    FromMilestoneNumber = $null
    ToMilestone = '4.153.0-preview.1'
    ToMilestoneNumber = 74
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $ownershipRacedOperation `
        -PlanningTags @('v4.153.0-preview.1.26454.6') `
        -Milestones @{
            '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
        } `
        -Push
} 'Release ownership changed after planning.*no longer owns pull request #6003' `
    'A new predecessor tag did not invalidate an unassigned item before PATCH.'

$script:FakeGhScenario = 'issue-ownership-race'
$script:FakeOwnershipKind = ''
$script:FakeLiveReleaseTags = @(
    'v4.152.0-preview.1.26426.14',
    'v4.153.0-preview.1.26454.6'
)
$script:FakeTargetOwnsRelease = $false
$issueOwnershipRacedOperation = [pscustomobject] @{
    Kind = 'issue'
    Number = 6005
    ViaPullRequest = 7000
    FromMilestone = ''
    FromMilestoneNumber = $null
    ToMilestone = '4.153.0-preview.1'
    ToMilestoneNumber = 74
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $issueOwnershipRacedOperation `
        -PlanningTags @('v4.153.0-preview.1.26454.6') `
        -Milestones @{
            '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
        } `
        -Push
} 'Release ownership changed after planning.*issue #6005 across its shipped closing pull requests' `
    'A newly shipped earlier closing PR did not invalidate an issue assignment before PATCH.'
Assert-Equal 'issue' $script:FakeOwnershipKind `
    'Issue ownership revalidation used only the originally observed closing pull request.'

$script:FakeGhScenario = 'post-write-unassigned-race'
$script:FakeItemMilestone = ''
$script:FakeLiveReleaseTagReads = 0
$script:FakeLiveReleaseTags = @('v4.153.0-preview.1.26454.6')
$script:FakeTargetOwnsRelease = $false
$postWriteUnassignedOperation = [pscustomobject] @{
    Kind = 'pull-request'
    Number = 6004
    ViaPullRequest = $null
    FromMilestone = ''
    FromMilestoneNumber = $null
    ToMilestone = '4.153.0-preview.1'
    ToMilestoneNumber = 74
}
Assert-Throws {
    Set-PlannedReleaseAssignment `
        -Root 'fake-root' `
        -Repository 'dotnet/SkiaSharp' `
        -Item $postWriteUnassignedOperation `
        -PlanningTags $script:FakeLiveReleaseTags `
        -Milestones @{
            '4.152.0-preview.1' = [pscustomobject] @{ number = 72; state = 'open' }
            '4.153.0-preview.1' = [pscustomobject] @{ number = 74; state = 'closed' }
        } `
        -Push
} 'Release ownership changed during mutation.*assignment was restored' `
    'A new predecessor tag during PATCH did not restore an originally unassigned item.'
Assert-Equal '' $script:FakeItemMilestone `
    'A raced unassigned item was not restored to having no milestone.'

$script:FakeGhScenario = 'new-item'
Assert-Throws {
    Wait-MilestoneMoves -Repository 'dotnet/SkiaSharp' -MilestoneNumber 1 -MovedNumbers @(99)
} 'gained open items.*issue #101' 'A newly appeared item did not block milestone closure.'

$script:FakeGhScenario = 'duplicate'
Assert-Throws {
    $null = Get-GitHubMilestoneMap -Repository 'dotnet/SkiaSharp'
} 'Multiple milestones' 'Ambiguous duplicate milestone titles were not rejected.'

Remove-Item Function:\gh
Write-Output "All $script:TestsRun publishing milestone tests passed."
