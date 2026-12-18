$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Import-Module (Join-Path $PSScriptRoot 'Git.Common.psm1')
Import-Module (Join-Path $PSScriptRoot 'GitHub.Common.psm1')

# Shared repository paths and release contracts.
New-Variable -Scope Script -Option ReadOnly -Name ReleaseRepository -Value 'dotnet/SkiaSharp'
New-Variable -Scope Script -Option ReadOnly -Name ReleaseSkiaRemote -Value 'https://github.com/dotnet/skia.git'
New-Variable -Scope Script -Option ReadOnly -Name ReleaseSkiaPath -Value 'externals/skia'
New-Variable -Scope Script -Option ReadOnly -Name ReleaseVariablesPath -Value 'scripts/azure-templates-variables.yml'
New-Variable -Scope Script -Option ReadOnly -Name ReleaseVersionsPath -Value 'scripts/VERSIONS.txt'

# Writes one concise publishing state transition.
function Write-ReleaseStatus([string] $State, [string] $Message) {
    Write-Host "[$State] $Message"
}

# Reads the managed SkiaSharp major version and current Skia milestone.
function Get-RepositoryReleaseVersion([string] $Root) {
    $path = Join-Path $Root $ReleaseVersionsPath
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "$ReleaseVersionsPath does not exist."
    }
    $major = $null
    $milestone = $null
    foreach ($line in Get-Content -LiteralPath $path) {
        if ($line -match '^\s*SkiaSharp\s+nuget\s+(?<major>\d+)\.') {
            $major = [int] $Matches.major
        } elseif ($line -match '^\s*libSkiaSharp\s+milestone\s+(?<milestone>\d+)\s*$') {
            $milestone = [int] $Matches.milestone
        }
    }
    if ($null -eq $major -or $null -eq $milestone) {
        throw "Could not read SkiaSharp/libSkiaSharp versions from $path."
    }
    return [pscustomobject] @{ Major = $major; Milestone = $milestone }
}

# Pushes one explicit release branch, or reports the skipped command.
function Push-ReleaseBranch(
    [string] $Root,
    [string] $Remote,
    [string] $Branch,
    [string] $LocalSha,
    [string] $RemoteSha,
    [string] $Description,
    [switch] $Push
) {
    if ($RemoteSha) {
        Write-ReleaseStatus ready "$Description $Branch is already pushed at $RemoteSha."
        return
    }
    if (!$Push) {
        Write-ReleaseStatus skipped (
            "Skipping: git -C $Root push $Remote $Branch`:refs/heads/$Branch (requires -Push).")
        return
    }
    if (!$LocalSha) {
        throw "$Description $Branch has no local commit to push."
    }

    $null = Invoke-Git `
        -Root $Root `
        -Arguments @('push', $Remote, "$Branch`:refs/heads/$Branch") `
        -WriteOutput
    $actual = Get-RemoteBranchSha -Root $Root -Remote $Remote -Branch $Branch
    if ($actual -ne $LocalSha) {
        throw "$Description $Branch push verification failed."
    }
    Write-ReleaseStatus pushed "$Description $Branch is at $actual."
}

# Parses a release branch or milestone title into its shipping-order identity.
function ConvertTo-ReleaseMilestone([string] $Value) {
    $match = [regex]::Match(
        $Value,
        '^(?:release/)?(?<numeric>\d+\.\d+\.\d+(?:\.\d+)?)(?:-(?<channel>preview|rc)\.(?<iteration>\d+))?$')
    if (!$match.Success) {
        return $null
    }
    $numericText = $match.Groups['numeric'].Value
    $parts = @($numericText.Split('.') | ForEach-Object { [int] $_ })
    $hotfix = if ($parts.Count -eq 4) { $parts[3] } else { 0 }
    $channel = if ($match.Groups['channel'].Success) { $match.Groups['channel'].Value } else { $null }
    $iteration = if ($match.Groups['iteration'].Success) { [int] $match.Groups['iteration'].Value } else { 0 }
    $channelRank = switch ($channel) {
        'preview' { 0 }
        'rc' { 1 }
        default { 2 }
    }
    $title = $numericText
    if ($channel) {
        $title += "-$channel.$iteration"
    }
    return [pscustomobject] @{
        Title = $title
        Numeric = $numericText
        NumericKey = '{0:D10}.{1:D10}.{2:D10}.{3:D10}' -f $parts[0], $parts[1], $parts[2], $hotfix
        Channel = $channel
        SortKey = '{0:D10}.{1:D10}.{2:D10}.{3:D10}.{4:D2}.{5:D10}' -f
            $parts[0], $parts[1], $parts[2], $hotfix, $channelRank, $iteration
    }
}

# Selects the greatest exact NuGet tag that shipped a milestone.
function Get-ShippedTag([string] $Title, [string[]] $Tags) {
    if ($Title -match '-(?:preview|rc)\.') {
        $pattern = '^v' + [regex]::Escape($Title) + '\.(?<first>\d+)(?:\.(?<second>\d+))?$'
        $tagMatches = foreach ($tag in $Tags) {
            $match = [regex]::Match($tag, $pattern)
            if ($match.Success) {
                [pscustomobject] @{
                    Tag = $tag
                    First = [long] $match.Groups['first'].Value
                    Second = if ($match.Groups['second'].Success) {
                        [long] $match.Groups['second'].Value
                    } else {
                        [long] -1
                    }
                }
            }
        }
        return ($tagMatches | Sort-Object First, Second -Descending | Select-Object -First 1).Tag
    }
    $exact = "v$Title"
    if ($Tags -contains $exact) {
        return $exact
    }
    return $null
}

# Reads all non-peeled remote release tags.
function Get-RemoteReleaseTags([string] $Root) {
    $output = (Invoke-Git -Root $Root -Arguments @('ls-remote', '--tags', 'origin', 'refs/tags/v*')).Output
    $tags = foreach ($line in @($output -split "`r?`n")) {
        if ($line -and $line -match '^[^\s]+\s+refs/tags/(?<tag>.+)$' -and !$Matches.tag.EndsWith('^{}')) {
            $Matches.tag
        }
    }
    return @($tags | Sort-Object -Unique)
}

# Parses an exact shipped tag into the same global release topology used by
# release_notes/common.py. Decorative legacy tags are not release boundaries.
function ConvertTo-ExactReleaseTag([string] $Tag) {
    $match = [regex]::Match(
        $Tag,
        '^v(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?:\.(?<hotfix>\d+))?' +
            '(?:-(?<channel>preview|rc)\.(?<iteration>\d+)' +
            '(?:\.(?<build1>\d+)(?:\.(?<build2>\d+))?)?)?$')
    if (!$match.Success) {
        return $null
    }
    $channel = if ($match.Groups['channel'].Success) {
        $match.Groups['channel'].Value
    } else {
        $null
    }
    $channelRank = switch ($channel) {
        'preview' { 0 }
        'rc' { 1 }
        default { 2 }
    }
    $value = {
        param([string] $Name)
        if ($match.Groups[$Name].Success) { [long] $match.Groups[$Name].Value } else { [long] 0 }
    }
    $sortKey = '{0:D10}.{1:D10}.{2:D10}.{3:D10}.{4:D2}.{5:D10}.{6:D20}.{7:D20}' -f
        (& $value 'major'), (& $value 'minor'), (& $value 'patch'), (& $value 'hotfix'),
        $channelRank, (& $value 'iteration'), (& $value 'build1'), (& $value 'build2')
    return [pscustomobject] @{
        Tag = $Tag
        SortKey = $sortKey
    }
}

# Selects the immediately preceding exact shipment across preview, RC, stable,
# patch, and parallel release lines. Ordering is semantic release topology, not
# GitHub's "latest stable" heuristic or wall-clock publication order.
function Get-PreviousShippedTag([string] $Tag, [string[]] $Tags) {
    $current = ConvertTo-ExactReleaseTag $Tag
    if (!$current) {
        throw "$Tag is not an exact shipped release tag."
    }
    $candidates = foreach ($candidateTag in $Tags) {
        $candidate = ConvertTo-ExactReleaseTag $candidateTag
        if ($candidate -and $candidate.SortKey -lt $current.SortKey) {
            $candidate
        }
    }
    return ($candidates | Sort-Object SortKey -Descending | Select-Object -First 1).Tag
}

# Assigns one issue or pull request to a milestone and verifies remote writes.
function Set-GitHubItemMilestone(
    [string] $Repository,
    [int] $Number,
    [int] $MilestoneNumber,
    [string] $MilestoneTitle,
    [string] $Description,
    [switch] $Push
) {
    $arguments = @('api', "repos/$Repository/issues/$Number", '-X', 'PATCH', '-F', "milestone=$MilestoneNumber")
    $null = Invoke-GitHubMutation -Arguments $arguments -Description $Description -Push:$Push
    if ($Push) {
        $actual = Get-GitHubIssue -Repository $Repository -Number $Number
        if ([string] $actual.milestone.title -ne $MilestoneTitle) {
            throw "GitHub item #$Number milestone update could not be verified."
        }
        Write-ReleaseStatus applied "$Description verified."
    }
}

# Parses an exact public package version into branch, tag, and title identities.
function Get-ReleaseIdentity([string] $PublicVersion) {
    $prerelease = [regex]::Match(
        $PublicVersion,
        '^(?<numeric>\d+\.\d+\.\d+(?:\.\d+)?)-(?<channel>preview|rc)\.' +
            '(?<iteration>[1-9]\d*)\.(?<build>\d+(?:\.\d+)?)$')
    if ($prerelease.Success) {
        $numeric = $prerelease.Groups['numeric'].Value
        $channel = $prerelease.Groups['channel'].Value
        $iteration = $prerelease.Groups['iteration'].Value
        $identity = "$numeric-$channel.$iteration"
        $channelTitle = if ($channel -eq 'rc') { 'RC' } else { 'Preview' }
        return [pscustomobject] @{
            Numeric = $numeric
            Branch = "release/$identity"
            Tag = "v$PublicVersion"
            Title = "Version $numeric ($channelTitle $iteration)"
            IsPrerelease = $true
        }
    }

    if ($PublicVersion -match '^\d+\.\d+\.\d+(?:\.\d+)?$') {
        return [pscustomobject] @{
            Numeric = $PublicVersion
            Branch = "release/$PublicVersion"
            Tag = "v$PublicVersion"
            Title = "Version $PublicVersion"
            IsPrerelease = $false
        }
    }

    throw "Version must be stable X.Y.Z[.F] or an exact public X.Y.Z[.F]-(preview|rc).N.BUILD version."
}

# Lists public versions using the same evidence sources as publication checks.
function Get-NuGetPackageVersions([string] $PackageId) {
    $index = Get-NuGetVersionIndex -PackageId $PackageId -Cache @{}
    if (!$index.Available) {
        throw $index.Message
    }
    return @($index.Versions)
}

# The gallery's initial history is shortened; load its full table before discovery.
function Get-NuGetWebsiteVersions([string] $PackageId, [string] $PackageVersion = '') {
    $uri = "https://www.nuget.org/packages/$([uri]::EscapeDataString($PackageId))"
    if ($PackageVersion) { $uri += "/$([uri]::EscapeDataString($PackageVersion))" }
    try {
        $page = Invoke-WebRequest -Uri $uri -SessionVariable session -TimeoutSec 30
    } catch {
        if ($_.Exception.Response -and [int] $_.Exception.Response.StatusCode -eq 404) {
            return @()
        }
        throw
    }
    $html = [Net.WebUtility]::HtmlDecode($page.Content)
    $head = [regex]::Match($html, '(?is)<head\b[^>]*>(.*?)</head>').Groups[1].Value
    $title = [regex]::Match(
        $head, '(?is)<meta\b[^>]*property=["'']og:title["'']\s+content=["'']([^"'']+)["'']').Groups[1].Value
    $identity = [regex]::Match($title, '(?i)^' + [regex]::Escape($PackageId) + ' (\S+)$')
    if (!$identity.Success) {
        throw "NuGet website did not identify $PackageId."
    }
    $version = $identity.Groups[1].Value
    if ($PackageVersion) {
        if ($version -ieq $PackageVersion) { return @($version) }
        # A nonexistent version returns HTTP 200 with the latest version's page.
        if ($html.Contains("The specified version $PackageVersion was not found.")) { return @() }
        throw "NuGet website returned $PackageId $version instead of $PackageVersion."
    }
    $table = [regex]::Match(
        $html,
        '(?is)<table\b[^>]*aria-label=["'']Version History of ' +
            [regex]::Escape($PackageId) + '["''][^>]*>(.*?)</table>').Groups[1].Value
    if (!$table) {
        throw "NuGet website did not provide version history for $PackageId."
    }
    if ($html -match 'id=["'']load-more-versions["'']') {
        $token = ($page.InputFields | Where-Object name -eq '__RequestVerificationToken').value
        if (!$token) { throw 'NuGet website did not provide its version-history request token.' }
        $table = (Invoke-WebRequest -Uri "$uri/$version/versiontable" -Method Post `
            -WebSession $session -Body @{ __RequestVerificationToken = $token } -TimeoutSec 30).Content
        if ($table -notmatch '(?is)<tbody\b.*</tbody>') {
            throw "NuGet website returned incomplete version history for $PackageId."
        }
    }
    $versions = @([regex]::Matches(
        $table, '(?i)href=["'']/packages/' + [regex]::Escape($PackageId) + '/([^/"''?#]+)["'']') |
        ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    if (!$versions.Count) { throw "NuGet website version history for $PackageId was empty." }
    return $versions
}

# Reads only the shipping NuGet rows, at the shipment's source revision.
function ConvertFrom-ReleasePackageVersions([string] $Text, [string] $PublicVersion) {
    $release = Get-ReleaseIdentity $PublicVersion
    $suffix = $PublicVersion.Substring($release.Numeric.Length)
    $packages = @{}
    foreach ($line in $Text -split "`r?`n") {
        if ($line -match '^\s*(#|$)') { continue }
        if ($line -match '^\s*(?<id>\S+)\s+nuget\s+(?<version>\d+\.\d+\.\d+(?:\.\d+)?)\s*$') {
            $id = $Matches.id
            $version = $Matches.version
            if ($packages.ContainsKey($id)) {
                throw "Duplicate NuGet package $id in scripts/VERSIONS.txt."
            }
            $packages[$id] = $version
        } elseif ($line -match '^\s*\S+\s+nuget\s+') {
            throw "Invalid NuGet row in scripts/VERSIONS.txt: $line"
        }
    }
    if ($packages['SkiaSharp'] -ne $release.Numeric -or !$packages.ContainsKey('HarfBuzzSharp')) {
        throw "scripts/VERSIONS.txt does not identify both package families for $PublicVersion."
    }
    return @(foreach ($id in $packages.Keys | Sort-Object) {
        # NuGet normalizes a zero fourth numeric component away.
        $version = $packages[$id] -replace '^(\d+\.\d+\.\d+)\.0$', '$1'
        [pscustomobject] @{ Id = $id; Version = "$version$suffix" }
    })
}

function Get-ReleaseExpectedPackages([string] $Root, [string] $Commit, [string] $PublicVersion) {
    $text = Get-GitFileText -Root $Root -Commit $Commit -Path $ReleaseVersionsPath
    $packages = @(ConvertFrom-ReleasePackageVersions -Text $text -PublicVersion $PublicVersion)
    $sourceFiles = (Invoke-Git -Root $Root -Arguments @('ls-tree', '--name-only', "${Commit}:source")).Output
    $filters = @($sourceFiles -split "`r?`n" | Where-Object { $_ -ieq 'SkiaSharpSource.windows.slnf' })
    if ($filters.Count -ne 1) {
        throw "Cannot identify the Windows shipping pack filter at $Commit."
    }
    # Windows includes both families' cross-platform packages. A version row can
    # precede inclusion of its project in the shipping solution.
    $filter = Get-GitFileText -Root $Root -Commit $Commit -Path "source/$($filters[0])" | ConvertFrom-Json
    $packedIds = @($filter.solution.projects | ForEach-Object {
        [IO.Path]::GetFileNameWithoutExtension(($_ -replace '\\', '/'))
    })
    $shipping = @($packages | Where-Object Id -in $packedIds)
    if ('SkiaSharp' -notin $shipping.Id -or 'HarfBuzzSharp' -notin $shipping.Id) {
        throw "The shipping pack filter at $Commit does not include both package families."
    }
    return $shipping
}

# Cache catalogue successes and failures for one audit, rather than downloading packages.
function Get-NuGetVersionIndex([string] $PackageId, [hashtable] $Cache) {
    if (!$Cache.ContainsKey($PackageId)) {
        $failures = [Collections.Generic.List[string]]::new()
        foreach ($source in @('v3', 'v2', 'website')) {
            $uri = switch ($source) {
                'v3' { "https://api.nuget.org/v3-flatcontainer/$($PackageId.ToLowerInvariant())/index.json" }
                'v2' { "https://www.nuget.org/api/v2/package-versions/$([uri]::EscapeDataString($PackageId))?includePrerelease=true&semVerLevel=2.0.0" }
                'website' { "https://www.nuget.org/packages/$([uri]::EscapeDataString($PackageId))" }
            }
            try {
                $versions = @(switch ($source) {
                    'v3' {
                        $response = Invoke-RestMethod -Uri $uri -TimeoutSec 30
                        if ($null -eq $response.versions) {
                            throw "NuGet catalogue for $PackageId does not contain a versions array."
                        }
                        $response.versions | ForEach-Object { [string] $_ }
                    }
                    'v2' {
                        $response = ConvertFrom-Json -InputObject (Invoke-WebRequest -Uri $uri -TimeoutSec 30).Content -NoEnumerate
                        if ($response -isnot [array] -or @($response | Where-Object { $_ -isnot [string] }).Count) {
                            throw "NuGet v2 catalogue for $PackageId is not a version array."
                        }
                        $response | ForEach-Object { $_ -replace '^(\d+\.\d+\.\d+)\.0(?=-|$)', '$1' }
                    }
                    'website' { Get-NuGetWebsiteVersions -PackageId $PackageId }
                })
            } catch {
                if ($source -ne 'v3' -or !$_.Exception.Response -or [int] $_.Exception.Response.StatusCode -ne 404) {
                    $failures.Add("$source ($uri): $($_.Exception.Message)")
                    continue
                }
                $versions = @()
            }
            $Cache[$PackageId] = [pscustomobject] @{
                Available = $true; Versions = $versions
                Source = $source; Url = $uri; Message = $failures -join '; '
            }
            break
        }
        if (!$Cache.ContainsKey($PackageId)) {
            $Cache[$PackageId] = [pscustomobject] @{
                Available = $false; Versions = @()
                Source = $null; Url = $uri; Message = $failures -join '; '
            }
        }
    }
    return $Cache[$PackageId]
}

function Get-NuGetPublication([object[]] $ExpectedPackages, [hashtable] $Cache = @{}) {
    if (!$ExpectedPackages.Count) {
        throw 'A publication check requires a nonempty expected shipping package set.'
    }
    $checks = @(foreach ($package in $ExpectedPackages) {
        $index = Get-NuGetVersionIndex -PackageId $package.Id -Cache $Cache
        $status = if (!$index.Available) { 'unavailable' } elseif ($package.Version -in $index.Versions) {
            'present'
        } else { 'missing' }
        $url = "https://api.nuget.org/v3-flatcontainer/$($package.Id.ToLowerInvariant())/$($package.Version.ToLowerInvariant())/$($package.Id.ToLowerInvariant()).nuspec"
        $message = $index.Message
        if ($index.Source -in @('v2', 'website')) {
            $url = $index.Url
            # Gallery history omits unlisted versions; absence needs an exact check.
            if ($status -eq 'missing') {
                $url = "https://www.nuget.org/packages/$($package.Id)/$($package.Version)"
                try {
                    $found = @(Get-NuGetWebsiteVersions -PackageId $package.Id -PackageVersion $package.Version)
                    if ($package.Version -in $found) { $status = 'present' }
                } catch {
                    $status = 'unavailable'
                    $message += "; website ($url): $($_.Exception.Message)"
                }
            }
        }
        [pscustomobject] @{
            Id = $package.Id
            Version = $package.Version
            State = $status
            Url = $url
            Message = $message
        }
    })
    $present = @($checks | Where-Object State -eq 'present')
    $missing = @($checks | Where-Object State -eq 'missing')
    $unavailable = @($checks | Where-Object State -eq 'unavailable')
    $state = if ($unavailable.Count) { 'unavailable' } elseif (!$missing.Count) { 'complete' } elseif (
        $present.Count
    ) { 'partial' } else { 'missing' }
    return [pscustomobject] @{
        State = $state
        Available = !$unavailable.Count
        ExpectedCount = $checks.Count
        PublishedCount = $present.Count
        MissingPackages = $missing
        UnavailablePackages = $unavailable
        Packages = $checks
    }
}

# Resolves a prerelease identity to its one exact public NuGet package version.
function Resolve-NuGetPackageVersion([string] $PackageId, [string] $Version) {
    if ($Version -notmatch '^\d+\.\d+\.\d+(?:\.\d+)?-(?:preview|rc)\.[1-9]\d*$') {
        return $Version
    }

    $index = Get-NuGetVersionIndex -PackageId $PackageId -Cache @{}
    if (!$index.Available) { throw $index.Message }
    if ($index.Source -in @('v2', 'website')) {
        throw 'Fallback catalogues omit unlisted versions; supply the exact public NuGet version.'
    }
    $versionsFound = @(
        $index.Versions |
            Where-Object { $_ -match "^$([regex]::Escape($Version))\.\d+(?:\.\d+)?$" }
    )
    if ($versionsFound.Count -ne 1) {
        $found = if ($versionsFound) { $versionsFound -join ', ' } else { 'none' }
        throw "$PackageId $Version must match exactly one public NuGet version; found $found."
    }
    return $versionsFound[0]
}

# Read only the ZIP directory and nuspec, never the multi-megabyte package payload.
function Get-NuGetPackageRange([string] $Uri, [string] $Range, [string] $ETag = '') {
    $headers = @{ Range = $Range }
    if ($ETag) {
        $headers['If-Match'] = if ($ETag.StartsWith('"')) { $ETag } else { '"' + $ETag + '"' }
    }
    $response = Invoke-WebRequest -Uri $Uri -Headers $headers -TimeoutSec 30
    try {
        $contentRange = [regex]::Match(
            [string] $response.Headers['Content-Range'], '^bytes (\d+)-(\d+)/(\d+)$')
        $actualTag = [string] $response.Headers['ETag']
        if ([int] $response.StatusCode -ne 206 -or !$contentRange.Success -or !$actualTag -or
            ($ETag -and $actualTag -ne $ETag)) {
            throw 'NuGet package server did not return a consistent byte range.'
        }
        $start = [long] $contentRange.Groups[1].Value
        $end = [long] $contentRange.Groups[2].Value
        $length = [long] $contentRange.Groups[3].Value
        $requested = $Range.Substring('bytes='.Length).Split('-')
        $expectedStart = if (!$requested[0]) { [Math]::Max(0, $length - [long] $requested[1]) } else {
            [long] $requested[0]
        }
        $expectedEnd = if (!$requested[0]) { $length - 1 } else { [long] $requested[1] }
        if ($start -ne $expectedStart -or $end -ne $expectedEnd -or $end -ge $length -or
            $response.Content.LongLength -ne $end - $start + 1) {
            throw 'NuGet package server returned an incomplete or incorrect byte range.'
        }
        return [pscustomobject] @{
            Content = [byte[]] $response.Content; Start = $start; Length = $length; ETag = $actualTag
        }
    } finally {
        $response.RawContentStream.Dispose()
    }
}

function Get-NuGetV2Nuspec([string] $Uri) {
    # ZIP's end record is at most 22 bytes plus a 65535-byte comment.
    $tail = Get-NuGetPackageRange -Uri $Uri -Range 'bytes=-65557'
    $end = -1
    for ($i = $tail.Content.Length - 22; $i -ge 0; $i--) {
        if ([BitConverter]::ToUInt32($tail.Content, $i) -eq 0x06054b50 -and
            $i + 22 + [BitConverter]::ToUInt16($tail.Content, $i + 20) -eq $tail.Content.Length) {
            $end = $i
            break
        }
    }
    if ($end -lt 0) { throw 'NuGet package has no ZIP end record.' }
    $entries = [BitConverter]::ToUInt16($tail.Content, $end + 10)
    $directorySize = [long] [BitConverter]::ToUInt32($tail.Content, $end + 12)
    $directoryStart = [long] [BitConverter]::ToUInt32($tail.Content, $end + 16)
    if ([BitConverter]::ToUInt32($tail.Content, $end + 4) -ne 0 -or
        [BitConverter]::ToUInt16($tail.Content, $end + 8) -ne $entries -or
        $entries -eq [uint16]::MaxValue -or $directorySize -eq [uint32]::MaxValue -or
        $directoryStart -eq [uint32]::MaxValue) {
        throw 'ZIP64 or multi-disk NuGet packages are not supported for ranged nuspec reads.'
    }
    if ($directoryStart + $directorySize -gt $tail.Start + $end) {
        throw 'NuGet package ZIP directory is out of bounds.'
    }
    $directory = if ($directoryStart -ge $tail.Start) { $tail } else {
        Get-NuGetPackageRange -Uri $Uri -Range "bytes=$directoryStart-$($directoryStart + $directorySize - 1)" -ETag $tail.ETag
    }
    $offset = [int] ($directoryStart - $directory.Start)
    $directoryEnd = $offset + $directorySize
    $nuspecs = @(for ($i = 0; $i -lt $entries; $i++) {
        if ($offset + 46 -gt $directoryEnd -or
            [BitConverter]::ToUInt32($directory.Content, $offset) -ne 0x02014b50) {
            throw 'NuGet package has an invalid ZIP directory entry.'
        }
        $nameLength = [BitConverter]::ToUInt16($directory.Content, $offset + 28)
        $entryLength = 46 + $nameLength +
            [BitConverter]::ToUInt16($directory.Content, $offset + 30) +
            [BitConverter]::ToUInt16($directory.Content, $offset + 32)
        if ($offset + $entryLength -gt $directoryEnd) { throw 'NuGet package ZIP directory is truncated.' }
        $name = [Text.Encoding]::UTF8.GetString($directory.Content, $offset + 46, $nameLength)
        if ($name -match '^[^/]+\.nuspec$') {
            [pscustomobject] @{
                Name = $name
                Flags = [BitConverter]::ToUInt16($directory.Content, $offset + 8)
                Method = [BitConverter]::ToUInt16($directory.Content, $offset + 10)
                CompressedSize = [long] [BitConverter]::ToUInt32($directory.Content, $offset + 20)
                Size = [long] [BitConverter]::ToUInt32($directory.Content, $offset + 24)
                Offset = [long] [BitConverter]::ToUInt32($directory.Content, $offset + 42)
            }
        }
        $offset += $entryLength
    })
    if ($nuspecs.Count -ne 1) { throw 'Package must contain exactly one root nuspec.' }
    $nuspec = $nuspecs[0]
    if (($nuspec.Flags -band 1) -or $nuspec.Method -notin @(0, 8) -or !$nuspec.CompressedSize -or
        $nuspec.CompressedSize -ge [int]::MaxValue -or $nuspec.Size -ge [int]::MaxValue) {
        throw 'NuGet package nuspec uses an unsupported ZIP encoding or size.'
    }
    $header = Get-NuGetPackageRange -Uri $Uri -Range "bytes=$($nuspec.Offset)-$($nuspec.Offset + 29)" -ETag $tail.ETag
    if ([BitConverter]::ToUInt32($header.Content, 0) -ne 0x04034b50 -or
        [BitConverter]::ToUInt16($header.Content, 6) -ne $nuspec.Flags -or
        [BitConverter]::ToUInt16($header.Content, 8) -ne $nuspec.Method) {
        throw 'NuGet package nuspec local header does not match its directory.'
    }
    $nameLength = [BitConverter]::ToUInt16($header.Content, 26)
    $prefixSize = $nameLength + [BitConverter]::ToUInt16($header.Content, 28)
    $start = $nuspec.Offset + 30
    $payload = Get-NuGetPackageRange -Uri $Uri -Range "bytes=$start-$($start + $prefixSize + $nuspec.CompressedSize - 1)" -ETag $tail.ETag
    if ([Text.Encoding]::UTF8.GetString($payload.Content, 0, $nameLength) -ne $nuspec.Name) {
        throw 'NuGet package nuspec name does not match its directory.'
    }
    $compressed = [IO.MemoryStream]::new($payload.Content, $prefixSize, $nuspec.CompressedSize, $false)
    $input = if ($nuspec.Method -eq 8) {
        [IO.Compression.DeflateStream]::new($compressed, [IO.Compression.CompressionMode]::Decompress)
    } else { $compressed }
    $output = [IO.MemoryStream]::new()
    try {
        $input.CopyTo($output)
        if ($output.Length -ne $nuspec.Size) { throw 'NuGet package nuspec is truncated.' }
        $output.Position = 0
        $reader = [IO.StreamReader]::new($output, [Text.Encoding]::UTF8, $true, 1024, $true)
        try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally {
        $output.Dispose()
        $input.Dispose()
        $compressed.Dispose()
    }
}

# Reads the repository branch and commit from one public NuGet nuspec.
function Get-NuGetPackageSource([string] $PackageId, [string] $PackageVersion) {
    $lowerId = $PackageId.ToLowerInvariant()
    $lowerVersion = $PackageVersion.ToLowerInvariant()
    $uri = "https://api.nuget.org/v3-flatcontainer/$lowerId/$lowerVersion/$lowerId.nuspec"
    try {
        $content = (Invoke-WebRequest -Uri $uri -TimeoutSec 30).Content
    } catch {
        $primaryFailure = $_.Exception.Message
        $uri = "https://www.nuget.org/api/v2/package/$([uri]::EscapeDataString($PackageId))/$([uri]::EscapeDataString($PackageVersion))"
        try {
            $content = Get-NuGetV2Nuspec -Uri $uri
        } catch {
            throw "Cannot read $PackageId $PackageVersion source provenance. v3: $primaryFailure; v2: $($_.Exception.Message). The website cannot verify a repository branch and commit."
        }
    }
    [xml] $xml = $content
    $metadata = $xml.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']")
    $nuspecVersion = if ($metadata) { $metadata.SelectSingleNode("*[local-name()='version']").InnerText }
    $normalizedVersion = $nuspecVersion -replace '^(\d+\.\d+\.\d+)\.0(?=-|$)', '$1'
    if (!$metadata -or $metadata.SelectSingleNode("*[local-name()='id']").InnerText -ine $PackageId -or
        $normalizedVersion -ine ($PackageVersion -replace '^(\d+\.\d+\.\d+)\.0(?=-|$)', '$1')) {
        throw "NuGet nuspec does not identify $PackageId $PackageVersion."
    }
    $repository = $metadata.SelectSingleNode("*[local-name()='repository']")
    if (!$repository.branch -or $repository.commit -notmatch '^[0-9a-f]{40}$') {
        throw "$PackageId $PackageVersion does not identify a repository branch and commit."
    }
    return [pscustomobject] @{
        Branch = [string] $repository.branch
        Commit = [string] $repository.commit
    }
}

# Executes one GitHub mutation, or reports the exact skipped command.
function Invoke-GitHubMutation([string[]] $Arguments, [string] $Description, [switch] $Push) {
    if (!$Push) {
        Write-ReleaseStatus skipped "Skipping: $(Format-Command 'gh' $Arguments) (requires -Push; $Description)."
        return $null
    }
    Write-ReleaseStatus applying $Description
    return Invoke-GitHubJsonWithRetry -Arguments $Arguments
}

# Creates one GitHub milestone and verifies the resulting repository state.
function New-GitHubMilestone(
    [string] $Repository,
    [string] $Title,
    [string] $Description = '',
    [string] $DueOn = '',
    [switch] $Push
) {
    $arguments = @(
        'api',
        "repos/$Repository/milestones",
        '-X',
        'POST',
        '-f',
        "title=$Title"
    )
    if ($DueOn) {
        $arguments += @('-f', "due_on=$DueOn")
    }
    if ($Description) {
        $arguments += @('-f', "description=$Description")
    }

    $action = "Create milestone $Title"
    $created = $null
    $creationFailure = $null
    try {
        $created = Invoke-GitHubMutation `
            -Arguments $arguments `
            -Description $action `
            -Push:$Push
    } catch {
        if (!$Push -or $_.Exception.Message -notmatch 'HTTP 422') {
            throw
        }
        $creationFailure = $_
    }
    if (!$Push) {
        return $null
    }

    $current = Get-GitHubMilestoneMap -Repository $Repository
    if (!$current.ContainsKey($Title)) {
        if ($creationFailure) {
            throw $creationFailure
        }
        throw "Milestone $Title creation could not be verified."
    }
    $actual = $current[$Title]
    if ($created -and [int] $actual.number -ne [int] $created.number) {
        throw "Milestone $Title changed during creation."
    }
    if ($creationFailure) {
        Write-ReleaseStatus ready "Milestone $Title was created concurrently and verified."
    } else {
        Write-ReleaseStatus applied "$action verified."
    }
    return $actual
}

# Creates one immutable release tag, or reports the skipped command.
function Push-ReleaseTag(
    [string] $Root,
    [string] $Remote,
    [string] $Tag,
    [string] $SourceCommit,
    [switch] $Push
) {
    $actual = Get-RemoteTagSha -Root $Root -Remote $Remote -Tag $Tag
    if ($actual -and $actual -ne $SourceCommit) {
        throw "$Tag points to $actual, expected $SourceCommit."
    }
    if ($actual) {
        Write-ReleaseStatus ready "$Tag points to $SourceCommit."
        return
    }
    if (!$Push) {
        Write-ReleaseStatus skipped (
            "Skipping: git -C $Root push $Remote $SourceCommit`:refs/tags/$Tag (requires -Push).")
        return
    }

    $null = Invoke-Git `
        -Root $Root `
        -Arguments @('push', $Remote, "$SourceCommit`:refs/tags/$Tag") `
        -WriteOutput
    if ((Get-RemoteTagSha -Root $Root -Remote $Remote -Tag $Tag) -ne $SourceCommit) {
        throw "$Tag creation could not be verified."
    }
    Write-ReleaseStatus applied "Created $Tag at $SourceCommit."
}

# Validates the exact package shipment that Finish hands to milestone maintenance.
function Get-ReleaseShipmentContract(
    [string] $Root,
    [string] $Version,
    [string] $Tag,
    [string] $SourceCommit,
    [switch] $RequireTag
) {
    if (!$Tag -and !$SourceCommit) {
        return $null
    }
    if (!$Tag -or !$SourceCommit) {
        throw 'Planned release tag and source commit must be supplied together.'
    }
    if ($Version -notmatch '^\d+\.\d+\.\d+(?:\.\d+)?$') {
        throw "Release version $Version must be numeric."
    }
    $tagMatch = [regex]::Match(
        $Tag,
        '^v(?<numeric>\d+\.\d+\.\d+(?:\.\d+)?)(?:-(?:preview|rc)\.[1-9]\d*\.\d+(?:\.\d+)?)?$')
    if (!$tagMatch.Success -or $tagMatch.Groups['numeric'].Value -ne $Version) {
        throw "Planned release tag $Tag does not match numeric release $Version."
    }
    if ($SourceCommit -notmatch '^[0-9a-f]{40}$') {
        throw "Planned source commit $SourceCommit is not a 40-character SHA."
    }
    $resolvedCommit = Get-ResolvedGitCommit -Root $Root -Reference $SourceCommit
    if ($resolvedCommit -ne $SourceCommit) {
        throw "Planned source commit $SourceCommit did not resolve exactly."
    }
    $actualTagCommit = Get-RemoteTagSha -Root $Root -Remote origin -Tag $Tag
    if ($actualTagCommit -and $actualTagCommit -ne $SourceCommit) {
        throw "Release tag $Tag points to $actualTagCommit, expected $SourceCommit."
    }
    if ($RequireTag -and !$actualTagCommit) {
        throw "Release tag $Tag must exist at $SourceCommit before milestone mutations."
    }
    return [pscustomobject] @{
        Version = $Version
        Tag = $Tag
        SourceCommit = $SourceCommit
        IsVirtual = !$actualTagCommit
    }
}

# Adds a dry-run's verified package shipment without claiming its tag already exists.
function Add-PlannedReleaseShipmentTag([string[]] $Tags, [object] $Shipment) {
    if (!$Shipment -or !$Shipment.IsVirtual) {
        return @($Tags | Sort-Object -Unique)
    }
    return @($Tags + $Shipment.Tag | Sort-Object -Unique)
}

# Tests whether one commit contains the desired file contents.
function Test-GitFileContents(
    [string] $Root,
    [string] $Commit,
    [System.Collections.IDictionary] $Files
) {
    foreach ($path in $Files.Keys) {
        $temporary = [IO.Path]::GetTempFileName()
        try {
            [IO.File]::WriteAllText($temporary, [string] $Files[$path], [Text.UTF8Encoding]::new($false))
            $desiredBlob = (Invoke-Git -Root $Root -Arguments @('hash-object', $temporary)).Output
        } finally {
            Remove-Item $temporary -Force -ErrorAction SilentlyContinue
        }
        $actualBlob = Invoke-Git -Root $Root -Arguments @('rev-parse', "$Commit`:$path") -AllowFailure
        if ($actualBlob.ExitCode -ne 0 -or $actualBlob.Output -ne $desiredBlob) {
            return $false
        }
    }
    return $true
}

# Tests whether an automation branch is one desired file-only commit on its base.
function Test-AutomationFileBranch(
    [string] $Root,
    [string] $RemoteSha,
    [string] $BaseSha,
    [System.Collections.IDictionary] $Files
) {
    if (!$RemoteSha) {
        return $false
    }
    $null = Invoke-Git -Root $Root -Arguments @('fetch', '--quiet', 'origin', $RemoteSha)
    $parent = Invoke-Git -Root $Root -Arguments @('rev-parse', "$RemoteSha^") -AllowFailure
    if ($parent.ExitCode -ne 0 -or $parent.Output -ne $BaseSha) {
        return $false
    }
    $changed = @(
        (Invoke-Git -Root $Root -Arguments @('diff', '--name-only', "$BaseSha..$RemoteSha")).Output `
            -split "`r?`n" |
            Where-Object { $_ } |
            Sort-Object
    )
    $expected = @($Files.Keys | ForEach-Object { [string] $_ } | Sort-Object)
    if (($changed -join "`n") -ne ($expected -join "`n")) {
        return $false
    }

    return Test-GitFileContents -Root $Root -Commit $RemoteSha -Files $Files
}

# Creates or reuses a guarded automation branch and pull request for desired file contents.
function Publish-AutomationFilePullRequest(
    [string] $Root,
    [string] $Repository,
    [string] $Branch,
    [string] $BaseBranch,
    [System.Collections.IDictionary] $Files,
    [string] $CommitMessage,
    [string] $Title,
    [string] $Body,
    [string] $Description,
    [ValidateSet('DryRun', 'Apply', 'Push')]
    [string] $Mode = 'DryRun'
) {
    $resolvedFiles = [ordered] @{}
    foreach ($path in $Files.Keys) {
        $fullPath = [IO.Path]::GetFullPath((Join-Path $Root ([string] $path)))
        $relative = [IO.Path]::GetRelativePath($Root, $fullPath)
        if ($relative -eq '..' -or $relative.StartsWith("../") -or $relative.StartsWith("..\")) {
            throw "Automation file '$path' is outside the repository."
        }
        $resolvedFiles[$path] = $fullPath
    }
    $baseSha = Get-ResolvedGitCommit -Root $Root -Reference $BaseBranch
    $baseIsCurrent = Test-GitFileContents -Root $Root -Commit $baseSha -Files $Files
    $pullRequests = @(
        Invoke-GitHubJsonWithRetry -Arguments @(
            'pr', 'list',
            '--repo', $Repository,
            '--head', $Branch,
            '--base', $BaseBranch,
            '--state', 'open',
            '--json', 'number,url'
        )
    )
    if ($pullRequests.Count -gt 1) {
        throw "Multiple open pull requests use $Branch."
    }
    $remoteSha = Get-RemoteBranchSha -Root $Root -Remote origin -Branch $Branch
    $branchIsCurrent = Test-AutomationFileBranch `
        -Root $Root `
        -RemoteSha $remoteSha `
        -BaseSha $baseSha `
        -Files $Files
    if ($Mode -ne 'DryRun') {
        Assert-GitWorktreeClean -Root $Root -IgnoreSubmodules
        $headSha = (Invoke-Git -Root $Root -Arguments @('rev-parse', 'HEAD')).Output
        if ($headSha -ne $baseSha) {
            throw "Automation $Mode must run at current origin/$BaseBranch $baseSha, not $headSha."
        }
    }
    if ($baseIsCurrent) {
        if ($pullRequests) {
            Write-ReleaseStatus warning (
                "$Description files are current, but PR #$($pullRequests[0].number) is still open: " +
                $pullRequests[0].url)
        } else {
            Write-ReleaseStatus ready "$Description files are current."
        }
        return
    }
    if ($Mode -eq 'DryRun') {
        if ($branchIsCurrent -and $pullRequests) {
            Write-ReleaseStatus ready "$Description PR #$($pullRequests[0].number) is open: $($pullRequests[0].url)"
        } elseif ($branchIsCurrent) {
            Write-ReleaseStatus plan "Create the $Description PR from the current $Branch branch."
        } else {
            Write-ReleaseStatus plan "Create or update the $Description PR from $Branch to $BaseBranch."
        }
        return
    }
    if ($branchIsCurrent) {
        if ($Mode -eq 'Apply') {
            $null = Invoke-Git -Root $Root -Arguments @('switch', '-C', $Branch, $remoteSha) -WriteOutput
            Write-ReleaseStatus applied "$description branch $Branch is local at $remoteSha."
        } elseif ($pullRequests) {
            Write-ReleaseStatus ready "$Description PR #$($pullRequests[0].number) is open: $($pullRequests[0].url)"
        } else {
            New-GitHubPullRequest `
                -Repository $Repository `
                -Branch $Branch `
                -BaseBranch $BaseBranch `
                -Title $Title `
                -Body $Body
            Write-ReleaseStatus pushed "Created the $Description PR from $Branch to $BaseBranch."
        }
        return
    }

    $null = Invoke-Git -Root $Root -Arguments @('switch', '-C', $Branch, $baseSha) -WriteOutput
    foreach ($path in $resolvedFiles.Keys) {
        [IO.File]::WriteAllText($resolvedFiles[$path], [string] $Files[$path], [Text.UTF8Encoding]::new($false))
    }
    $null = Invoke-Git -Root $Root -Arguments (@('add', '--') + @($Files.Keys))
    $null = Invoke-Git `
        -Root $Root `
        -Arguments @(
            '-c', 'user.name=github-actions[bot]',
            '-c', 'user.email=41898282+github-actions[bot]@users.noreply.github.com',
            'commit', '-m', $CommitMessage
        ) `
        -WriteOutput
    $localSha = (Invoke-Git -Root $Root -Arguments @('rev-parse', 'HEAD')).Output
    if ($Mode -eq 'Apply') {
        Write-ReleaseStatus applied "$Description branch $Branch is local at $localSha."
        return
    }

    Enable-GitHubGitAuthentication
    if ($remoteSha) {
        $null = Invoke-Git `
            -Root $Root `
            -Arguments @(
                'push', 'origin',
                "HEAD:refs/heads/$Branch",
                "--force-with-lease=refs/heads/$Branch`:$remoteSha"
            ) `
            -WriteOutput
    } else {
        $null = Invoke-Git `
            -Root $Root `
            -Arguments @('push', 'origin', "HEAD:refs/heads/$Branch") `
            -WriteOutput
    }
    if ((Get-RemoteBranchSha -Root $Root -Remote origin -Branch $Branch) -ne $localSha) {
        throw "$Description automation branch push could not be verified."
    }
    Write-ReleaseStatus pushed "$Branch is at $localSha."

    if ($pullRequests) {
        Write-ReleaseStatus ready "$Description PR #$($pullRequests[0].number) is open: $($pullRequests[0].url)"
    } else {
        New-GitHubPullRequest `
            -Repository $Repository `
            -Branch $Branch `
            -BaseBranch $BaseBranch `
            -Title $Title `
            -Body $Body
        Write-ReleaseStatus pushed "Created the $Description PR from $Branch to $BaseBranch."
    }
}

Export-ModuleMember -Function @(
    'Write-ReleaseStatus',
    'Get-RepositoryReleaseVersion',
    'Push-ReleaseBranch',
    'ConvertTo-ReleaseMilestone',
    'Get-ShippedTag',
    'Get-RemoteReleaseTags',
    'ConvertTo-ExactReleaseTag',
    'Get-PreviousShippedTag',
    'Set-GitHubItemMilestone',
    'Get-ReleaseIdentity',
    'Get-NuGetPackageVersions',
    'ConvertFrom-ReleasePackageVersions',
    'Get-ReleaseExpectedPackages',
    'Get-NuGetVersionIndex',
    'Get-NuGetPublication',
    'Resolve-NuGetPackageVersion',
    'Get-NuGetPackageSource',
    'Invoke-GitHubMutation',
    'New-GitHubMilestone',
    'Push-ReleaseTag',
    'Get-ReleaseShipmentContract',
    'Add-PlannedReleaseShipmentTag',
    'Test-GitFileContents',
    'Test-AutomationFileBranch',
    'Publish-AutomationFilePullRequest'
) -Variable @(
    'ReleaseRepository',
    'ReleaseSkiaRemote',
    'ReleaseSkiaPath',
    'ReleaseVariablesPath',
    'ReleaseVersionsPath'
)
