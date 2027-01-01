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

## Choose a constraint for generic code

Require only what the method does. Most operations need an interface from .NET, and the method then also accepts types
that are not wrappers, such as `int`. These interfaces always call the type's own members, even if it implements them
explicitly.

| To do this | Require | Generated wrappers that have it |
| --- | --- | --- |
| Parse a string or a span | `IParsable<T>` or `ISpanParsable<T>` | All |
| Format as a string or into a span | `IFormattable` or `ISpanFormattable` | All |
| Test for equality | `IEquatable<T>` | All |
| Put in order | `IComparable<T>` | `[ComparableValue]`, `[AddableValue]` and `[DivisibleValue]` |
| Add | `IAdditionOperators<T, T, T>` | `[AddableValue]` and `[DivisibleValue]` |
| Negate | `INegatableValue<T>` | Those that declare it |
| Read, check or wrap the underlying value | `IValue<TSelf, T>` | All |
| List every valid value | `IEnumeratedValue<T>` | Those that declare it |

`IValue<TSelf, T>` includes parsing, formatting and equality, so a method that requires it needs nothing more for those.

For negation, do not require `IUnaryNegationOperators<T, T>`. Wrappers around unsigned types have that operator too, and
it throws `OverflowException` for every value except zero.

```csharp
using System.Globalization;
using System.Numerics;
using Axiotypic.Values;

static T Parse<T>(string text) where T : IParsable<T> => T.Parse(text, CultureInfo.InvariantCulture);

static string Format<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);

static bool AreEqual<T>(T left, T right) where T : IEquatable<T> => left.Equals(right);

static T Add<T>(T left, T right) where T : IAdditionOperators<T, T, T> => left + right;

static T Negate<T>(T value) where T : struct, INegatableValue<T> => -value;
```

```fsharp
open System
open System.Globalization
open System.Numerics
open Axiotypic.Values

let parse<'T when 'T :> IParsable<'T>> (text: string) = 'T.Parse(text, CultureInfo.InvariantCulture)

let format<'T when 'T :> IFormattable> (value: 'T) = value.ToString(null, CultureInfo.InvariantCulture)

let areEqual<'T when 'T :> IEquatable<'T>> (left: 'T) (right: 'T) = left.Equals right

let inline add<'T when 'T :> IAdditionOperators<'T, 'T, 'T>> (left: 'T) (right: 'T) = left + right

let inline negate<'T when 'T :> INegatableValue<'T>> (value: 'T) = -value
```

## Interfaces for the generator

Four interfaces tell the generator what to write. Declare the one that matches the attribute on the struct. In a generic
method, require one only if the method needs everything that it lists.

| Interface | Attribute | What it adds |
| --- | --- | --- |
| `IEquatableValue<TSelf, T>` | `[EquatableValue]` | No members beyond `IValue<TSelf, T>`. It requires more of `T`, as described below. |
| `IComparableValue<TSelf, T>` | `[ComparableValue]` | Order: `CompareTo`, `<`, `<=`, `>` and `>=` |
| `IAddableValue<TSelf, T>` | `[AddableValue]` | `+`, `-`, `++`, `--`, and unary `+` and `-` |
| `IDivisibleValue<TSelf, T>` | `[DivisibleValue]` | `*`, `/` and `%`, and a `Zero` property that you write yourself |

Each one includes those above it. All four require `T` to implement `ISpanFormattable`, `ISpanParsable<T>` and
`IEqualityOperators<T, T, bool>`. `Guid`, `TimeSpan` and the date and time types do not implement the last one, so you
have to write a wrapper around them by hand with `IValue<TSelf, T>`.

`Sum`, `SumPrimitives` and `AveragePrimitives` in `Axiotypic.Values` need only `IValue<TSelf, T>` and `+`, so they also
accept a type of your own that has no other operator.

### Update code written for version 0.27.0

Versions after 0.27.0 do not have `IFormattableValue`, `ISpanFormattableValue`, `IParsableValue`, `ISpanParsableValue`
or `ISpanSerializableValue`. They had their own copies of members that they inherited. Formatting through one could skip
the formatter that the type implements, and the static `Parse` and `TryParse` always skipped the type's parser.

| Code for 0.27.0 | Replace it with |
| --- | --- |
| A generated struct that declares one of the five | Nothing. Delete it, because the interface for the generator already covers it. |
| A hand-written struct that declares one of the five | `IValue<TSelf, T>` |
| `where T : struct, IParsableValue<T, int>` | `where T : IParsable<T>`, or `where T : struct, IValue<T, int>` if the method also uses the underlying value |
| `IParsableValue<Code, int>.Parse(text, provider)` | `Code.Parse(text, provider)`, or `T.Parse(text, provider)` in generic code |
| The same call, if it must skip the type's own parser | `ValueParser.TryParseUnderlying<Code, int>(text, provider, out var code)` |

- **Formatting** now always gives the text that the type writes. This differs only for a type that implements
  `IFormattable.ToString` or `ISpanFormattable.TryFormat` explicitly.
- **Parsing** with the `Parse` of a generated wrapper throws `FormatException` if the wrapper rejects the value. The
  removed helpers threw `ArgumentOutOfRangeException`.
- **Compiled code** that names one of the five throws `TypeLoadException`. Rebuild it.
