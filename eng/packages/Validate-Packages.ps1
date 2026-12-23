#Requires -Version 7.2
# Validate one family's locally built packages with public inputs only. No registry credentials or publishing.
# The family supplies its contract and its consumers, as README.md describes.
[CmdletBinding()]
param([Parameter(Mandatory, Position = 0)] [string] $Family, [switch] $Offline)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageBuild.ps1"
. "$PSScriptRoot/PackageChecks.ps1"
. "$PSScriptRoot/PackageConsumers.ps1"
. "$PSScriptRoot/PackageRelease.ps1"
. "$PSScriptRoot/PackageContract.ps1"

$directory = Get-Item -LiteralPath $Family
Push-Location "$PSScriptRoot/../.."
try {
  $root = $PWD.Path
  $Family = $directory.Name
  if ($directory.Parent.FullName -ne $root -or !(Test-Path "$directory/eng/PackageContract.psd1" -PathType Leaf)) {
    throw "$directory is not a family with a contract in eng/PackageContract.psd1."
  }
  $commit = git rev-parse HEAD
  if ($LASTEXITCODE) { throw 'Package validation requires a Git checkout.' }
  $contract = Get-PackageContract $root $Family
  $versions = $contract.Versions
  $candidate = $contract.Candidate

  $work = (New-Item -Type Directory -Path "artifacts/$Family/$([IO.Path]::GetRandomFileName())").FullName
  Write-Output "Validating $Family $candidate in $work"
  $config = Join-Path $work 'NuGet.config'
  New-ValidationConfig -Path $config -Offline:$Offline

  # Rebuild the baseline release even when its version equals the version on main.
  $baseline = (Get-TagVersion $contract.Baseline).ToString()
  Export-PackageSource $contract.Baseline "$work/baseline"
  foreach ($id in $contract.ReleaseOrder) {
    $api = $null
    # The baseline can hold a library's source and still not have published it, and then its API could change freely.
    $project = "$work/baseline/$Family/src/$id/$id.*proj"
    if ((Test-Path $project -PathType Leaf) -and (Test-Packable (Get-Item $project).FullName)) {
      Build-LocalPackage "$work/baseline/$Family" $id $baseline "$work/api" $config -TaggedSource
      $api = "$work/api/$id.$baseline.nupkg"
    } else {
      Write-Warning "$($contract.Baseline) did not publish $id. Skipping its API comparison."
    }
    Build-LocalPackage "$root/$Family" $id $candidate "$work/packages" $config $api
    $dependencies = $contract.CommonDependencies + $contract.Packages[$id]
    Assert-Package "$work/packages" $id $versions $dependencies $contract.Repository $commit $contract.Files[$id]
    Write-Output "Validated $id $candidate"
    if ($api) { Write-Output "Compared $id with $baseline" }
  }

  # The packages from other families ship in the same release, so build them from the checkout too.
  foreach ($other in $contract.Families.Keys | Sort-Object) {
    foreach ($id in $contract.Families[$other]) {
      Build-LocalPackage "$root/$other" $id $candidate "$work/supporting" $config
    }
  }

  # Read this checkout's exchange fixtures, then the baseline's, with the same archives.
  $fixtures = [ordered]@{ current = $null }
  if ($contract.Fixtures) {
    $fixtures.current = "$root/$Family/$($contract.Fixtures)"
    $earlier = "$work/baseline/$Family/$($contract.Fixtures)"
    if (Test-Path -LiteralPath $earlier -PathType Container) {
      $fixtures.baseline = $earlier
    } else {
      Write-Warning "$($contract.Baseline) has no fixtures for $Family. Testing only the current ones."
    }
  }
  foreach ($set in $fixtures.Keys) {
    Write-Output ($fixtures[$set] ? "Testing consumers with the $set fixtures" : 'Testing consumers')
    $run = Join-Path $work $set
    $feed = (New-Item -Type Directory -Path "$run/feed").FullName
    foreach ($built in 'packages', 'supporting') {
      if (Test-Path "$work/$built") { Copy-Item "$work/$built/*.nupkg" -Destination $feed }
    }
    New-ValidationConfig -Path "$run/NuGet.config" -Offline:$Offline -Feed $feed
    Invoke-PackageConsumers $contract $run $fixtures[$set]
  }
} finally {
  Pop-Location
}
