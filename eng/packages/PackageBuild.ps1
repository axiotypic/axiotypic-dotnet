#Requires -Version 7.2

function Invoke-DotNet {
  & dotnet @args
  if ($LASTEXITCODE) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE." }
}

function Export-PackageSource {
  param([string] $Tag, [string] $Destination)
  git archive --format=zip "--output=$Destination.zip" "refs/tags/$Tag"
  if ($LASTEXITCODE) { throw "Cannot extract $Tag. Fetch the release tags before validating packages." }
  [System.IO.Compression.ZipFile]::ExtractToDirectory("$Destination.zip", $Destination)
}

function Build-LocalPackage {
  param([string] $Source, [string] $Id, [string] $Version, [string] $Output,
        [string] $ConfigFile, [string] $Baseline, [switch] $TaggedSource)

  $project = @(Get-ChildItem -Path "$Source/src/$Id/$Id.*proj" -File)
  if ($project.Count -ne 1) { throw "Expected a single project for $Id under $Source/src." }
  $options = @()
  if ($TaggedSource) {
    # Historical code cannot be updated for new SDK warnings. Keep checkout builds strict.
    $options += '-p:TreatWarningsAsErrors=false'
  } else {
    # Pack a library before its first release too, while its project still sets IsPackable to false.
    $options += "-p:CustomBeforeDirectoryBuildTargets=$PSScriptRoot/Unpublished.targets", "-p:UnpublishedPackage=$Id"
  }
  if ($Baseline) {
    $options += '-p:EnablePackageValidation=true', "-p:PackageValidationBaselinePath=$Baseline"
  }
  # Isolate intermediate files by run and source family. Tags can contain different
  # revisions of the same referenced project, and a local bin directory can be stale.
  $build = Join-Path "$Output-build" (Split-Path $Source -Leaf)
  Invoke-DotNet pack $project[0].FullName -c Release -o $Output --artifacts-path $build --verbosity quiet `
    "-p:RestoreConfigFile=$ConfigFile" @options
  $file = Join-Path $Output "$Id.$Version.nupkg"
  if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Expected $Id $Version from $Source." }
}

function New-ValidationConfig {
  param([string] $Path, [switch] $Offline, [string] $Feed)
  $config = [xml](Get-Content NuGet.config -Raw)
  if ($Offline) {
    $cache = dotnet nuget locals global-packages --list --force-english-output
    if ($LASTEXITCODE -or $cache -notmatch '^global-packages: (.+)$') { throw 'Cannot locate the NuGet cache.' }
    $source = $config.configuration.packageSources.add
    $source.SetAttribute('value', $Matches[1])
    $source.RemoveAttribute('protocolVersion')
    $source.RemoveAttribute('minPublishAgeHours')
  }
  # Every Axiotypic package comes from the local feed, never from a registry.
  if ($Feed) {
    $source = $config.CreateElement('add')
    $source.SetAttribute('key', 'built')
    $source.SetAttribute('value', $Feed)
    $null = $config.configuration.packageSources.AppendChild($source)
    $mapping = $config.CreateElement('packageSource')
    $mapping.SetAttribute('key', 'built')
    $package = $config.CreateElement('package')
    $package.SetAttribute('pattern', 'Axiotypic.*')
    $null = $mapping.AppendChild($package)
    $null = $config.configuration.packageSourceMapping.AppendChild($mapping)
  }
  $config.Save($Path)
}
