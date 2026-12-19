<#
Verifies the CET shadow-stack compatibility marker on every shipped x64 native Windows DLL.
The marker alone does not establish runtime compatibility.
#>

param([Parameter(Mandatory)][string] $NativeRoot)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module "$PSScriptRoot/Helpers.psm1"

Assert-NativeRoot $NativeRoot
Assert-Tool llvm-readobj

foreach ($artifact in Get-WindowsArtifacts $NativeRoot | Where-Object { $_.Path -match '[/\\]x64[/\\]' }) {
    Assert-Artifact $artifact.Path
    $headers = (& llvm-readobj --file-headers --coff-debug-directory $artifact.Path) -join "`n"
    if ($headers -notmatch '(?m)^Format: COFF-x86-64$') {
        throw "Expected an x64 Windows PE artifact: $($artifact.Path)"
    }
    if ($headers -notmatch '(?m)^\s*IMAGE_DLL_CHARACTERISTICS_EX_CET_COMPAT\s+\(0x1\)') {
        throw "Missing CET shadow-stack compatibility marker: $($artifact.Path)"
    }
    Write-Host "PASS: $($artifact.Path) is marked CET compatible."
}
