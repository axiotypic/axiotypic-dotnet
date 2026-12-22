#Requires -Version 7.2
# Check a release's packages and compare them with the feed, or push them. Only the publish job has the token.
[CmdletBinding()]
param(
  [ValidateSet('Check', 'Publish')] [string] $Mode = 'Check',
  [Parameter(Mandatory)] [string] $Directory,
  [Parameter(Mandatory)] [string] $Version
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageBuild.ps1"
. "$PSScriptRoot/PackageRelease.ps1"
. "$PSScriptRoot/PackageFeed.ps1"

# Keep the token out of Git and of every process but the push.
$token = $env:FEEDZ_PUBLISH_TOKEN
$env:FEEDZ_PUBLISH_TOKEN = $null
if ($Mode -eq 'Publish' -and !$token) { throw 'Missing FEEDZ_PUBLISH_TOKEN.' }
$directory = (Resolve-Path -LiteralPath $Directory).Path
Push-Location "$PSScriptRoot/../.."
try {
  $root = $PWD.Path
  Assert-ReleaseVersion $Version
  if ($Version -cne (Get-RepositoryVersion $root)) { throw "eng/Version.props does not declare $Version." }
  $commit = git rev-parse --verify HEAD
  if ($LASTEXITCODE) { throw 'Publishing requires a Git checkout.' }
  $packages = @(Get-ReleasePackages $directory $Version (Get-RepositoryUrl $root) $commit)
  Write-Output "Packages in publication order: $($packages.Id -join ', ')"
  $feed = Get-PackageFeed
  if ($Mode -eq 'Publish') {
    Publish-FeedPackages $feed $packages $token
    Write-Output "Published $($packages.Count) packages at $Version to $($feed.Source)"
  } else {
    $pending = @(Get-UploadPlan $feed $packages)
    Write-Output "Packages to publish: $($pending.Count) of $($packages.Count)"
  }
} finally {
  Pop-Location
}
