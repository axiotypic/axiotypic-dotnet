#Requires -Version 7.2

# Which families have package checks, and which of them a change can affect.

function Get-PackageFamilies {
  # A family joins by adding its contract.
  param([string] $Root)
  Get-ChildItem "$Root/*/eng/PackageContract.psd1" | ForEach-Object { $_.Directory.Parent.Name } | Sort-Object
}

function Get-FamilyDependencies {
  # The other families whose source a family's packages and consumers build from, directly or through another family.
  param([string] $Root, [string] $Family)
  $found = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
  $pending = [Collections.Generic.Queue[string]]::new()
  $pending.Enqueue($Family)
  $contract = Import-PowerShellDataFile -LiteralPath "$Root/$Family/eng/PackageContract.psd1"
  # Index the families by key: a family named keys hides the hashtable's Keys property.
  if ($contract.Families) { $contract.Families.GetEnumerator() | ForEach-Object { $pending.Enqueue($_.Key) } }
  while ($pending.Count) {
    $next = $pending.Dequeue()
    if ($next -cne $Family -and !$found.Add($next)) { continue }
    foreach ($project in Get-ChildItem "$Root/$next/src/*/*.*proj") {
      $xml = [xml](Get-Content -LiteralPath $project.FullName -Raw)
      foreach ($reference in $xml.SelectNodes("//*[local-name()='ProjectReference']/@Include")) {
        $path = [IO.Path]::GetFullPath($reference.Value.Replace('\', '/'), $project.DirectoryName)
        $other = [IO.Path]::GetRelativePath($Root, $path).Replace('\', '/').Split('/')[0]
        if ($other -cne $Family) { $pending.Enqueue($other) }
      }
    }
  }
  $found
}

function Select-ChangedFamilies {
  # The families with package checks that a change to these paths can affect. Paths are relative to the root.
  param([string] $Root, [string[]] $Paths)
  $families = @(Get-PackageFamilies $Root)
  # Every package builds with these files, and every check runs from eng/ and these workflows.
  $shared = '^(eng/|Directory\.[^/]+$|NuGet\.config$|global\.json$|\.editorconfig$' +
    '|\.github/workflows/(full|packages|publish)\.yml$)'
  if (@($Paths) -cmatch $shared) { return $families }
  # Another family's tests, benchmarks and package contract cannot change its packages.
  $sources = @($Paths) -cnotmatch '^[^/]+/(benchmarks|eng|test)/' | ForEach-Object { $_.Split('/')[0] }
  $changed = @($Paths | ForEach-Object { $_.Split('/')[0] })
  foreach ($family in $families) {
    if ($family -cin $changed -or (Get-FamilyDependencies $Root $family | Where-Object { $_ -cin $sources })) { $family }
  }
}
