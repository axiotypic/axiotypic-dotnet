# Optional browser WebAssembly experiment. Needs PowerShell 7.4 or later, the repository SDK and the
# wasm-tools workload. No solution edits or packages in the production graph.
param(
    [string[]]$Sources = @('https://api.nuget.org/v3/index.json'),
    # A local TrueType file to serve beside each published client, for running it in a browser.
    [string]$Font
)
$ErrorActionPreference = 'Stop'
$work = Join-Path $PSScriptRoot '../../obj/typography-evaluation/browser-review'
[void][IO.Directory]::CreateDirectory($work)
$work = (Resolve-Path -LiteralPath $work).Path
foreach ($name in 'Directory.Build.props', 'Directory.Build.targets') {
    Set-Content -LiteralPath (Join-Path $work $name) -Value '<Project />'
}
@'
<Project>
  <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="SkiaSharp" Version="4.159.0" />
    <PackageVersion Include="SkiaSharp.NativeAssets.WebAssembly" Version="4.159.0" />
    <PackageVersion Include="HarfBuzzSharp" Version="15.0.0.100" />
    <PackageVersion Include="HarfBuzzSharp.NativeAssets.WebAssembly" Version="15.0.0.100" />
    <PackageVersion Include="OpenFontSharp" Version="1.5.1" />
    <PackageVersion Include="Meziantou.Framework.Unicode" Version="2.0.19" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath (Join-Path $work 'Directory.Packages.props')

$page = @'
<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>Browser probe</title></head>
<body><pre id="out">starting</pre><script type="module" src="main.js"></script></body></html>
'@
$script = @'
import { dotnet } from './_framework/dotnet.js';
const { runMain } = await dotnet.create();
try { await runMain(); } catch (error) { document.getElementById('out').textContent = 'failed ' + error; }
'@
$restore = foreach ($source in $Sources) { '--source'; $source }
$source = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'Browser.cs')).Path
$baseline = $null
# The stock client skips the relink, as a machine without the workload would. Invariant
# globalization needs a relink, so the stock client also carries the default ICU data.
foreach ($mode in 'framework', 'managed', 'managed-stock', 'hb', 'skia') {
    $dir = Join-Path $work $mode
    $define = ($mode -split '-')[0].ToUpperInvariant()
    $relink = if ($mode -like '*-stock') { 'false' } else { 'true' }
    [void][IO.Directory]::CreateDirectory((Join-Path $dir 'wwwroot'))
    Set-Content -LiteralPath (Join-Path $dir 'wwwroot/index.html') -Value $page
    Set-Content -LiteralPath (Join-Path $dir 'wwwroot/main.js') -Value $script
    $packages = @()
    if ($define -eq 'MANAGED') { $packages += 'OpenFontSharp', 'Meziantou.Framework.Unicode' }
    if ($mode -in 'hb', 'skia') { $packages += 'HarfBuzzSharp', 'HarfBuzzSharp.NativeAssets.WebAssembly' }
    if ($mode -eq 'skia') { $packages += 'SkiaSharp', 'SkiaSharp.NativeAssets.WebAssembly' }
    $refs = $packages | ForEach-Object { '<PackageReference Include="' + $_ + '" />' }
    $project = Join-Path $dir 'Client.csproj'
    @"
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <InvariantGlobalization>$relink</InvariantGlobalization>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <WasmBuildNative>$relink</WasmBuildNative>
    <DefineConstants>`$(DefineConstants);$define</DefineConstants>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$source" />
    $($refs -join ' ')
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project

    $out = Join-Path $dir 'publish'
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse }
    dotnet restore $project @restore -v:q
    if ($LASTEXITCODE) { throw "Restore failed for $mode." }
    dotnet publish $project -c Release --no-restore -o $out -v:q
    if ($LASTEXITCODE) { throw "Publish failed for $mode." }

    # The download is the framework folder. Count each file once, then its Brotli copy.
    # A browser fetches one of the three ICU data files, so count the western European one only.
    $framework = Join-Path $out 'wwwroot/_framework'
    $files = Get-ChildItem -LiteralPath $framework -File | Where-Object Name -notmatch '^icudt_(CJK|no_CJK)'
    $raw = ($files | Where-Object { $_.Extension -notin '.br', '.gz', '.pdb', '.symbols' } |
        Measure-Object -Property Length -Sum).Sum
    $brotli = ($files | Where-Object Extension -eq '.br' | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $baseline) { $baseline = @($raw, $brotli) }
    Write-Output ("{0,-13} {1,10} bytes   Brotli {2,9}   added {3,9} and {4,9}" -f
        $mode, $raw, $brotli, ($raw - $baseline[0]), ($brotli - $baseline[1]))
    if ($Font) { Copy-Item -LiteralPath $Font -Destination (Join-Path $out 'wwwroot/font.ttf') }
}
Write-Output "Serve a publish/wwwroot folder under $work over HTTP to run a client."
