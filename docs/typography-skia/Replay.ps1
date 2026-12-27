# Optional Windows x64 experiment. No solution edits or packages in the production graph.
param(
    [string]$Inputs = (Join-Path $PSScriptRoot '../../obj/typography-evaluation'),
    [string[]]$Sources = @('https://api.nuget.org/v3/index.json'),
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'These measurements use PowerShell 7 on Windows x64.'
}

$Inputs = (Resolve-Path -LiteralPath $Inputs).Path
$docs = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$data = Join-Path $Inputs 'data'
& (Join-Path $docs 'typography-hybrid/Replay.ps1') -Inputs $Inputs -Unicode18
$root = (Resolve-Path -LiteralPath (Join-Path $docs '../obj/typography-evaluation')).Path
$upstream = Join-Path $root 'feature-replay-unicode18'
$manifest = Get-Content -LiteralPath (Join-Path $docs 'typography-hybrid/upstream.json') -Raw | ConvertFrom-Json
$work = Join-Path $root 'native-review'
[void][IO.Directory]::CreateDirectory($work)
foreach ($name in 'Directory.Build.props', 'Directory.Build.targets') {
    Set-Content -LiteralPath (Join-Path $work $name) -Value '<Project />'
}
@'
<Project>
  <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Meziantou.Framework.Unicode" Version="2.0.19" />
    <PackageVersion Include="OpenFontSharp" Version="1.5.1" />
    <PackageVersion Include="SkiaSharp" Version="4.159.0" />
    <PackageVersion Include="SkiaSharp.HarfBuzz" Version="4.159.0" />
    <PackageVersion Include="HarfBuzzSharp" Version="15.0.0.100" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath (Join-Path $work 'Directory.Packages.props')

$restore = foreach ($source in $Sources) { '--source'; $source }
$modes = @('probe')
if ($Publish) { $modes += 'baseline', 'hybrid', 'hbopen', 'skia' }
foreach ($mode in $modes) {
    $dir = Join-Path $work $mode
    [void][IO.Directory]::CreateDirectory($dir)
    $files = @('../../../../docs/typography-skia/Client.cs')
    $packages = @('Meziantou.Framework.Unicode')
    if ($mode -eq 'probe') {
        $files = @('../../../../docs/typography-skia/Probe.cs', '../../../../docs/typography-skia/Timing.cs')
        $packages += 'SkiaSharp.HarfBuzz'
    }
    if ($mode -in 'hybrid', 'probe') {
        $files += $manifest.core | ForEach-Object { '../../feature-replay-unicode18/' + [IO.Path]::GetFileName($_.path) }
        $files += '../../../../docs/typography-hybrid/Planning.cs', '../../../../docs/typography-hybrid/Unicode18.cs'
        $files += '../../../../docs/typography-hybrid/Glyph.cs', '../../../../docs/typography-hybrid/Result.cs'
        $files += '../../../../docs/typography-hybrid/ShapingFont.cs'
        # Expose the point count only in the local measurement copy.
        $adapter = Get-Content -LiteralPath (Join-Path $docs 'typography-hybrid/Hybrid.cs') -Raw
        $adapter.Replace('private readonly Typeface _face;',
            'private readonly Typeface _face; internal int CountPoints(ushort id) => _face.GetGlyph(id).GlyphPoints?.Length ?? 0;') |
            Set-Content -LiteralPath (Join-Path $dir 'Hybrid.cs')
        $files += 'Hybrid.cs'
        Copy-Item -LiteralPath (Join-Path $upstream 'LICENSE') -Destination (Join-Path $dir 'LICENSE')
    }
    if ($mode -in 'probe', 'hybrid', 'hbopen') { $packages += 'OpenFontSharp' }
    if ($mode -in 'hbopen', 'skia') { $packages += 'HarfBuzzSharp' }
    if ($mode -in 'probe', 'hbopen', 'skia') { $files += '../../../../docs/typography-skia/FontBytes.cs' }
    if ($mode -eq 'skia') { $packages += 'SkiaSharp' }
    $refs = $packages | ForEach-Object { '<PackageReference Include="' + $_ + '" />' }
    $project = Join-Path $dir 'Client.csproj'
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <DisableTransitiveFrameworkReferenceDownloads>true</DisableTransitiveFrameworkReferenceDownloads>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <DefineConstants>UNICODE18;$($mode.ToUpperInvariant())</DefineConstants>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$($files -join ';')" />
    $($refs -join ' ')
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project

    $settings = @('-r', 'win-x64')
    if ($mode -ne 'probe') { $settings += '-p:PublishTrimmed=true', '-p:SelfContained=true', '-p:TrimMode=full' }
    dotnet restore $project @settings @restore -v:q
    if ($LASTEXITCODE) { throw "Restore failed for $mode." }
    if ($mode -eq 'probe') {
        dotnet build $project @settings -c Release --no-restore -v:q
        if ($LASTEXITCODE) { throw 'Probe build failed.' }
        $previous = $env:DOTNET_TieredCompilation
        try {
            $env:DOTNET_TieredCompilation = '0'
            dotnet (Join-Path $dir 'bin/Release/net11.0/win-x64/Client.dll') $data $docs
            if ($LASTEXITCODE) { throw 'Probe failed.' }
        } finally { $env:DOTNET_TieredCompilation = $previous }
        continue
    }
    $out = Join-Path $dir 'publish'
    dotnet publish $project @settings -c Release --no-restore -o $out -v:q
    if ($LASTEXITCODE) { throw "Publish failed for $mode." }
    $bytes = (Get-ChildItem -LiteralPath $out -Recurse -File | Where-Object Extension -ne '.pdb' |
        Measure-Object -Property Length -Sum).Sum
    Write-Output "$mode $bytes bytes"
    & (Join-Path $out 'Client.exe') (Join-Path $data 'NotoSans-Regular.ttf') 'AV office|latn|und|ltr' "`u{0431}|cyrl|sr|ltr" 'office|latn|und|ltr|liga=0'
    if ($LASTEXITCODE) { throw "Client failed for $mode." }
}
