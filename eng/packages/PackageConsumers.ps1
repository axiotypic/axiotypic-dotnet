#Requires -Version 7.2

function Assert-BuildRejected {
  # A build that fails for any other reason says nothing about the code that the compiler must reject.
  param([string] $Consumer, [hashtable] $Build, [int] $ExitCode, [string] $Log)
  if (!$ExitCode) { throw "$Consumer must fail to build with $($Build.Property), but it succeeded." }
  if ($Log -cnotmatch $Build.Error) {
    throw "$Consumer must fail to build with $($Build.Property) and the error '$($Build.Error)'. $Log"
  }
}

function Invoke-PackageConsumer {
  param([string] $Directory, [string] $Consumer, [string] $Work, [hashtable] $Versions,
        [string[]] $Expected, [bool] $Stable, [string] $FixtureDirectory, [hashtable[]] $FailingBuilds)
  $project = (Get-Item "$Directory/$Consumer/$Consumer.*proj").FullName
  $build = Join-Path $Work 'build'
  $cache = Join-Path $Work 'cache'
  $options = @(if ($FixtureDirectory) { "-p:FixtureDirectory=$FixtureDirectory" })
  Invoke-DotNet restore $project --configfile "$Work/NuGet.config" --packages $cache `
    --artifacts-path $build --no-http-cache --verbosity quiet @options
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
  Invoke-DotNet publish $project -c Release --no-restore --artifacts-path $build -o $output --verbosity quiet @options
  # The same project has just built without the property, so only the code that the property adds can fail.
  foreach ($failing in $FailingBuilds) {
    $log = & {
      $PSNativeCommandUseErrorActionPreference = $false
      & dotnet build $project -c Release --no-restore --artifacts-path $build "-p:$($failing.Property)=true" @options 2>&1
    }
    Assert-BuildRejected $Consumer $failing $LASTEXITCODE "$log"
    Write-Output "Rejected $Consumer with $($failing.Property)"
  }
  $executable = if ($IsWindows) { "$output/$Consumer.exe" } else { "$output/$Consumer" }
  & $executable
  if ($LASTEXITCODE) { throw "$Consumer failed with exit code $LASTEXITCODE." }
  Write-Output "Passed $Consumer"
}
