# Every kind of check except packages from other families, which Measurements covers.
@{
  Baseline = 'v1.0.0'
  ReleaseOrder = @('Axiotypic.Widgets', 'Axiotypic.Widgets.Drafts')
  Packages = @{
    'Axiotypic.Widgets' = @()
    'Axiotypic.Widgets.Drafts' = @('Axiotypic.Widgets')
  }
  Files = @{ 'Axiotypic.Widgets' = @('THIRD-PARTY-NOTICES.txt') }

  CommonGraph = @('Axiotypic.Widgets')
  Consumers = @{
    'Labels.Tests' = @()
    'Drafts.Tests' = @('Axiotypic.Widgets.Drafts')
  }
  Fixtures = 'test/Fixtures'

  # A count in words must not compile.
  FailingBuilds = @(
    @{ Consumer = 'Labels.Tests'; Property = 'CheckCountType'; Error = "error CS1503:.*'string' to 'int'" }
  )
}
