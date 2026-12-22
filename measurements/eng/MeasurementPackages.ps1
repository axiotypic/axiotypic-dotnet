#Requires -Version 7.2

# Use the same version pins and package graph in every check. Requires PackageRelease.ps1.
function Get-MeasurementContract {
  $root = (Resolve-Path "$PSScriptRoot/../..").Path
  $contract = Import-PowerShellDataFile "$PSScriptRoot/PackageContract.psd1"
  $consumers = Join-Path $root 'measurements/test/PackageConsumers'
  $candidate = Get-RepositoryVersion $root
  $versions = @{}
  foreach ($path in "$root/Directory.Packages.props", "$consumers/Directory.Packages.props") {
    $central = [xml](Get-Content $path -Raw)
    foreach ($pin in $central.Project.ItemGroup.PackageVersion) {
      $versions.Add($pin.Include, $pin.Version.Replace('$(AxiotypicVersion)', $candidate))
    }
  }
  foreach ($id in @($versions.Keys) -clike 'Axiotypic.*') {
    if ($versions[$id] -cne $candidate) { throw "Pin $id to `$(AxiotypicVersion), the version every package shares." }
  }
  $projects = @(Get-ChildItem "$root/measurements/src/*/*.*proj" | Select-Object -ExpandProperty BaseName)
  $apps = @(Get-ChildItem "$consumers/*/*.*proj" | Select-Object -ExpandProperty BaseName)
  if ((Compare-Object $projects @($contract.Packages.Keys)) -or
      (Compare-Object $projects $contract.ReleaseOrder) -or
      (Compare-Object $apps @($contract.Consumers.Keys))) {
    throw 'Every Measurements library and consumer must have a contract.'
  }
  # Index the families by key: a family named values hides the hashtable's Values property.
  $supporting = foreach ($family in $contract.Families.Keys) { $contract.Families[$family] }
  foreach ($id in $projects + $supporting) { $versions[$id] = $candidate }

  $contract.Versions = $versions
  $contract.Repository = Get-RepositoryUrl $root
  $contract.Candidate = $candidate
  $contract.ConsumerDirectory = $consumers
  return $contract
}

function Invoke-MeasurementConsumers {
  param([hashtable] $Contract, [string] $Work, [string] $FixtureDirectory)
  $common = $Contract.CommonGraph + $Contract.CommonDependencies
  foreach ($app in $Contract.Consumers.Keys) {
    $options = @{
      Directory = $Contract.ConsumerDirectory
      Consumer = $app
      Work = $Work
      Versions = $Contract.Versions
      Expected = $common + $Contract.Consumers[$app] | Select-Object -Unique
      Stable = $Contract.Candidate -notmatch '-'
      FixtureDirectory = $FixtureDirectory
      CheckUnitMismatch = $app -eq 'Analysis.FSharp.Tests'
    }
    Invoke-PackageConsumer @options
  }
}
