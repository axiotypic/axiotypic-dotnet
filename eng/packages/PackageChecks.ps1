#Requires -Version 7.2

function Assert-PackageManifest {
  param($Metadata, [string] $Id, [hashtable] $Versions, [string[]] $Dependencies,
        [string] $Repository, [string] $Commit)

  if ($Metadata.id -cne $Id -or $Metadata.version -cne $Versions[$Id]) {
    throw "Unexpected package identity for $Id."
  }
  if ($Metadata.authors -cne 'Axiotypic' -or $Metadata.license.type -ne 'expression' -or
      $Metadata.license.InnerText -cne 'MIT' -or $Metadata.readme -cne 'README.md' -or
      [string]::IsNullOrWhiteSpace($Metadata.description) -or $Metadata.description -eq 'Package Description') {
    throw "Incomplete package metadata for $Id."
  }
  if ($Metadata.repository.type -ne 'git' -or $Metadata.repository.url -cne $Repository -or
      $Metadata.repository.commit -cne $Commit -or $Metadata.projectUrl -cne $Repository) {
    throw "Unexpected repository or source revision for $Id."
  }
  $groups = @($Metadata.dependencies.group)
  if ($groups.Count -ne 1 -or $groups[0].targetFramework -ne 'net11.0' -or $Metadata.dependencies.dependency) {
    throw "$Id must declare one net11.0 dependency group."
  }
  $actual = @($groups[0].dependency)
  if (!$actual.id -or (Compare-Object $Dependencies $actual.id -CaseSensitive)) {
    throw "Unexpected dependencies for $Id. Found $($actual.id -join ', ')."
  }
  foreach ($dependency in $actual) {
    $name = $dependency.id
    if (!$Versions[$name] -or $dependency.version -cne $Versions[$name]) {
      throw "$Id requires $name $($dependency.version). Expected $($Versions[$name])."
    }
    if ($Metadata.version -notmatch '-' -and $dependency.version -match '-') {
      throw "Stable package $Id depends on prerelease package $name."
    }
  }
  if ($Metadata.version -notmatch '-' -and [string]::IsNullOrWhiteSpace($Metadata.releaseNotes)) {
    throw "Missing stable release notes for $Id."
  }
}

function Assert-PackageFiles {
  param([System.IO.Compression.ZipArchive] $Archive, [string[]] $Required)
  $files = foreach ($entry in $Archive.Entries) {
    if ($entry.FullName -in @('_rels/.rels', '[Content_Types].xml') -or
        $entry.FullName -match '^package/services/metadata/core-properties/[^/]+\.psmdcp$') { continue }
    if (!$entry.Length) { throw "Empty package entry $($entry.FullName)." }
    $entry.FullName
  }
  $diff = Compare-Object $Required @($files) -CaseSensitive
  if ($diff) { throw "Unexpected or missing package files: $($diff.InputObject -join ', ')." }
}

function Read-PackageMetadata {
  param([System.IO.Compression.ZipArchive] $Archive, [string] $Id)
  $reader = [System.IO.StreamReader]::new($Archive.GetEntry("$Id.nuspec").Open())
  try { $spec = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
  return $spec.package.metadata
}

function Assert-Package {
  param([string] $Directory, [string] $Id, [hashtable] $Versions, [string[]] $Dependencies,
        [string] $Repository, [string] $Commit)
  $path = Join-Path $Directory "$Id.$($Versions[$Id])"
  $package = [System.IO.Compression.ZipFile]::OpenRead("$path.nupkg")
  try {
    Assert-PackageFiles $package @("$Id.nuspec", 'README.md', "lib/net11.0/$Id.dll", "lib/net11.0/$Id.xml")
    $metadata = Read-PackageMetadata $package $Id
    Assert-PackageManifest $metadata $Id $Versions $Dependencies $Repository $Commit
  } finally { $package.Dispose() }

  $symbols = [System.IO.Compression.ZipFile]::OpenRead("$path.snupkg")
  try {
    Assert-PackageFiles $symbols @("$Id.nuspec", "lib/net11.0/$Id.pdb")
    $metadata = Read-PackageMetadata $symbols $Id
    if ($metadata.id -cne $Id -or $metadata.version -cne $Versions[$Id] -or
        $metadata.repository.commit -cne $Commit -or $metadata.packageTypes.packageType.name -ne 'SymbolsPackage') {
      throw "Unexpected symbol package for $Id."
    }
  } finally { $symbols.Dispose() }
}

function Assert-ConsumerGraph {
  param([System.Collections.IDictionary] $Libraries, [string] $Consumer, [hashtable] $Versions,
        [string[]] $Expected, [bool] $Stable)
  $names = foreach ($entry in $Libraries.GetEnumerator()) {
    if ($entry.Value.type -ne 'package') { throw "$Consumer has a non-package reference $($entry.Key)." }
    $name, $version = $entry.Key.Split('/')
    if ($Stable -and $version -match '-') { throw "$Consumer resolved prerelease $($entry.Key)." }
    # The SDK supplies the trimmer when publishing self-contained applications.
    if ($name -eq 'Microsoft.NET.ILLink.Tasks') { continue }
    if ($version -cne $Versions[$name]) { throw "$Consumer resolved unexpected package $($entry.Key)." }
    $name
  }
  if (Compare-Object $Expected @($names) -CaseSensitive) {
    throw "Unexpected dependency graph for $Consumer. Found $($names -join ', ')."
  }
}
