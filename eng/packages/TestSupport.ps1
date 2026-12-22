#Requires -Version 7.2

function Assert-Rejected {
  param([string] $Reason, [scriptblock] $Check)
  try { & $Check } catch {
    if ($_.Exception.Message -notlike "$Reason*") { throw }
    return
  }
  throw "Validation should have failed with '$Reason'."
}
