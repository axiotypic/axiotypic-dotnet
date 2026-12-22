#Requires -Version 7.4

# Records every published library's unshipped API changes as shipped. Run it in the pull request that sets the version
# to release. Every package ships in each release, so every library's changes ship together. A library with IsPackable
# set to false is not in the release, so its draft API stays unshipped.
[CmdletBinding()]
param([string] $Root = "$PSScriptRoot/../..")

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../packages/PackageRelease.ps1"
$Root = (Resolve-Path $Root).Path
$header = '#nullable enable'
$removed = '*REMOVED*'
# The order that the analyzer's own code fix uses.
$order = [Comparison[string]] {
  param($a, $b)
  $result = [string]::Compare($a, $b, [StringComparison]::OrdinalIgnoreCase)
  $result ? $result : [string]::CompareOrdinal($a, $b)
}

$unshippedFiles = @(Get-UnshippedApiList $Root)
if (-not $unshippedFiles.Count) { throw 'No published library has public API baselines.' }

foreach ($unshippedFile in $unshippedFiles) {
  $shippedFile = Join-Path $unshippedFile.DirectoryName 'PublicAPI.Shipped.txt'
  $changes = @(Get-Content $unshippedFile | Where-Object { $_ -and $_ -cne $header })
  if (-not $changes.Count) { continue }

  $shipped = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
  Get-Content $shippedFile | Where-Object { $_ -and $_ -cne $header } | ForEach-Object { $null = $shipped.Add($_) }
  foreach ($change in $changes) {
    if (-not $change.StartsWith($removed, [StringComparison]::Ordinal)) {
      $null = $shipped.Add($change)
    } elseif (-not $shipped.Remove($change.Substring($removed.Length))) {
      throw "$unshippedFile removes an API that $shippedFile does not list: $change"
    }
  }

  $lines = [System.Collections.Generic.List[string]]::new($shipped)
  $lines.Sort($order)
  Set-Content $shippedFile (@($header) + $lines)
  Set-Content $unshippedFile $header
  "$($unshippedFile.Directory.Name): changes recorded: $($changes.Count)."
}
