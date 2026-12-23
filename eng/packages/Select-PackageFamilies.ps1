#Requires -Version 7.2
# Print the families whose packages need checking, as a JSON list for a workflow matrix. Without -Since, that is every
# family with a contract. With it, only those that the changes from that commit to HEAD can affect.
[CmdletBinding()]
param([string] $Since)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageFamilies.ps1"

Push-Location "$PSScriptRoot/../.."
try {
  $families = @(Get-PackageFamilies $PWD.Path)
  # An empty list would skip every check, and a release would go ahead without them.
  if (!$families) { throw 'No family has a contract in eng/PackageContract.psd1.' }
  if ($Since) {
    # Without --no-renames, a file that moves out of a family would show only its new path.
    $paths = @(git -c core.quotePath=false diff --name-only --no-renames $Since HEAD)
    if ($LASTEXITCODE) { throw "Cannot compare HEAD with $Since." }
    $families = @(Select-ChangedFamilies $PWD.Path $paths)
  }
  $json = ConvertTo-Json -InputObject $families -Compress
  Write-Output $json
  if ($env:GITHUB_OUTPUT) { "families=$json" >> $env:GITHUB_OUTPUT }
} finally {
  Pop-Location
}
