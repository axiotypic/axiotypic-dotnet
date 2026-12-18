# Axiotypic.Values

The package provides validated identifiers, codes, labels, addresses, paths and quantities,
along with JSON converters. Use `TryParse` when invalid input is expected.

```csharp
using Axiotypic.Values;

if (EmailAddress.TryParse("reader@example.org", out var address))
{
    Console.WriteLine(address.DomainPart()); // example.org
}
```

`EmailAddress` accepts ASCII addresses with a dotted domain. It rejects quoted local parts,
domain literals and domain labels longer than 63 characters. Parsing checks syntax only.
`TryParse` trims whitespace and maps blank input to `EmailAddress.Empty`. For a required
address, check that the result differs from `EmailAddress.Empty`.

To define your own wrapper, add `Axiotypic.Values.Generators` as an analyzer.
This package supplies the runtime converters and references `Axiotypic.Values.Abstractions`
and `Axiotypic.Values.Primitives`.
