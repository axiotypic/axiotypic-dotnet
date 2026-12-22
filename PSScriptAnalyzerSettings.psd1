# PowerShell rules. Run `pnpm lint:powershell`. The PowerShell extension for VS Code also reads this file.
@{
  Severity = @('Error', 'Warning')
  ExcludeRules = @(
    # Internal helpers return collections and create fixtures. They are not cmdlets for others to call,
    # so they need neither singular nouns nor -WhatIf.
    'PSUseSingularNouns'
    'PSUseShouldProcessForStateChangingFunctions'
  )
}
