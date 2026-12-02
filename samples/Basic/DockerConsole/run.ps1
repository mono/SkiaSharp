param (
    [string] $Platform = "",
    [string] $Text = "SkiaSharp",
    [switch] $Aot
)

$ErrorActionPreference = 'Stop'

if (-not $Platform) {
    $Platform = if ($IsLinux -or $IsMacOS) { "linux" } else { "windows" }
}

if ($Aot -and $Platform -ne "linux") {
    throw "NativeAOT is only available for Linux containers."
}

$dockerfile = if ($Aot) { "$Platform-aot.Dockerfile" } else { "$Platform.Dockerfile" }
$tag = if ($Aot) { "skiasharpsample/console-aot" } else { "skiasharpsample/console" }

# The app writes into the container's working directory; copy the image out afterwards rather than
# bind-mounting a host folder, which the non-root user in the AOT image may not be able to write to.
$containerOutput = if ($Platform -eq "windows") { "C:\app\output.png" } else { "/app/output.png" }
$container = "skiasharpsample-console-$([guid]::NewGuid().ToString('N').Substring(0, 8))"

Write-Host "Building $tag from $dockerfile..."
docker build --tag $tag --file $dockerfile .
if ($LASTEXITCODE -ne 0) { throw "Docker build failed with exit code $LASTEXITCODE" }

$outputFile = Join-Path $pwd "output.png"
try {
    Write-Host "Running $tag..."
    docker run --name $container $tag $Text --output output.png
    if ($LASTEXITCODE -ne 0) { throw "Docker run failed with exit code $LASTEXITCODE" }

    docker cp "${container}:$containerOutput" $outputFile
    if ($LASTEXITCODE -ne 0) { throw "Failed to copy the image out of the container." }
} finally {
    docker rm --force $container | Out-Null
}

Write-Host "Saved to $outputFile"
