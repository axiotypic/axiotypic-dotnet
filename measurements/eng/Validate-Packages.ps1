#Requires -Version 7.2
# Validate locally built packages with public inputs only. No registry credentials or publishing.
[CmdletBinding()]
param([switch] $Offline)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../../eng/packages/PackageBuild.ps1"
. "$PSScriptRoot/../../eng/packages/PackageChecks.ps1"
. "$PSScriptRoot/../../eng/packages/PackageConsumers.ps1"
. "$PSScriptRoot/../../eng/packages/PackageRelease.ps1"
. "$PSScriptRoot/MeasurementPackages.ps1"

Push-Location "$PSScriptRoot/../.."
try {
  $root = $PWD.Path
  $commit = git rev-parse HEAD
  if ($LASTEXITCODE) { throw 'Package validation requires a Git checkout.' }
  $contract = Get-MeasurementContract
  $versions = $contract.Versions
  $candidate = $contract.Candidate

  $work = (New-Item -Type Directory -Path "artifacts/measurements/$([IO.Path]::GetRandomFileName())").FullName
  Write-Output "Validating Measurements $candidate in $work"
  $config = Join-Path $work 'NuGet.config'
  New-ValidationConfig -Path $config -Offline:$Offline

  # Rebuild the baseline release even when its version equals the version on main.
  $baseline = (Get-TagVersion $contract.Baseline).ToString()
  Export-PackageSource $contract.Baseline "$work/baseline"
  foreach ($id in $contract.ReleaseOrder) {
    $api = $null
    if (Test-Path "$work/baseline/measurements/src/$id/$id.*proj" -PathType Leaf) {
      Build-LocalPackage "$work/baseline/measurements" $id $baseline "$work/api" $config -TaggedSource
      $api = "$work/api/$id.$baseline.nupkg"
    } else {
      Write-Warning "No project for $id in $($contract.Baseline). Skipping its API comparison."
    }
    Build-LocalPackage "$root/measurements" $id $candidate "$work/packages" $config $api
    $dependencies = $contract.CommonDependencies + $contract.Packages[$id]
    Assert-Package "$work/packages" $id $versions $dependencies $contract.Repository $commit
    Write-Output "Validated $id $candidate"
    if ($api) { Write-Output "Compared $id with $baseline" }
  }

  # The packages from other families ship in the same release, so build them from the checkout too.
  foreach ($family in $contract.Families.Keys) {
    foreach ($id in $contract.Families[$family]) {
      Build-LocalPackage "$root/$family" $id $candidate "$work/supporting" $config
    }
  }

  # Read this checkout's exchange fixtures, then the baseline's, with the same archives.
  $fixtures = [ordered]@{ current = $root; baseline = "$work/baseline" }
  foreach ($set in $fixtures.Keys) {
    Write-Output "Testing consumers with the $set fixtures"
    $run = Join-Path $work $set
    $feed = (New-Item -Type Directory -Path "$run/feed").FullName
    Copy-Item "$work/packages/*.nupkg", "$work/supporting/*.nupkg" -Destination $feed
    New-ValidationConfig -Path "$run/NuGet.config" -Offline:$Offline -Feed $feed
    Invoke-MeasurementConsumers $contract $run "$($fixtures[$set])/measurements/test/Fixtures"
  }
} finally {
  Pop-Location
}
