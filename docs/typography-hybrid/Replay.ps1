# Requires PowerShell 7.4 or later. Reads local pinned inputs and builds only the isolated comparison.
# No package download, checkout changes or solution project registration.
param([string]$Inputs = (Join-Path $PSScriptRoot '../../obj/typography-evaluation'), [switch]$Unicode18)
$ErrorActionPreference = 'Stop'
$Inputs = (Resolve-Path -LiteralPath $Inputs).Path
$pin = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json
$upstream = Join-Path $Inputs 'inspect/Fonts.Lib'
$reader = Join-Path $Inputs 'lib/OpenFontSharp.dll'
if ((Get-FileHash -LiteralPath (Join-Path $upstream 'LICENSE')).Hash -ne $pin.licenseSha256) {
    throw 'Expected the license from the pinned Fonts.Lib source archive.'
}
if ((Get-FileHash -LiteralPath $reader).Hash -ne '62680B25D47AFF56C3DEC674ACE95A4CA2B17D748C9484FBD0990BC3EB37DE3D') {
    throw 'Expected the net10.0 assembly from OpenFontSharp 1.5.1.'
}

$sources = @($pin.core)
if ($Unicode18) {
    $provider = Join-Path $Inputs 'lib/Meziantou.Framework.Unicode.dll'
    if ((Get-FileHash -LiteralPath $provider).Hash -ne 'D07CB2578626D032AD0B66160B993B58292CE2150AA257AAD523CF734FBA9058') {
        throw 'Expected the net11.0 assembly from Meziantou.Framework.Unicode 2.0.19.'
    }
} else {
    $sources += $pin.unicode17Baseline
}
$sourceRoot = Join-Path $upstream $pin.sourceRoot
$names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$sourceFiles = foreach ($entry in $sources) {
    $file = $entry.path
    if ($file -notmatch '^SharpAstro\.Fonts(\.Shaping)?/([A-Za-z]+/)?[A-Za-z]+(\.g)?\.cs$' -or
        !$names.Add([IO.Path]::GetFileName($file))) { throw "Unexpected input path $file" }
    if ((Get-FileHash -LiteralPath (Join-Path $sourceRoot $file)).Hash -ne $entry.sha256) {
        throw "Unexpected source bytes for $file at $($pin.commit)"
    }
    $file
}
Write-Output "Checking $($sourceFiles.Count) shaping sources from $($pin.commit)"

# Use only the selected source files. Keep the upstream license beside the temporary copy.
$work = Join-Path $PSScriptRoot '../../obj/typography-evaluation/feature-replay'
if ($Unicode18) { $work += '-unicode18' }
[void][IO.Directory]::CreateDirectory($work)
$work = (Resolve-Path -LiteralPath $work).Path
# Match the other isolated probes. The upstream sources build under standalone SDK defaults.
foreach ($name in 'Directory.Build.props', 'Directory.Build.targets') {
    $standalone = Join-Path $work $name
    if (!(Test-Path -LiteralPath $standalone)) { [IO.File]::WriteAllText($standalone, '<Project />') }
}
Copy-Item -LiteralPath (Join-Path $upstream 'LICENSE') -Destination (Join-Path $work 'LICENSE')
foreach ($file in $sourceFiles) {
    $contents = [IO.File]::ReadAllText((Join-Path $sourceRoot $file))
    if ($file.EndsWith('/LayoutTable.cs')) {
        $contents = $contents.Replace('internal sealed class LayoutTable', 'internal sealed partial class LayoutTable')
    }
    if ($Unicode18 -and $file.EndsWith('/ShaperBase.cs')) {
        $contents = $contents.Replace('Rune.GetUnicodeCategory(rune)', 'Meziantou.Framework.UnicodeProperties.GetGeneralCategory(rune.Value)')
    }
    [IO.File]::WriteAllText((Join-Path $work ([IO.Path]::GetFileName($file))), $contents)
}
$files = ($sourceFiles | ForEach-Object { [IO.Path]::GetFileName($_) }) -join ';'
$project = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <DefineConstants Condition="'__UCD__' == '18'">$(DefineConstants);UNICODE18</DefineConstants>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="__SOURCES__"/>
    <Compile Include="../../../docs/typography-hybrid/Glyph.cs;../../../docs/typography-hybrid/Result.cs;../../../docs/typography-hybrid/ShapingFont.cs"/>
    <Compile Include="../../../docs/typography-hybrid/Hybrid.cs;../../../docs/typography-hybrid/Planning.cs;../../../docs/typography-hybrid/Probe.cs"/>
    <Reference Include="OpenFontSharp"><HintPath>OpenFontSharp.dll</HintPath></Reference>
    <Compile Include="../../../docs/typography-hybrid/Unicode18.cs" Condition="'__UCD__' == '18'" />
    <Reference Include="Meziantou.Framework.Unicode" Condition="'__UCD__' == '18'">
      <HintPath>Meziantou.Framework.Unicode.dll</HintPath>
    </Reference>
    <None Update="LICENSE" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
'@
$path = Join-Path $work 'Trial.csproj'
$version = if ($Unicode18) { '18' } else { '17' }
[IO.File]::WriteAllText($path, $project.Replace('__SOURCES__', $files).Replace('__UCD__', $version))
if ($Unicode18) { Copy-Item -LiteralPath $provider -Destination (Join-Path $work 'Meziantou.Framework.Unicode.dll') }
Copy-Item -LiteralPath $reader -Destination (Join-Path $work 'OpenFontSharp.dll')
dotnet run -c Release --project $path -- (Join-Path $Inputs 'data') (Join-Path $PSScriptRoot '../../typography/test/Axiotypic.Typography.Tests/ReferenceValues')
if ($LASTEXITCODE) { throw 'The C# experiment failed.' }
$out = Join-Path $work 'bin/Release/net11.0'
$manifest = Get-Content -LiteralPath (Join-Path $out 'Trial.deps.json') -Raw | ConvertFrom-Json
$dependencies = @($manifest.libraries.PSObject.Properties.Name)
$expected = @('Trial', 'OpenFontSharp')
if ($Unicode18) { $expected += 'Meziantou.Framework.Unicode' }
if (Compare-Object $expected @($dependencies | ForEach-Object { $_.Split('/')[0] })) {
    throw "Unexpected application dependencies $dependencies"
}
Write-Output "Application dependencies $dependencies"
dotnet fsi --warnaserror+ "--lib:$out" -r:OpenFontSharp.dll -r:Trial.dll --exec (Join-Path $PSScriptRoot 'Client.fsx') (Join-Path $Inputs 'data')
if ($LASTEXITCODE) { throw 'The F# client failed.' }
