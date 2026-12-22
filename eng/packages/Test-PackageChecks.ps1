#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageChecks.ps1"

function Assert-Rejected {
  param([string] $Reason, [scriptblock] $Check)
  try { & $Check } catch {
    if ($_.Exception.Message -notlike "$Reason*") { throw }
    return
  }
  throw "Validation should have failed with '$Reason'."
}

$versions = @{ Product = '1.0.0'; Library = '2.0.0'; Other = '3.0.0' }
$props = [xml](Get-Content "$PSScriptRoot/../../Directory.Build.props" -Raw)
$repository = $props.SelectSingleNode('/Project/PropertyGroup/RepositoryUrl').InnerText
$commit = 'a' * 40
$spec = [xml]@"
<metadata>
  <id>Product</id><version>1.0.0</version><authors>Axiotypic</authors>
  <license type="expression">MIT</license><readme>README.md</readme>
  <description>Sample package</description><releaseNotes>Initial release</releaseNotes>
  <projectUrl>$repository</projectUrl>
  <repository type="git" url="$repository" commit="$commit" />
  <dependencies><group targetFramework="net11.0">
    <dependency id="Library" version="2.0.0" />
  </group></dependencies>
</metadata>
"@
$check = { Assert-PackageManifest $spec.metadata Product $versions @('Library') $repository $commit }
& $check
$spec.metadata.releaseNotes = ''
Assert-Rejected 'Missing stable release notes' $check
$spec.metadata.releaseNotes = 'Initial release'
$spec.metadata.dependencies.group.targetFramework = 'net10.0'
Assert-Rejected 'Product must declare one net11.0' $check
$spec.metadata.dependencies.group.targetFramework = 'net11.0'
$spec.metadata.repository.commit = 'b' * 40
Assert-Rejected 'Unexpected repository' $check
$spec.metadata.repository.commit = $commit
$spec.metadata.license.InnerText = 'missing'
Assert-Rejected 'Incomplete package metadata' $check
$spec.metadata.license.InnerText = 'MIT'
$dependency = $spec.metadata.dependencies.group.dependency
$dependency.id = 'Other'
Assert-Rejected 'Unexpected dependencies' $check
$dependency.id = 'Library'
$dependency.version = '1.0.0'
Assert-Rejected 'Product requires Library' $check
$dependency.version = $versions.Library = '2.0.0-preview.1'
Assert-Rejected 'Stable package' $check
$spec.metadata.version = $versions.Product = '1.0.0-preview.1'
& $check

$graph = @{
  'Product/1.0.0' = @{ type = 'package' }
  'Library/2.0.0' = @{ type = 'package' }
}
$versions.Product = '1.0.0'
$versions.Library = '2.0.0'
$expected = @('Product', 'Library')
$check = { Assert-ConsumerGraph $graph Sample $versions $expected $true }
& $check
$graph['Other/3.0.0'] = @{ type = 'package' }
Assert-Rejected 'Unexpected dependency graph' $check
$graph.Remove('Other/3.0.0')
$graph['Library/2.0.0'].type = 'project'
Assert-Rejected 'Sample has a non-package reference' $check
$graph.Remove('Library/2.0.0')
Assert-Rejected 'Unexpected dependency graph' $check
$graph['Library/2.0.0-preview.1'] = @{ type = 'package' }
Assert-Rejected 'Sample resolved prerelease' $check
Assert-Rejected 'Sample resolved unexpected package' {
  Assert-ConsumerGraph $graph Sample $versions $expected $false
}

function Test-Archive {
  param([string[]] $Paths)
  $stream = [IO.MemoryStream]::new()
  try {
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
      foreach ($path in $Paths) {
        $content = $zip.CreateEntry($path).Open()
        try { $content.WriteByte(1) } finally { $content.Dispose() }
      }
    } finally { $zip.Dispose() }

    $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
    try { Assert-PackageFiles $archive @('lib/net11.0/Product.dll', 'lib/net11.0/Product.xml') }
    finally { $archive.Dispose() }
  } finally { $stream.Dispose() }
}

$files = @('lib/net11.0/Product.dll', 'lib/net11.0/Product.xml')
Test-Archive $files
Assert-Rejected 'Unexpected or missing' { Test-Archive @($files[0]) }
Assert-Rejected 'Unexpected or missing' { Test-Archive ($files + 'runtimes/extra.dll') }
Assert-Rejected 'Unexpected or missing' { Test-Archive ($files + $files[0]) }
Write-Output 'Package validation rule checks passed.'
