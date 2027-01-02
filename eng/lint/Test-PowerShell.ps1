#Requires -Version 7.4

# Lints the tracked and new PowerShell files with one version of PSScriptAnalyzer, so that every machine applies
# the same rules. The module goes under artifacts/, which Git ignores, and not into the user's modules.

$ErrorActionPreference = 'Stop'
$version = '1.25.0'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$modules = Join-Path $root 'artifacts/lint'
$manifest = "$modules/PSScriptAnalyzer/$version/PSScriptAnalyzer.psd1"
$settings = Join-Path $root 'PSScriptAnalyzerSettings.psd1'

$files = @(git -C $root ls-files --cached --others --exclude-standard '*.ps1' '*.psm1' '*.psd1' |
    ForEach-Object { Join-Path $root $_ } | Where-Object { Test-Path $_ })
if ($LASTEXITCODE) { throw 'Cannot list the PowerShell files.' }

# The analyzer looks up commands in every module on this path. Keep only PowerShell's own modules, so that the
# findings do not depend on what else a machine has installed.
$savedPath = $env:PSModulePath
$env:PSModulePath = Join-Path $PSHOME 'Modules'
try {
  if (-not (Test-Path $manifest)) {
    $null = New-Item -ItemType Directory -Path $modules -Force
    # The PowerShell Gallery sometimes fails for a moment. Try again after each of these waits, then let the error end
    # the script.
    $waits = [System.Collections.Generic.Queue[int]]@(5, 15, 45)
    while ($true) {
      try {
        Save-PSResource -Name PSScriptAnalyzer -Version "[$version]" -Repository PSGallery -Path $modules -TrustRepository
        break
      } catch {
        if (-not $waits.Count) { throw }
        $seconds = $waits.Dequeue()
        Write-Warning "Cannot download PSScriptAnalyzer. Trying again in $seconds seconds. $_"
        Start-Sleep -Seconds $seconds
      }
    }
  }
  Import-Module $manifest
  $findings = @($files | ForEach-Object { Invoke-ScriptAnalyzer -Path $_ -Settings $settings })
} finally {
  $env:PSModulePath = $savedPath
}

foreach ($finding in $findings) {
  $path = [System.IO.Path]::GetRelativePath($root, $finding.ScriptPath)
  "${path}:$($finding.Line):$($finding.Column) $($finding.Severity) $($finding.RuleName) $($finding.Message)"
}
"Checked $($files.Count) PowerShell files. Findings: $($findings.Count)."
if ($findings.Count) { exit 1 }
