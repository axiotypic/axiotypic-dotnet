# The least that a contract can hold. A library with no dependencies, no earlier release and one consumer.
@{
  Baseline = 'v1.0.0'
  ReleaseOrder = @('Axiotypic.Starter')
  Packages = @{ 'Axiotypic.Starter' = @() }
  Consumers = @{ 'Greeting.Tests' = @('Axiotypic.Starter') }
}
