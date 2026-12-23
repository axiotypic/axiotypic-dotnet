#Requires -Version 7.2
# Exercise the package rules, then run the checks on two sample families in small Git repositories of their own.
[CmdletBinding()]
param([switch] $Offline)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/PackageChecks.ps1"
. "$PSScriptRoot/PackageConsumers.ps1"
. "$PSScriptRoot/PackageContract.ps1"
. "$PSScriptRoot/PackageFamilies.ps1"
. "$PSScriptRoot/PackageRelease.ps1"
. "$PSScriptRoot/TestSupport.ps1"

$versions = @{ Product = '1.0.0'; Library = '2.0.0'; Other = '3.0.0' }
$repository = Get-RepositoryUrl "$PSScriptRoot/../.."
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
Assert-Rejected 'Missing release notes for Product' $check
$spec.metadata.releaseNotes = 'Initial release'
$spec.metadata.dependencies.group.targetFramework = 'net10.0'
Assert-Rejected 'Product must declare one net11.0' $check
$spec.metadata.dependencies.group.targetFramework = 'net11.0'
$spec.metadata.repository.commit = 'b' * 40
Assert-Rejected 'Product was not built from' $check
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

# A package with no dependencies declares an empty group.
$group = $spec.metadata.dependencies.group
$null = $group.RemoveChild($dependency)
Assert-Rejected 'Unexpected dependencies for Product' $check
Assert-PackageManifest $spec.metadata Product $versions @() $repository $commit
$null = $group.AppendChild($dependency)
Assert-Rejected 'Unexpected dependencies for Product. Found Library' {
  Assert-PackageManifest $spec.metadata Product $versions @() $repository $commit
}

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

# A build that must fail has to fail with the expected error.
$failing = @{ Consumer = 'Sample'; Property = 'CheckCount'; Error = "error CS1503:.*'string' to 'int'" }
$log = "Program.cs(9,7): error CS1503: Argument 2: cannot convert from 'string' to 'int'"
Assert-BuildRejected Sample $failing 1 $log
Assert-Rejected 'Sample must fail to build with CheckCount, but it succeeded' { Assert-BuildRejected Sample $failing 0 '' }
Assert-Rejected 'Sample must fail to build with CheckCount and the error' {
  Assert-BuildRejected Sample $failing 1 'Program.cs(9,7): error CS0103: The name does not exist'
}

$root = (Resolve-Path "$PSScriptRoot/../..").Path
$work = (New-Item -Type Directory -Path "$root/artifacts/package-tests/$([IO.Path]::GetRandomFileName())").FullName

# A change selects its own family and every family that builds from it, directly or through another one.
$tree = "$work/tree"
$references = @{
  first = '..\..\..\second\src\Second\Second.csproj'
  second = '../../../third/src/Third/Third.csproj'
  third = '../Other/Other.csproj'
  fourth = '../Other/Other.csproj'
  fifth = '../Other/Other.csproj'
}
foreach ($family in $references.Keys) {
  $null = New-Item -Type Directory -Path "$tree/$family/src/$family", "$tree/$family/eng"
  Set-Content "$tree/$family/src/$family/$family.csproj" -Value ('<Project Sdk="Microsoft.NET.Sdk"><ItemGroup>' +
    "<ProjectReference Include=`"$($references[$family])`" /></ItemGroup></Project>")
}
Set-Content "$tree/first/eng/PackageContract.psd1" -Value '@{ }'
Set-Content "$tree/fourth/eng/PackageContract.psd1" -Value "@{ Families = @{ fifth = @('Fifth') } }"
$selections = [ordered]@{
  'first/eng/PackageContract.psd1' = 'first'
  'first/test/PackageConsumers/Sample.Tests/Program.cs' = 'first'
  'second/src/second/Second.cs' = 'first'
  'third/Directory.Build.props' = 'first'
  'third/eng/PackageContract.psd1' = ''
  'third/test/Third.Tests/Tests.cs' = ''
  'third/benchmarks/Third.Benchmarks/Program.cs' = ''
  'fifth/src/fifth/Fifth.cs' = 'fourth'
  'docs/guide.md' = ''
  'eng/Version.props' = 'first,fourth'
  'Directory.Packages.props' = 'first,fourth'
  'first/Directory.Packages.props' = 'first'
  '.github/workflows/packages.yml' = 'first,fourth'
  '.github/workflows/full.yml' = 'first,fourth'
  '.github/workflows/ci.yml' = ''
}
foreach ($path in $selections.Keys) {
  $selected = @(Select-ChangedFamilies $tree 'README.md', $path) -join ','
  if ($selected -cne $selections[$path]) { throw "A change to $path selected '$selected', not '$($selections[$path])'." }
}
if (Select-ChangedFamilies $tree @()) { throw 'No change should select no family.' }
$dependencies = @(Get-FamilyDependencies $root 'measurements') -join ','
if ($dependencies -cne 'collections,numerics,values') { throw "Measurements depends on $dependencies." }
Write-Output 'Family selection checks passed.'

function New-SampleRepository {
  # The build files and scripts of this checkout, with the sample families in place of the real ones. The release
  # v1.0.0 holds only the widgets, so the other families are new.
  param([string] $Name, [scriptblock] $Change)
  $path = (New-Item -Type Directory -Path "$work/$Name").FullName
  $git = {
    git -C $path -c user.name=Test -c user.email=test@example.invalid -c commit.gpgSign=false -c tag.gpgSign=false @args
    if ($LASTEXITCODE) { throw "git $($args[0]) failed with exit code $LASTEXITCODE." }
  }
  $commit = {
    param([string] $Version)
    Set-Content "$path/eng/Version.props" -Value ('<Project><PropertyGroup>' +
      "<AxiotypicVersion>$Version</AxiotypicVersion></PropertyGroup></Project>")
    & $git add --all
    & $git commit --quiet --message "Release $Version"
  }
  foreach ($file in 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props', 'NuGet.config',
                    'global.json', '.editorconfig', '.gitignore', 'eng') {
    Copy-Item "$root/$file" $path -Recurse
  }
  Copy-Item "$PSScriptRoot/samples/widgets" $path -Recurse
  & $git init --quiet
  & $git remote add origin $repository
  & $commit '1.0.0'
  & $git tag v1.0.0

  Copy-Item "$PSScriptRoot/samples/starter" $path -Recurse
  Copy-Item "$PSScriptRoot/samples/widgets" "$path/gadgets" -Recurse
  Add-Content "$path/widgets/test/Fixtures/labels-v1.txt" -Value 'cog|2|cog x2'
  if ($Change) { & $Change "$path/widgets/src/Axiotypic.Widgets" }
  & $commit '1.1.0'
  return $path
}

$good = New-SampleRepository good
if ((Get-PackageFamilies $good) -join ',' -cne 'gadgets,starter,widgets') { throw 'Each sample should join by its contract.' }

# The contract must be complete, and a mistake in it must not turn off a check.
$file = "$good/widgets/eng/PackageContract.psd1"
$text = Get-Content $file -Raw
$null = Get-PackageContract $good widgets
$null = Get-PackageContract $good starter
$mistakes = [ordered]@{
  "Fixtures = 'test/Fixtures'" = "Fixture = 'test/Fixtures'", '* has unknown settings: Fixture.'
  "= 'test/Fixtures'" = "= 'test/Missing'", 'widgets has no fixtures in test/Missing'
  "Baseline = 'v1.0.0'" = '', '* must set Baseline.'
  "Files = @{ 'Axiotypic.Widgets'" = "Files = @{ 'Axiotypic.Widget'", 'Files names packages with no contract: Axiotypic.Widget.'
  "Consumer = 'Labels.Tests'" = "Consumer = 'Label.Tests'", 'FailingBuilds names no consumer Label.Tests'
  "; Error = " = '; Errors = ', '* must set Error.'
  "'Labels.Tests' = @()" = '', 'Every consumer of widgets must have a contract'
  "@('Axiotypic.Widgets', 'Axiotypic.Widgets.Drafts')" = "@('Axiotypic.Widgets')", 'ReleaseOrder must list each package'
}
foreach ($original in $mistakes.Keys) {
  $replacement, $reason = $mistakes[$original]
  if (!$text.Contains($original)) { throw "The sample contract does not contain $original." }
  Set-Content $file -Value $text.Replace($original, $replacement)
  Assert-Rejected $reason { Get-PackageContract $good widgets }
}
# A list of one can omit the @().
Set-Content $file -Value $text.Replace("CommonGraph = @('Axiotypic.Widgets')", "CommonGraph = 'Axiotypic.Widgets'")
if ((Get-PackageContract $good widgets).CommonGraph -isnot [array]) { throw 'Expected a list of one package.' }
# A library in development can wait for its contract. A published one cannot.
$partial = $text -replace "(?m)^    'Axiotypic\.Widgets\.Drafts' = .*$" -replace ", 'Axiotypic\.Widgets\.Drafts'\)", ')'
Set-Content $file -Value $partial
$skipped = Get-PackageContract $good widgets 3>&1 | Where-Object { $_ -is [Management.Automation.WarningRecord] }
if ("$skipped" -notlike 'Axiotypic.Widgets.Drafts is not published and has no contract*') { throw 'Expected a warning.' }
$project = "$good/widgets/src/Axiotypic.Widgets.Drafts/Axiotypic.Widgets.Drafts.csproj"
$source = Get-Content $project -Raw
Set-Content $project -Value $source.Replace('<IsPackable>false</IsPackable>', '')
Assert-Rejected 'Axiotypic.Widgets.Drafts is published, so it must have a contract' { Get-PackageContract $good widgets }
Set-Content $project -Value $source -NoNewline
Set-Content $file -Value $text -NoNewline
Write-Output 'Package contract checks passed.'

# The new parameter type breaks callers that are already compiled, but the consumers still build and pass.
$api = New-SampleRepository api {
  param([string] $Library)
  foreach ($file in 'WidgetLabel.cs', 'PublicAPI.Shipped.txt') {
    Set-Content "$Library/$file" -Value (Get-Content "$Library/$file" -Raw).Replace('int count', 'long count')
  }
}
# The new text keeps the API, so only a consumer can notice it.
$behavior = New-SampleRepository behavior {
  param([string] $Library)
  $file = "$Library/WidgetLabel.cs"
  Set-Content $file -Value (Get-Content $file -Raw).Replace('x{count}', '{count} pcs')
}

# Each run is the command that the workflows use. The runs share no files, so they can go side by side.
$runs = @(
  @{ Root = $good; Family = 'widgets'; Passes = $true; Expected = @(
      'Compared Axiotypic.Widgets with 1.0.0', 'v1.0.0 did not publish Axiotypic.Widgets.Drafts'
      'Testing consumers with the current fixtures', 'Labels checked: 2'
      'Testing consumers with the baseline fixtures', 'Labels checked: 1'
      'Rejected Labels.Tests with CheckCountType', 'Passed Labels.Tests', 'Passed Drafts.Tests') }
  @{ Root = $good; Family = 'gadgets'; Passes = $true; Expected = @(
      'v1.0.0 did not publish Axiotypic.Widgets.', 'v1.0.0 has no fixtures for gadgets', 'Labels checked: 1') }
  @{ Root = $good; Family = 'starter'; Passes = $true; Expected = @(
      'v1.0.0 did not publish Axiotypic.Starter', 'Testing consumers', 'Passed Greeting.Tests') }
  @{ Root = $api; Family = 'widgets'; Passes = $false; Expected = @('CP0002', 'dotnet pack failed') }
  @{ Root = $behavior; Family = 'widgets'; Passes = $false; Expected = @(
      'Compared Axiotypic.Widgets with 1.0.0', 'The order changed', 'Drafts.Tests failed with exit code') }
)
$results = $runs | ForEach-Object -ThrottleLimit 4 -Parallel {
  Set-Location $_.Root
  $options = @(if ($using:Offline) { '-Offline' })
  $log = pwsh -NoProfile -File eng/packages/Validate-Packages.ps1 $_.Family @options 2>&1 | Out-String
  @{ Run = $_; Passed = !$LASTEXITCODE; Log = $log }
}
foreach ($result in $results) {
  $run = $result.Run
  $name = "$($run.Family) in $(Split-Path $run.Root -Leaf)"
  if ($result.Passed -ne $run.Passes) { throw "Unexpected result for ${name}: $($result.Log)" }
  foreach ($line in $run.Expected) {
    if (!$result.Log.Contains($line)) { throw "The log for $name does not contain '$line'. $($result.Log)" }
  }
  Write-Output "$($run.Passes ? 'Passed' : 'Stopped') $name"
}
Write-Output 'Sample family checks passed.'
