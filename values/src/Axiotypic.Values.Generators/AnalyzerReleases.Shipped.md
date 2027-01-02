; Shipped analyzer releases

## Release 0.2.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AXVG0001 | Axiotypic.Values | Error | Value type has multiple marker attributes
AXVG0002 | Axiotypic.Values | Error | Value type does not implement a value interface
AXVG0003 | Axiotypic.Values | Error | JSON converter cannot be generated for the Json setting
AXVG0004 | Axiotypic.Values | Warning | Json setting on a type that declares its own JSON converter
AXVG0005 | Axiotypic.Values | Warning | Generated JSON converter is invisible to System.Text.Json source generation
AXVG0006 | Axiotypic.Values | Error | EF Core value converter cannot be generated

## Release 0.19.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AXVG0007 | Axiotypic.Values | Error | Value type is a record struct, generic or file-local

## Release 0.24.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AXVG0008 | Axiotypic.Values | Error | Generated unsigned value declares support for negation

## Release 0.28.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AXVG0009 | Axiotypic.Values | Warning | Value type declares its own equality but not a hash code
AXVG0010 | Axiotypic.Values | Error | Value type would use default text that loses part of the value
