@{
  # Compare each package's API with this release. Advance it once a release is on the feed.
  Baseline = 'v0.20.0'

  ReleaseOrder = @('Axiotypic.Measurements', 'Axiotypic.Observations', 'Axiotypic.Measurements.Numerics')

  # The SDK promotes these centrally pinned dependencies into each manifest.
  CommonDependencies = @('CommunityToolkit.Diagnostics', 'CommunityToolkit.HighPerformance', 'System.IO.Hashing')
  Packages = @{
    'Axiotypic.Measurements' = @('Axiotypic.Values')
    'Axiotypic.Observations' = @('Axiotypic.Measurements', 'Axiotypic.Values')
    'Axiotypic.Measurements.Numerics' = @('Axiotypic.Measurements', 'Axiotypic.Numerics', 'System.Numerics.Tensors')
  }

  # The packages from other families that the consumers restore, by family directory. Validation builds them
  # from the checkout at the shared version.
  Families = @{
    collections = @('Axiotypic.Collections')
    values = @('Axiotypic.Values', 'Axiotypic.Values.Abstractions',
               'Axiotypic.Values.Primitives', 'Axiotypic.Values.FSharp')
    numerics = @('Axiotypic.Numerics', 'Axiotypic.Numerics.Ranges', 'Axiotypic.Numerics.FSharp')
  }

  # The consumers read these exchange files, from this checkout and from the baseline.
  Fixtures = 'test/Fixtures'

  # Every consumer must resolve exactly the common graph plus its own additions.
  CommonGraph = @('Axiotypic.Measurements', 'Axiotypic.Values', 'Axiotypic.Values.Abstractions',
                  'Axiotypic.Values.Primitives')
  Consumers = @{
    'Definitions.Tests' = @()
    'Recording.Tests' = @('Axiotypic.Observations')
    'Projection.Tests' = @('Axiotypic.Measurements.Numerics', 'Axiotypic.Collections', 'Axiotypic.Numerics',
                           'Axiotypic.Numerics.Ranges', 'System.Numerics.Tensors')
    'Analysis.FSharp.Tests' = @('Axiotypic.Observations', 'Axiotypic.Measurements.Numerics',
                                'Axiotypic.Collections', 'Axiotypic.Numerics', 'Axiotypic.Numerics.Ranges',
                                'System.Numerics.Tensors', 'Axiotypic.Numerics.FSharp', 'Axiotypic.Values.FSharp',
                                'FSharp.Core')
  }

  # Binding seconds as minutes must not compile.
  FailingBuilds = @(
    @{ Consumer = 'Analysis.FSharp.Tests'; Property = 'CheckUnitMismatch'
       Error = 'error FS0001:.*decimal<minute>.*decimal<s>' }
  )
}
