# Axiotypic.Values.Abstractions

Use `IValue<TSelf, T>` to work with different wrappers around the same underlying type.
A generic method can check a wrapper's validation rule before constructing a value.

```csharp
using Axiotypic.Values;

static bool Accepts<TValue>(int number) where TValue : struct, IValue<TValue, int>
    => TValue.IsValidValue(number);
```

For a generated wrapper, reference `Axiotypic.Values` and `Axiotypic.Values.Generators`. The former includes these
abstractions as a dependency and supplies the runtime converters. Pair the marker attribute with its interface, such as
`[ComparableValue]` with `IComparableValue<TSelf, T>`. Use the wrapper itself for `TSelf`.
