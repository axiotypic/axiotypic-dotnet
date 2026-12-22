#Requires -Version 7.2

# Releases go to the public Axiotypic feed on feedz.io. Reading it needs no credentials.
function Get-PackageFeed {
  $base = 'https://f.feedz.io/axiotypic/axiotypic-dotnet/nuget'
  @{ Source = "$base/index.json"; Packages = "$base/v3/packages" }
}

# The NuGet flat container, which the service index names PackageBaseAddress.
function Get-FeedResponse {
  param([hashtable] $Feed, [string] $Resource)
  Invoke-WebRequest -Uri "$($Feed.Packages)/$Resource" -TimeoutSec 30 -SkipHttpErrorCheck
}

function Test-FeedVersion {
  param([hashtable] $Feed, [string] $Id, [string] $Version)
  $response = Get-FeedResponse $Feed "$($Id.ToLowerInvariant())/index.json"
  if ($response.StatusCode -eq 404) { return $false }
  if ($response.StatusCode -ne 200) { throw "Cannot check $Id (HTTP $($response.StatusCode))." }
  $versions = ($response.Content | ConvertFrom-Json).versions
  if ($versions -isnot [array]) { throw "Invalid version list for $Id." }
  return $Version.ToLowerInvariant() -cin $versions
}

function Get-PackageEntry {
  # Hash what a package delivers. Leave out the packaging parts that change each time a package is packed, and
  # a repository signature that a feed may add.
  param([IO.Stream] $Stream, [string] $Name)
  try {
    $archive = [IO.Compression.ZipArchive]::new($Stream, [IO.Compression.ZipArchiveMode]::Read, $true)
  } catch {
    throw "Cannot read $Name as a package. $($_.Exception.Message)"
  }
  try {
    foreach ($entry in $archive.Entries | Sort-Object FullName -CaseSensitive) {
      if ($entry.FullName -cin @('_rels/.rels', '[Content_Types].xml', '.signature.p7s') -or
          $entry.FullName -cmatch '^package/services/metadata/core-properties/[^/]+\.psmdcp\z') { continue }
      $content = $entry.Open()
      try { $hash = (Get-FileHash -InputStream $content -Algorithm SHA256).Hash } finally { $content.Dispose() }
      "$hash  $($entry.FullName)"
    }
  } finally { $archive.Dispose() }
}

function Assert-FeedPackage {
  param([hashtable] $Feed, $Package)
  $name = $Package.Id.ToLowerInvariant()
  $version = $Package.Version.ToLowerInvariant()
  $response = Get-FeedResponse $Feed "$name/$version/$name.$version.nupkg"
  if ($response.StatusCode -ne 200) { throw "Cannot download $name $version (HTTP $($response.StatusCode))." }
  $response.RawContentStream.Position = 0
  $remote = @(Get-PackageEntry $response.RawContentStream "$name $version from the feed")
  $file = [IO.File]::OpenRead($Package.Path)
  try { $local = @(Get-PackageEntry $file $Package.Path) } finally { $file.Dispose() }
  if (!$remote.Count -or (Compare-Object $local $remote -CaseSensitive -SyncWindow 0)) {
    throw [IO.InvalidDataException]::new("$($Package.Id) $($Package.Version) is on the feed with different contents.")
  }
}

function Get-UploadPlan {
  param([hashtable] $Feed, [array] $Packages)
  # Check every package before the first push, so that a conflict stops the release before it starts.
  foreach ($package in $Packages) {
    if (Test-FeedVersion $Feed $package.Id $package.Version) {
      Assert-FeedPackage $Feed $package
      Write-Information "Already on the feed with the same contents: $($package.Id)" -InformationAction Continue
    } else {
      $package
    }
  }
}

function Wait-FeedPackage {
  param([hashtable] $Feed, $Package, [int] $DelaySeconds = 10)
  # The version list and the package can become visible at different times after a push.
  for ($attempt = 1; $attempt -le 12; $attempt++) {
    try {
      if (!(Test-FeedVersion $Feed $Package.Id $Package.Version)) {
        throw "$($Package.Id) $($Package.Version) did not appear on the feed."
      }
      Assert-FeedPackage $Feed $Package
      return
    } catch [IO.InvalidDataException] {
      # Different contents at this version are a conflict, even on the first read.
      throw
    } catch {
      if ($attempt -eq 12) { throw }
      Start-Sleep -Seconds $DelaySeconds
    }
  }
}

function Publish-FeedPackages {
  param([hashtable] $Feed, [array] $Packages, [string] $Token)
  $pending = @(Get-UploadPlan $Feed $Packages)
  foreach ($package in $pending) {
    # Without --skip-duplicate a concurrent push fails, and the next attempt compares its contents.
    Invoke-DotNet nuget push $package.Path --source $Feed.Source --api-key $Token --no-symbols
    Wait-FeedPackage $Feed $package
  }
  # Symbols go last, for every package, so that a rerun completes the symbols of an earlier attempt.
  foreach ($package in $Packages | Where-Object Symbols) {
    Invoke-DotNet nuget push $package.Symbols --source $Feed.Source --api-key $Token --skip-duplicate
  }
}
