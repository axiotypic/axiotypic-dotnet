#Requires -Version 7.2

# A family's package contract, <family>/eng/PackageContract.psd1. README.md describes its settings.
# Requires PackageRelease.ps1 and PackageConsumers.ps1.

function Assert-ContractKeys {
  # A misspelled optional setting would otherwise turn off the check that it asks for.
  param([hashtable] $Data, [string[]] $Required, [string[]] $Optional = @(), [string] $Name)
  $missing = @($Required | Where-Object { !$Data[$_] })
  if ($missing) { throw "$Name must set $($missing -join ', ')." }
  $unknown = @($Data.Keys | Where-Object { $_ -notin $Required + $Optional } | Sort-Object)
  if ($unknown) { throw "$Name has unknown settings: $($unknown -join ', ')." }
}

function Assert-ContractCoverage {
  # Every library and consumer needs a contract, except a library in development. The release does not publish it.
  param([string] $Root, [string] $Family, [hashtable] $Contract)
  $ids = @($Contract.Packages.Keys)
  if (Compare-Object $ids $Contract.ReleaseOrder -CaseSensitive) {
    throw "ReleaseOrder must list each package of $Family once."
  }
  $projects = @(Get-ChildItem "$Root/$Family/src/*/*.*proj")
  $unknown = @($ids | Where-Object { $_ -cnotin $projects.BaseName })
  if ($unknown) { throw "$Family has no library named $($unknown -join ', ')." }
  foreach ($project in $projects | Where-Object BaseName -CNotIn $ids) {
    if (Test-Packable $project.FullName) { throw "$($project.BaseName) is published, so it must have a contract." }
    Write-Warning "$($project.BaseName) is not published and has no contract. Skipping it."
  }
  $apps = @(Get-ChildItem "$($Contract.ConsumerDirectory)/*/*.*proj" | Select-Object -ExpandProperty BaseName)
  if (!$apps -or (Compare-Object $apps @($Contract.Consumers.Keys) -CaseSensitive)) {
    throw "Every consumer of $Family must have a contract, and every contract a consumer."
  }
}

function Get-PackageContract {
  param([string] $Root, [string] $Family)
  $name = "$Family/eng/PackageContract.psd1"
  $contract = Import-PowerShellDataFile -LiteralPath "$Root/$name"
  Assert-ContractKeys $contract -Name $name -Required 'Baseline', 'ReleaseOrder', 'Packages', 'Consumers' `
    -Optional 'CommonDependencies', 'Files', 'Families', 'CommonGraph', 'Fixtures', 'FailingBuilds'
  foreach ($key in 'Files', 'Families') { if (!$contract[$key]) { $contract[$key] = @{} } }
  # A missing list becomes empty, and a single value becomes a list of one.
  foreach ($key in 'ReleaseOrder', 'CommonDependencies', 'CommonGraph', 'FailingBuilds') {
    $contract[$key] = @($contract[$key] | Where-Object { $_ })
  }
  $contract.ConsumerDirectory = "$Root/$Family/test/PackageConsumers"
  Assert-ContractCoverage $Root $Family $contract
  $unknown = @($contract.Files.Keys | Where-Object { $_ -cnotin $contract.ReleaseOrder })
  if ($unknown) { throw "Files names packages with no contract: $($unknown -join ', ')." }
  foreach ($build in $contract.FailingBuilds) {
    Assert-ContractKeys $build -Name "Each of the FailingBuilds in $name" -Required 'Consumer', 'Property', 'Error'
    if (!$contract.Consumers.ContainsKey($build.Consumer)) { throw "FailingBuilds names no consumer $($build.Consumer)." }
  }
  if ($contract.Fixtures -and !(Test-Path -LiteralPath "$Root/$Family/$($contract.Fixtures)" -PathType Container)) {
    throw "$Family has no fixtures in $($contract.Fixtures)."
  }

  # Use the same version pins and package graph in every check.
  $candidate = Get-RepositoryVersion $Root
  $versions = @{}
  foreach ($path in "$Root/Directory.Packages.props", "$($contract.ConsumerDirectory)/Directory.Packages.props") {
    $central = [xml](Get-Content $path -Raw)
    foreach ($pin in $central.Project.ItemGroup.PackageVersion) {
      $versions.Add($pin.Include, $pin.Version.Replace('$(AxiotypicVersion)', $candidate))
    }
  }
  foreach ($id in @($versions.Keys) -clike 'Axiotypic.*') {
    if ($versions[$id] -cne $candidate) { throw "Pin $id to `$(AxiotypicVersion), the version every package shares." }
  }
  # Index the families by key: a family named values hides the hashtable's Values property.
  $supporting = foreach ($other in $contract.Families.Keys) { $contract.Families[$other] }
  foreach ($id in $contract.ReleaseOrder + $supporting) { $versions[$id] = $candidate }

  $contract.Versions = $versions
  $contract.Repository = Get-RepositoryUrl $Root
  $contract.Candidate = $candidate
  return $contract
}

function Invoke-PackageConsumers {
  # Restore, build and run every consumer against the archives in the feed of the working directory.
  param([hashtable] $Contract, [string] $Work, [string] $FixtureDirectory)
  $common = $Contract.CommonGraph + $Contract.CommonDependencies
  foreach ($app in $Contract.Consumers.Keys | Sort-Object) {
    $options = @{
      Directory = $Contract.ConsumerDirectory
      Consumer = $app
      Work = $Work
      Versions = $Contract.Versions
      Expected = $common + $Contract.Consumers[$app] | Select-Object -Unique
      Stable = $Contract.Candidate -notmatch '-'
      FixtureDirectory = $FixtureDirectory
      FailingBuilds = @($Contract.FailingBuilds | Where-Object Consumer -EQ $app)
    }
    Invoke-PackageConsumer @options
  }
}
