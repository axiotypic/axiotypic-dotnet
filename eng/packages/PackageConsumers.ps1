#Requires -Version 7.2

function Test-UnitMismatch {
  param([string] $Project, [string] $Build)
  # Build only after the same project has succeeded without the intentionally invalid expression.
  $PSNativeCommandUseErrorActionPreference = $false
  $log = & dotnet build $Project -c Release --no-restore --artifacts-path $Build -p:CheckUnitMismatch=true 2>&1
  if (!$LASTEXITCODE -or "$log" -notmatch 'error FS0001:.*decimal<minute>.*decimal<s>') {
    throw "Expected the F# compiler to reject seconds as minutes. $log"
  }
}

function Invoke-PackageConsumer {
  param([string] $Directory, [string] $Consumer, [string] $Work, [hashtable] $Versions,
        [string[]] $Expected, [bool] $Stable, [string] $FixtureDirectory, [switch] $CheckUnitMismatch)
  $project = (Get-Item "$Directory/$Consumer/$Consumer.*proj").FullName
  $build = Join-Path $Work 'build'
  $cache = Join-Path $Work 'cache'
  Invoke-DotNet restore $project --configfile "$Work/NuGet.config" --packages $cache `
    --artifacts-path $build --no-http-cache --verbosity quiet
  $assets = Get-Content "$build/obj/$Consumer/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
  Assert-ConsumerGraph $assets.libraries $Consumer $Versions $Expected $Stable

  # A cached version with the same identity must never stand in for the package under test.
  foreach ($id in $Expected -like 'Axiotypic.*') {
    $name = $id.ToLowerInvariant()
    $version = $Versions[$id].ToLowerInvariant()
    $restored = Get-FileHash -LiteralPath "$cache/$name/$version/$name.$version.nupkg"
    $built = Get-FileHash -LiteralPath "$Work/feed/$id.$($Versions[$id]).nupkg"
    if ($restored.Hash -ne $built.Hash) { throw "Unexpected archive for $id $version in $Consumer." }
  }

  $output = Join-Path $Work $Consumer
  Invoke-DotNet publish $project -c Release --no-restore --artifacts-path $build -o $output --verbosity quiet `
    "-p:FixtureDirectory=$FixtureDirectory"
  if ($CheckUnitMismatch) { Test-UnitMismatch $project $build }
  $executable = if ($IsWindows) { "$output/$Consumer.exe" } else { "$output/$Consumer" }
  & $executable
  if ($LASTEXITCODE) { throw "$Consumer failed with exit code $LASTEXITCODE." }
  Write-Output "Passed $Consumer"
}
