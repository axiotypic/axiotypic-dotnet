@{
  # Compare each package's API with this release. Advance it once a release is on the feed.
  Baseline = 'v0.20.0'

  # Numerics.AutomaticDifferentiation and Numerics.GaussianProcesses are not published and have no contract yet.
  ReleaseOrder = @('Axiotypic.Numerics.Ranges', 'Axiotypic.Numerics', 'Axiotypic.Numerics.FSharp',
                   'Axiotypic.Modeling', 'Axiotypic.Numerics.Regression')

  # The SDK promotes these centrally pinned dependencies into each manifest.
  CommonDependencies = @('CommunityToolkit.Diagnostics', 'CommunityToolkit.HighPerformance', 'System.IO.Hashing')
  Packages = @{
    'Axiotypic.Numerics.Ranges' = @('Axiotypic.Values.Primitives')
    'Axiotypic.Numerics' = @('Axiotypic.Collections', 'Axiotypic.Numerics.Ranges', 'System.Numerics.Tensors')
    'Axiotypic.Numerics.FSharp' = @('Axiotypic.Numerics', 'FSharp.Core', 'System.Numerics.Tensors')
    'Axiotypic.Modeling' = @('Axiotypic.Numerics', 'System.Numerics.Tensors')
    'Axiotypic.Numerics.Regression' = @('Axiotypic.Modeling', 'Axiotypic.Numerics', 'System.Numerics.Tensors')
  }

  Files = @{ 'Axiotypic.Numerics' = @('THIRD-PARTY-NOTICES.txt') }

  # The packages from other families that the consumers restore, by family directory. Validation builds them
  # from the checkout at the shared version.
  Families = @{
    collections = @('Axiotypic.Collections')
    values = @('Axiotypic.Values.Primitives')
  }

  # Every consumer must resolve exactly the common graph plus its own additions. Modeling.Tests adds nothing, so
  # it shows that Modeling brings in Numerics and not Regression.
  CommonGraph = @('Axiotypic.Modeling', 'Axiotypic.Numerics', 'Axiotypic.Numerics.Ranges', 'Axiotypic.Collections',
                  'Axiotypic.Values.Primitives', 'System.Numerics.Tensors')
  Consumers = @{
    'Modeling.Tests' = @()
    'Modeling.FSharp.Tests' = @('FSharp.Core')
    'Regression.Tests' = @('Axiotypic.Numerics.Regression')
    'Regression.FSharp.Tests' = @('Axiotypic.Numerics.Regression', 'Axiotypic.Numerics.FSharp', 'FSharp.Core')
  }
}
