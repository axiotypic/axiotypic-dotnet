; Shipped analyzer releases

## Release 0.1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AXOG0001 | Axiotypic.Outcomes | Error | An outcome union and its containing types must be partial and visible from another file
AXOG0002 | Axiotypic.Outcomes | Error | Each case of an outcome union must be a sealed record that inherits the success or failure base
