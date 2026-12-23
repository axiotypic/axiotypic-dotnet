#Requires -Version 7.2

# The release rules in docs/versioning.md. Every package takes the one version in eng/Version.props.

function Get-RepositoryVersion {
  param([string] $Root)
  $props = [xml](Get-Content -LiteralPath "$Root/eng/Version.props" -Raw)
  $version = $props.SelectSingleNode('/Project/PropertyGroup/AxiotypicVersion')
  if (!$version -or [string]::IsNullOrWhiteSpace($version.InnerText)) {
    throw 'eng/Version.props must set AxiotypicVersion.'
  }
  return $version.InnerText
}

function Get-RepositoryUrl {
  param([string] $Root)
  $props = [xml](Get-Content -LiteralPath "$Root/Directory.Build.props" -Raw)
  return $props.SelectSingleNode('/Project/PropertyGroup/RepositoryUrl').InnerText
}

function Assert-ReleaseVersion {
  param([string] $Version)
  # Semantic Versioning 2.0.0 without build metadata. The only prerelease labels are preview.N and rc.N.
  if ($Version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-(preview|rc)\.[1-9][0-9]*)?\z') {
    throw "Use MAJOR.MINOR.PATCH with an optional -preview.N or -rc.N label, not '$Version'."
  }
}

function Get-TagVersion {
  # A release tag is v<version>. Before 0.19.0, each family had its own tags, <family>/v<version>.
  param([string] $Tag)
  $version = $null
  if ($Tag -cmatch '^(?:[a-z][a-z0-9-]*/)?v([0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?)\z' -and
      [semver]::TryParse($Matches[1], [ref] $version)) {
    return $version
  }
}

function Assert-VersionAdvance {
  param([string] $Version, [string[]] $Tags)
  $parsed = [semver] $Version
  foreach ($tag in $Tags) {
    $earlier = Get-TagVersion $tag
    if ($earlier -and $earlier -ge $parsed) { throw "$Version must advance past the earlier release $tag." }
  }
}

function Test-Packable {
  # Ask MSBuild for the value that the release packs with. The project file alone can hold a condition or a
  # property, or leave the value to a file that it imports.
  param([string] $Project)
  $packable = dotnet msbuild $Project -getProperty:IsPackable -p:Configuration=Release
  if ($LASTEXITCODE) { throw "Cannot read IsPackable from $Project. $packable" }
  return "$packable".Trim() -ne 'false'
}

function Get-PendingApiList {
  # The unshipped lists that hold changes, for the libraries that a release publishes. A library in development can
  # draft its API before its first release. Its IsPackable is false, so a release leaves its lists alone.
  param([string] $Root)
  foreach ($file in Get-ChildItem -Path "$Root/*/src/*/PublicAPI.Unshipped.txt") {
    if (!@(Get-Content -LiteralPath $file.FullName | Where-Object { $_ -and $_ -cne '#nullable enable' }).Count) {
      continue
    }
    if (Test-Packable "$($file.DirectoryName)/$($file.Directory.Name).csproj") { $file }
  }
}

function Assert-ApiShipped {
  # The release pull request runs eng/api/Set-ShippedApi.ps1, which leaves each unshipped list with its header alone.
  param([string] $Root)
  $pending = @(Get-PendingApiList $Root | ForEach-Object { $_.Directory.Name })
  if ($pending) {
    throw "Run eng/api/Set-ShippedApi.ps1 to ship the API changes in $($pending -join ', ')."
  }
}

function Read-PackageManifest {
  param([IO.Compression.ZipArchive] $Archive, [string] $Name)
  $entries = @($Archive.Entries | Where-Object { $_.FullName -cnotmatch '/' -and $_.FullName -like '*.nuspec' })
  if ($entries.Count -ne 1) { throw "Expected one manifest in $Name." }
  $reader = [IO.StreamReader]::new($entries[0].Open())
  try { $spec = [xml] $reader.ReadToEnd() } finally { $reader.Dispose() }
  return $spec.package.metadata
}

function Assert-PackageMetadata {
  # What every package must declare, whichever family it belongs to.
  param($Metadata, [string] $Repository, [string] $Commit)
  $id = $Metadata.id
  if ($Metadata.repository.type -ne 'git' -or $Metadata.repository.url -cne $Repository -or
      $Metadata.repository.commit -cne $Commit -or $Metadata.projectUrl -cne $Repository) {
    throw "$id was not built from $Commit in $Repository."
  }
  if ($Metadata.authors -cne 'Axiotypic' -or $Metadata.license.type -ne 'expression' -or
      $Metadata.license.InnerText -cne 'MIT' -or $Metadata.readme -cne 'README.md' -or
      [string]::IsNullOrWhiteSpace($Metadata.description) -or $Metadata.description -eq 'Package Description') {
    throw "Incomplete package metadata for $id."
  }
  if ($Metadata.version -notmatch '-' -and [string]::IsNullOrWhiteSpace($Metadata.releaseNotes)) {
    throw "Missing release notes for $id."
  }
}

function Get-PackageDependency {
  param($Metadata)
  foreach ($node in $Metadata.SelectNodes(".//*[local-name()='dependency']")) {
    [pscustomobject]@{ Id = $node.GetAttribute('id'); Version = $node.GetAttribute('version') }
  }
}

function Assert-ReleasePackage {
  param($Package, [string] $Version, [string[]] $Ids, [string] $Repository, [string] $Commit)
  $metadata = $Package.Metadata
  $id = $metadata.id
  if ($id -cnotlike 'Axiotypic.*') { throw "Unexpected package $id." }
  if ($metadata.version -cne $Version) { throw "$id has version $($metadata.version), not $Version." }
  Assert-PackageMetadata $metadata $Repository $Commit
  $stable = $Version -notmatch '-'
  foreach ($dependency in Get-PackageDependency $metadata) {
    if ($dependency.Id -like 'Axiotypic.*') {
      if ($dependency.Id -cnotin $Ids) { throw "$id depends on $($dependency.Id), which this release does not include." }
      if ($dependency.Version -cne $Version) {
        throw "$id requires $($dependency.Id) $($dependency.Version), not $Version."
      }
    } elseif ($stable -and $dependency.Version -match '-') {
      throw "Stable package $id depends on prerelease $($dependency.Id) $($dependency.Version)."
    }
  }
}

function Get-PublishOrder {
  # Dependencies first, so that a consumer never finds a package whose dependencies are not yet on the feed.
  param([array] $Packages)
  $ids = @($Packages.Id)
  $published = [Collections.Generic.List[string]]::new()
  $remaining = [Collections.Generic.List[object]]::new()
  foreach ($package in $Packages | Sort-Object Id) { $remaining.Add($package) }
  while ($remaining.Count) {
    $ready = @($remaining | Where-Object {
      !@($_.Dependencies | Where-Object { $_ -cin $ids -and $_ -cnotin $published }).Count
    })
    if (!$ready.Count) { throw "Circular dependencies among $($remaining.Id -join ', ')." }
    foreach ($package in $ready) {
      $package
      $published.Add($package.Id)
      $null = $remaining.Remove($package)
    }
  }
}

function Get-ReleasePackages {
  param([string] $Directory, [string] $Version, [string] $Repository, [string] $Commit)
  $files = @(Get-ChildItem -LiteralPath $Directory -Filter '*.nupkg' -File)
  if (!$files.Count) { throw "No packages in $Directory." }
  $packages = foreach ($file in $files) {
    $archive = [IO.Compression.ZipFile]::OpenRead($file.FullName)
    try { $metadata = Read-PackageManifest $archive $file.Name } finally { $archive.Dispose() }
    if ($file.Name -cne "$($metadata.id).$($metadata.version).nupkg") { throw "Unexpected file name $($file.Name)." }
    $symbols = [IO.Path]::ChangeExtension($file.FullName, '.snupkg')
    [pscustomobject]@{
      Id = $metadata.id
      Version = $metadata.version
      Path = $file.FullName
      Symbols = if (Test-Path -LiteralPath $symbols -PathType Leaf) { $symbols } else { $null }
      Metadata = $metadata
      Dependencies = @(Get-PackageDependency $metadata | Where-Object Id -like 'Axiotypic.*' | ForEach-Object Id)
    }
  }
  $ids = @($packages.Id)
  if (@($ids | Sort-Object -Unique).Count -ne $ids.Count) { throw 'Each package must appear once.' }
  foreach ($package in $packages) { Assert-ReleasePackage $package $Version $ids $Repository $Commit }
  Get-PublishOrder $packages
}
