#Requires -Version 7.2
# Check that the checkout can be released, and print its version. A tag run needs the tag v<version> on a commit
# on main. A run without a tag rehearses the version that main declares.
[CmdletBinding()]
param([string] $Tag)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageRelease.ps1"

Push-Location "$PSScriptRoot/../.."
try {
  $version = Get-RepositoryVersion $PWD.Path
  Assert-ReleaseVersion $version
  if ($Tag -and $Tag -cne "v$version") { throw "The tag $Tag does not match $version in eng/Version.props." }

  $commit = git rev-parse --verify HEAD
  if ($LASTEXITCODE) { throw 'A release requires a Git checkout.' }
  git merge-base --is-ancestor HEAD refs/remotes/origin/main
  if ($LASTEXITCODE) { throw 'Release a commit on main.' }

  if ($Tag) {
    $ref = "refs/tags/$Tag"
    $target = git rev-parse --verify "$ref^{commit}"
    if ($LASTEXITCODE -or $target -cne $commit) { throw "$Tag does not identify this commit." }
    # A rerun can check out an old event ref. Check that the tag on the remote has not moved.
    $local = git rev-parse --verify $ref
    $remote = git ls-remote --exit-code --refs origin $ref
    if ($LASTEXITCODE -or $remote -cne "$local`t$ref") { throw "$Tag was deleted or moved." }
  }

  $tags = @(git tag --list)
  if ($LASTEXITCODE) { throw 'Cannot list the release tags.' }
  Assert-VersionAdvance $version @($tags | Where-Object { $_ -cne $Tag })
  Assert-ApiShipped $PWD.Path

  Write-Output "Releasing $version from $commit"
  if ($env:GITHUB_OUTPUT) { "version=$version" >> $env:GITHUB_OUTPUT }
} finally {
  Pop-Location
}
