#Requires -Version 7.2
# Exercise the release rules and the publishing path without network access, credentials or package pushes.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageRelease.ps1"
. "$PSScriptRoot/PackageFeed.ps1"

function Assert-Rejected {
  param([string] $Reason, [scriptblock] $Check)
  try { & $Check } catch {
    if ($_.Exception.Message -notlike "$Reason*") { throw }
    return
  }
  throw "Expected failure: $Reason"
}

# The checked-in version follows the policy.
$root = (Resolve-Path "$PSScriptRoot/../..").Path
Assert-ReleaseVersion (Get-RepositoryVersion $root)

foreach ($good in '0.19.0', '1.0.0', '10.20.30', '1.0.0-preview.1', '1.0.0-rc.12') { Assert-ReleaseVersion $good }
foreach ($bad in '1.0', '1.0.0.0', '01.0.0', '1.0.0+build', 'v1.0.0', '1.0.0-preview', '1.0.0-preview.0',
                 '1.0.0-preview.01', '1.0.0-beta.1', '1.0.0-Preview.1', '1.0.0-rc.1.1', "1.0.0`n", '') {
  Assert-Rejected 'Use MAJOR.MINOR.PATCH' { Assert-ReleaseVersion $bad }
}

# Each release advances past every earlier one, including the family releases before 0.19.0.
if ((Get-TagVersion 'measurements/v0.3.0').ToString() -cne '0.3.0') { throw 'Expected the version of a family tag.' }
foreach ($other in 'latest', 'v-next', 'notes/v1', 'v1.0', 'Numerics/v9.0.0') {
  if (Get-TagVersion $other) { throw "$other is not a release tag." }
}
$tags = @('numerics/v0.18.0', 'measurements/v0.3.0-preview.1', 'v0.19.0-preview.2', 'latest', 'notes/v1')
foreach ($next in '0.19.0-preview.10', '0.19.0-rc.1', '0.19.0', '0.20.0', '1.0.0-preview.1') {
  Assert-VersionAdvance $next $tags
}
Assert-Rejected '0.18.0 must advance past the earlier release numerics/v0.18.0' {
  Assert-VersionAdvance '0.18.0' $tags
}
foreach ($stale in '0.19.0-preview.1', '0.19.0-preview.2', '0.17.0') {
  Assert-Rejected "$stale must advance" { Assert-VersionAdvance $stale $tags }
}

# Small packages carry the same metadata as a real release. Each pack writes new packaging parts.
$repository = Get-RepositoryUrl $root
$commit = 'a' * 40
$output = Join-Path $root 'artifacts/release-tests'
$work = (New-Item -Type Directory -Path "$output/$([IO.Path]::GetRandomFileName())").FullName

# A release ships the API changes of every library that it publishes, and leaves a draft API alone. The value that
# counts is the one that MSBuild gives a Release build, whatever the project file says on its face.
$api = "$work/api/values/src"
$packable = [ordered]@{
  'Axiotypic.Values' = ''
  'Axiotypic.Values.DebugOnly' = '<IsPackable Condition="''$(Configuration)'' == ''Debug''">false</IsPackable>'
  'Axiotypic.Values.Draft' = '<IsPackable>false</IsPackable>'
  'Axiotypic.Values.DraftByProperty' = '<Publish>false</Publish><IsPackable>$(Publish)</IsPackable>'
  'Axiotypic.Values.Primitives' = '<IsPackable>true</IsPackable>'
}
$drafts = @($packable.Keys -like '*.Draft*')
$published = @($packable.Keys -notlike '*.Draft*')
foreach ($library in $packable.Keys) {
  $null = New-Item -Type Directory -Path "$api/$library"
  Set-Content -LiteralPath "$api/$library/$library.csproj" `
    -Value "<Project><PropertyGroup>$($packable[$library])</PropertyGroup></Project>"
  Set-Content -LiteralPath "$api/$library/PublicAPI.Shipped.txt" -Value '#nullable enable'
  Set-Content -LiteralPath "$api/$library/PublicAPI.Unshipped.txt" -Value '#nullable enable', ''
}
foreach ($library in $drafts) {
  Add-Content -LiteralPath "$api/$library/PublicAPI.Unshipped.txt" -Value "$library.Example"
}
Assert-ApiShipped "$work/api"
foreach ($library in $published) {
  Add-Content -LiteralPath "$api/$library/PublicAPI.Unshipped.txt" -Value "$library.Example"
}
Assert-Rejected "Run eng/api/Set-ShippedApi.ps1 to ship the API changes in $($published -join ', ')." {
  Assert-ApiShipped "$work/api"
}
$null = & "$root/eng/api/Set-ShippedApi.ps1" -Root "$work/api"
Assert-ApiShipped "$work/api"
foreach ($library in $packable.Keys) {
  $list = if ($library -in $drafts) { 'Unshipped' } else { 'Shipped' }
  if ("$library.Example" -cnotin (Get-Content -LiteralPath "$api/$library/PublicAPI.$list.txt")) {
    throw "Set-ShippedApi.ps1 did not leave the API of $library in the $($list.ToLowerInvariant()) list."
  }
}

function Write-Archive {
  param([string] $Path, [Collections.IDictionary] $Entries)
  $archive = [IO.Compression.ZipFile]::Open($Path, 'Create')
  try {
    foreach ($name in $Entries.Keys) {
      $writer = [IO.StreamWriter]::new($archive.CreateEntry($name).Open())
      try { $writer.Write($Entries[$name]) } finally { $writer.Dispose() }
    }
  } finally { $archive.Dispose() }
}

function New-FixturePackage {
  param([string] $Directory, [string] $Id, [string] $Version, [hashtable] $Dependencies = @{},
        [string] $Commit = $commit, [string] $Notes = 'See the release.', [string] $Content = 'Assembly',
        [switch] $Symbols, [switch] $Signed)
  $references = foreach ($name in $Dependencies.Keys | Sort-Object) {
    '<dependency id="{0}" version="{1}" />' -f $name, $Dependencies[$name]
  }
  $manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata>
  <id>$Id</id><version>$Version</version><authors>Axiotypic</authors>
  <description>Example</description><releaseNotes>$Notes</releaseNotes>
  <readme>README.md</readme><license type="expression">MIT</license>
  <projectUrl>$repository</projectUrl>
  <repository type="git" url="$repository" commit="$Commit" />
  <dependencies><group targetFramework="net11.0">$references</group></dependencies>
</metadata></package>
"@
  $entries = [ordered]@{
    "$Id.nuspec" = $manifest
    'README.md' = 'Example'
    "lib/net11.0/$Id.dll" = $Content
    "package/services/metadata/core-properties/$([guid]::NewGuid().ToString('N')).psmdcp" = [guid]::NewGuid()
    '[Content_Types].xml' = '<Types />'
    '_rels/.rels' = [guid]::NewGuid()
  }
  if ($Signed) { $entries['.signature.p7s'] = 'Repository signature' }
  $path = Join-Path $Directory "$Id.$Version.nupkg"
  Write-Archive $path $entries
  if ($Symbols) {
    Write-Archive ([IO.Path]::ChangeExtension($path, '.snupkg')) @{ "$Id.nuspec" = $manifest; "lib/net11.0/$Id.pdb" = 'Symbols' }
  }
  return $path
}

function Get-FixtureRelease {
  param([string] $Version, [hashtable[]] $Packages)
  $directory = (New-Item -Type Directory -Path "$work/$([IO.Path]::GetRandomFileName())").FullName
  foreach ($package in $Packages) { $null = New-FixturePackage $directory @package }
  Get-ReleasePackages $directory $Version $repository $commit
}

$version = '1.0.0'
$release = @(
  @{ Id = 'Axiotypic.Analysis'; Version = $version; Dependencies = @{
       'Axiotypic.Values' = $version; 'FSharp.Core' = '11.0.100' } }
  @{ Id = 'Axiotypic.Values'; Version = $version; Symbols = $true }
  @{ Id = 'Axiotypic.Collections'; Version = $version }
)
$packages = @(Get-FixtureRelease $version $release)
if (($packages.Id -join ',') -cne 'Axiotypic.Collections,Axiotypic.Values,Axiotypic.Analysis') {
  throw 'Expected each package after its dependencies.'
}
if (@($packages | Where-Object Symbols).Id -cne 'Axiotypic.Values') { throw 'Expected one symbol package.' }

Assert-Rejected 'Axiotypic.Values has version 1.0.1, not 1.0.0' {
  Get-FixtureRelease $version @(@{ Id = 'Axiotypic.Values'; Version = '1.0.1' })
}
Assert-Rejected 'Axiotypic.Analysis depends on Axiotypic.Values, which this release does not include' {
  Get-FixtureRelease $version @($release[0])
}
Assert-Rejected 'Axiotypic.Analysis requires Axiotypic.Values 0.9.0, not 1.0.0' {
  Get-FixtureRelease $version @(
    @{ Id = 'Axiotypic.Analysis'; Version = $version; Dependencies = @{ 'Axiotypic.Values' = '0.9.0' } }
    $release[1])
}
$preview = @{ Id = 'Axiotypic.Values'; Version = $version; Dependencies = @{ 'Other.Library' = '2.0.0-preview.3' } }
Assert-Rejected 'Stable package Axiotypic.Values depends on prerelease Other.Library' {
  Get-FixtureRelease $version @($preview)
}
$preview.Version = '1.0.0-preview.1'
$null = Get-FixtureRelease $preview.Version @($preview)
Assert-Rejected 'Missing release notes for Axiotypic.Values' {
  Get-FixtureRelease $version @(@{ Id = 'Axiotypic.Values'; Version = $version; Notes = '' })
}
$null = Get-FixtureRelease '1.0.0-rc.1' @(@{ Id = 'Axiotypic.Values'; Version = '1.0.0-rc.1'; Notes = '' })
Assert-Rejected 'Axiotypic.Values was not built from' {
  Get-FixtureRelease $version @(@{ Id = 'Axiotypic.Values'; Version = $version; Commit = 'b' * 40 })
}
Assert-Rejected 'Unexpected package Other.Library' {
  Get-FixtureRelease $version @(@{ Id = 'Other.Library'; Version = $version })
}
Assert-Rejected 'Circular dependencies among Axiotypic.Collections, Axiotypic.Values' {
  Get-FixtureRelease $version @(
    @{ Id = 'Axiotypic.Values'; Version = $version; Dependencies = @{ 'Axiotypic.Collections' = $version } }
    @{ Id = 'Axiotypic.Collections'; Version = $version; Dependencies = @{ 'Axiotypic.Values' = $version } })
}
$renamed = (New-Item -Type Directory -Path "$work/renamed").FullName
Move-Item (New-FixturePackage $renamed 'Axiotypic.Values' $version) "$renamed/Axiotypic.Values.nupkg"
Assert-Rejected 'Unexpected file name Axiotypic.Values.nupkg' {
  Get-ReleasePackages $renamed $version $repository $commit
}
$empty = (New-Item -Type Directory -Path "$work/empty").FullName
Assert-Rejected 'No packages in' { Get-ReleasePackages $empty $version $repository $commit }

# Stand in for the feed and for dotnet nuget push. A pushed package becomes visible through the read API.
function Get-FeedResponse {
  param([hashtable] $Feed, [string] $Resource)
  if ($Feed.Fault -and $Resource.EndsWith($Feed.Fault.Suffix)) {
    $fault = $Feed.Fault
    $fault.Requests++
    if ($fault.Requests -le $fault.Failures) {
      if ($fault.Status -eq 'timeout') { throw [TimeoutException]::new('Feed timeout.') }
      return @{ StatusCode = $fault.Status }
    }
  }
  if ($Feed.Denied) { return @{ StatusCode = 403 } }
  $id = $Resource.Split('/')[0]
  if (!$Feed.Files.ContainsKey($id)) { return @{ StatusCode = 404 } }
  if ($Resource.EndsWith('/index.json')) {
    return @{ StatusCode = 200; Content = (@{ versions = @($Feed.Version) } | ConvertTo-Json) }
  }
  return @{ StatusCode = 200; RawContentStream = [IO.MemoryStream]::new($Feed.Files[$id]) }
}

function Invoke-DotNet {
  $path = $args[2]
  if ($args[0] -cne 'nuget' -or $args[1] -cne 'push' -or $args[3] -cne '--source' -or
      $args[4] -cne $feed.Source -or $args[5] -cne '--api-key' -or $args[6] -cne 'token') {
    throw 'Unexpected push command.'
  }
  $name = [IO.Path]::GetFileName($path)
  if ($path -like '*.snupkg') {
    if ('--skip-duplicate' -cnotin $args) { throw 'Push symbols with --skip-duplicate.' }
    $feed.Symbols.Add($name)
    return
  }
  if ('--skip-duplicate' -cin $args -or '--no-symbols' -cnotin $args) { throw 'Unexpected package push.' }
  $id = $name.Replace(".$($feed.Version).nupkg", '').ToLowerInvariant()
  if ($feed.Files.ContainsKey($id)) { throw "$id $($feed.Version) already exists (HTTP 409)." }
  $feed.Uploads.Add($id)
  $feed.Files[$id] = [IO.File]::ReadAllBytes($path)
}

$feed = @{
  Source = 'https://feed.example/nuget/index.json'
  Packages = 'https://feed.example/nuget/v3/packages'
  Version = $version
  Files = @{}
  Uploads = [Collections.Generic.List[string]]::new()
  Symbols = [Collections.Generic.List[string]]::new()
}
$publish = { Publish-FeedPackages $feed $packages 'token' }
$feed.Denied = $true
Assert-Rejected 'Cannot check' $publish
$feed.Denied = $false
$pending = @(Get-UploadPlan $feed $packages)
if ($pending.Count -ne 3 -or $feed.Uploads.Count) { throw 'A check should list three packages to publish.' }

# Different contents in the last package must stop the release before the first push.
$last = $packages[-1]
$key = $last.Id.ToLowerInvariant()
$other = (New-Item -Type Directory -Path "$work/other").FullName
$changed = $release[0].Clone()
$changed.Content = 'Changed assembly'
$feed.Files[$key] = [IO.File]::ReadAllBytes((New-FixturePackage $other @changed))
Assert-Rejected '*is on the feed with different contents' $publish
if ($feed.Uploads.Count) { throw 'Pushed a package before every check had passed.' }
$wait = { Wait-FeedPackage $feed $last -DelaySeconds 0 }
$feed.Fault = @{ Suffix = '.nupkg'; Requests = 0; Failures = 0 }
Assert-Rejected '*is on the feed with different contents' $wait
if ($feed.Fault.Requests -ne 1) { throw 'Different contents must fail at once.' }
$feed.Remove('Fault')

# Packing the same source again, or a repository signature on the feed, leaves the contents the same.
$same = $release[0]
foreach ($copy in @{}, @{ Signed = $true }) {
  $rebuilt = (New-Item -Type Directory -Path "$work/$([IO.Path]::GetRandomFileName())").FullName
  $feed.Files[$key] = [IO.File]::ReadAllBytes((New-FixturePackage $rebuilt @same @copy))
  & $wait
}

# An unreadable download is a fault to retry, not a conflict.
$feed.Files[$key] = [byte[]] @(1, 2, 3)
Assert-Rejected "Cannot read $key 1.0.0 from the feed as a package" $wait

$feed.Files[$key] = [IO.File]::ReadAllBytes($last.Path)
foreach ($suffix in 'index.json', '.nupkg') {
  foreach ($status in 404, 503, 'timeout') {
    $feed.Fault = @{ Suffix = $suffix; Requests = 0; Failures = 1; Status = $status }
    & $wait
    if ($feed.Fault.Requests -ne 2) { throw "Expected one retry for $suffix ($status)." }
  }
}
$feed.Fault = @{ Suffix = '.nupkg'; Requests = 0; Failures = 12; Status = 503 }
Assert-Rejected 'Cannot download *HTTP 503*' $wait
if ($feed.Fault.Requests -ne 12) { throw 'Expected bounded retries that end with the last error.' }
$feed.Remove('Fault')

# Model a release that stopped after its first push, then finish it and run it once more.
$feed.Files.Clear()
$feed.Files[$packages[0].Id.ToLowerInvariant()] = [IO.File]::ReadAllBytes($packages[0].Path)
& $publish
& $publish
if (($feed.Uploads -join ',') -cne 'axiotypic.values,axiotypic.analysis') {
  throw 'A partial release must resume in dependency order without pushing a package twice.'
}
if (($feed.Symbols -join ',') -cne 'Axiotypic.Values.1.0.0.snupkg,Axiotypic.Values.1.0.0.snupkg') {
  throw 'Every run must push the symbols, so that a rerun completes them.'
}
Write-Output 'Release checks passed.'
