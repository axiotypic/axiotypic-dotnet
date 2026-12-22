@{
  # Compare each package's API with this release. Advance it once a release is on the feed.
  Baseline = 'measurements/v0.3.0'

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
}
