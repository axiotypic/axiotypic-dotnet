# Axiotypic.Values.Generators

A Roslyn incremental source generator for value types that wrap a single value.

The generator targets `netstandard2.0` (`IsRoslynComponent=true`). `Axiotypic.Values` references it as an analyzer
(`ReferenceOutputAssembly="false"`). It is also packaged under `analyzers/dotnet/cs` for NuGet consumers.

## What it generates

For each annotated struct, the generator emits a partial declaration containing some or all of the following, depending
on the marker attribute and the interfaces present:

- A private `readonly` backing field (`_value`) and a constructor that calls `EnsureIsValidValue`.
- `[TypeConverter(typeof(ValueTypeConverter<TSelf, T>))]` unless the struct declares its own or is nested in a generic type.
- `IEquatable<TSelf>` members: `Equals(TSelf)`, `Equals(object?)`, `GetHashCode()`.
- Equality operators `==` / `!=`.
- `IComparable<TSelf>` members and `<`, `<=`, `>`, `>=` operators (Comparable kind and above). Operators follow
  `CompareTo` and `Equals`, so for a floating-point type NaN equals itself and sorts before every other value.
- Arithmetic operators `+`, `-`, `++`, `--`, unary `+`, unary `-` (Addable kind and above; unary negation throws
  `NotImplementedException` for unsigned underlying types).
- `*`, `/`, `%` operators (Divisible kind).
- `ISpanFormattable` / `IFormattable` members: `ToString()`, `ToString(string?, IFormatProvider?)`, `TryFormat(...)`.
- `IParsable<TSelf>` and `ISpanParsable<TSelf>` members: `Parse` / `TryParse` (string and `ReadOnlySpan<char>` overloads).
  A value that wraps a `CharSequence` keeps the string that it parses, and copies the characters of a span. The generated
  `Parse` for strings calls the string `TryParse`. If you declare only a span `TryParse`, strings go through it too.
- UTF-8 formatting and parsing when the underlying type implements the matching UTF-8 interfaces and the value type
  implements `IUtf8SpanSerializable<TSelf>`. Supply `MaxSerializedByteLength` yourself.
- `MaxSerializedCharLength` static property when supplied via the attribute.
- An explicit conversion from `T`, and a conversion to `T` that is implicit by default or explicit when `ImplicitDowncast=false`.
- `AsAsciiString()` and an implicit conversion to `AsciiString` when `AsciiStringConversion=true`.
- `[JsonConverter]` naming one of the shared converters in `Axiotypic.Values.Text.Json.Serialization` when `Json` is set.
- A guard that refuses to read an invalid `default` instance when `RejectDefault=true`.

A second generator, `EfCoreValueConverterGenerator`, writes EF Core value converters. See
[EF Core value converters](#ef-core-value-converters).

The generator checks the signatures of existing constructors and selected methods across partial declarations.
See [customization hooks](#customization-hooks) for the members you can supply.

## How to use it

Reference `Axiotypic.Values.Generators` as an analyzer and `Axiotypic.Values` for the generated type converter and JSON
converters. The latter brings in the marker attributes and interfaces from `Axiotypic.Values.Abstractions`. Add a marker
attribute to a `readonly partial struct` and declare the matching interface. The struct cannot be a record or generic.
Every containing type must also be `partial`, and the outermost declaration cannot be file-local.

```csharp
using Axiotypic.Values;
using Axiotypic;

[ComparableValue(Json = ValueJson.String)]
public readonly partial struct ShortCode
    : IComparableValue<ShortCode, AsciiString>,
      IUtf8SpanSerializable<ShortCode>
{
    public const int MaxLength = 32;

    public static int MaxSerializedCharLength => MaxLength;

    public static int MaxSerializedByteLength => MaxLength;

    public static bool IsValidValue(AsciiString value) => value.Length is > 0 and <= MaxLength;
}
```

Each kind adds members to those of the kind above it:

| Attribute               | Required interface             | Adds                                   |
| ----------------------- | ------------------------------ | -------------------------------------- |
| `[EquatableValue]`      | `IEquatableValue<TSelf, T>`    | Equality, formatting, parsing          |
| `[ComparableValue]`     | `IComparableValue<TSelf, T>`   | + `CompareTo`, comparison operators    |
| `[AddableValue]`        | `IAddableValue<TSelf, T>`      | + `+`, `-`, `++`, `--`, unary `+`, `-` |
| `[DivisibleValue]`      | `IDivisibleValue<TSelf, T>`    | + `*`, `/`, `%`                        |

### Attribute properties

These are defined on the `ValueAttribute` base class:

- `MaxSerializedCharLength` emits `public static int MaxSerializedCharLength => <n>;` when set to a positive value.
- `ImplicitDowncast` makes the conversion to `T` implicit when `true` and explicit when `false`. Defaults to `true`.
- `AsciiStringConversion` adds `AsAsciiString()` and an implicit conversion to `AsciiString` when `true`. Both read the
  backing field. Use it on identifiers that wrap `Identifier` instead of writing these members by hand:
  a hand-written `implicit operator AsciiString(TSelf value) => value;` compiles and calls itself.
  When the underlying type is already `AsciiString`, `ImplicitDowncast` controls that conversion. Defaults to `false`.
- `RejectDefault` guards against uninitialized instances when `true`. Generated members that read the value then throw
  `InvalidOperationException` for an instance created with `default`, if `IsValidValue` rejects the default underlying
  value. See [Default guard](#default-guard). Defaults to `false`.
- `Json` attaches a generated `[JsonConverter]`. See [JSON converters](#json-converters). Defaults to `ValueJson.None`.

### Arithmetic operators

Generated arithmetic runs in a checked context, even in an `unchecked` block. Overflow of a built-in integer or
`decimal` throws `OverflowException`. Floating-point operations can still return infinity or NaN. A custom type
controls overflow through its own operators. If `IsValidValue` rejects the result, the wrapper throws
`ArgumentOutOfRangeException`.

For `*`, `/` and `%`, a public operator taking and returning the underlying type takes precedence over an explicit
generic-math implementation. Other arithmetic operators use generic math. Negating a value that wraps an unsigned type
(`byte`, `ushort`, `uint`, `ulong`, `nuint`, `UInt128` or `char`) throws `NotImplementedException`.

### Default guard

A value type is a struct, so `default(TSelf)` skips the constructor and its validation. Some value types accept their
default, such as a count that can be zero. Others reject it but can still format it: `Tag.Empty` is
the default `Tag`, and is written to JSON as `""`, which cannot be read back. A type whose `IsValidValue` rejects the
default, such as an index that starts at one, can set `RejectDefault = true`.

The generator then reads the backing field through a private `__GetInitializedValue()` method, which throws
`InvalidOperationException`. When `T` is a value type, it throws if the field holds `default(T)` and `IsValidValue`
rejects that value. When `T` is a reference type, it throws whenever the field is `null`, without calling
`IsValidValue`. These members use it:

- the conversions to `T` and to `AsciiString`, and `AsAsciiString()`;
- `ToString`, `TryFormat` and the UTF-8 formatting members;
- the arithmetic operators.

`Equals`, `GetHashCode`, `CompareTo` and the equality and comparison operators still read the field, so
`value == default` tests for an uninitialized instance. The guard adds no field, so the struct's size and layout do not
change. Calling a member you write yourself bypasses the guard. Generated formatting overloads check the guard
before calling a custom formatter.

### JSON converters

Set `Json` to attach a `[JsonConverter]` that names one of the existing converters in
`Axiotypic.Values.Text.Json.Serialization`. Because it names the same converter you would write by hand, the type keeps
the same JSON form.

| `Json`             | Underlying type                                             | Converter                                            |
| ------------------ | ----------------------------------------------------------- | ---------------------------------------------------- |
| `ValueJson.Number` | `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float`, `double`, `decimal` | `JsonXxxValueConverter<TSelf>`, such as `JsonInt32ValueConverter<TSelf>` |
| `ValueJson.String` | Implements `IUtf8SpanFormattable` and `IUtf8SpanParsable<T>`, and the value type implements `IUtf8SpanSerializable<TSelf>` | `JsonUtf8SpanSerializableValueConverter<TSelf, T>` |
| `ValueJson.String` | Implements `ISpanFormattable` and `ISpanParsable<T>`         | `JsonSpanSerializableValueConverter<TSelf, T>`       |

System.Text.Json source generation cannot see an attribute that another generator adds. A `JsonSerializerContext` in
the same project as the value type would serialize it as an object, so declare the attribute by hand there. A context in
another project reads the compiled attribute and works.

### EF Core value converters

Mark an empty partial class with `[EfCoreValueConverter<TValue, TStore>]` in a project that references EF Core:

```csharp
[EfCoreValueConverter<Tag, string>]
public sealed partial class TagToStringConverter;
```

The generator writes a `ValueConverter<TValue, TStore>` with a shared `Default` instance and public static `ToStore`
and `FromStore` methods, which EF Core compiled models call. It picks the first mapping that applies:

| Store type                                  | `ToStore`                                    | `FromStore`                                 |
| ------------------------------------------- | -------------------------------------------- | ------------------------------------------- |
| The underlying type `T`                     | Converts to `T`                              | Converts from `T`, which validates          |
| `string`                                    | `ToString(null, CultureInfo.InvariantCulture)` | `TValue.Parse(value, CultureInfo.InvariantCulture)` |
| A type `TValue` converts to and from         | Uses the value type's conversions            | Uses the value type's conversions           |
| A type `T` converts to and from              | Converts through `T`                         | Converts through `T`                        |

For the underlying value, the converter calls `ConvertTo` and the validating cast through `IValue<TSelf, T>`.
Hand-written types can implement these members explicitly.

Conversions between signed and unsigned integers of the same width keep every bit. This covers 8, 16, 32, 64 and
128-bit pairs and the native pair `nint` and `nuint`. For example, a converter stores `ulong.MaxValue` as `-1` in a
`long` column. Other numeric conversions use a checked context, including conversions between native and fixed-width
integers. Converting a fractional value to an integer drops the fraction, so `1.99` stored as `int` reads back as `1`.

Stored text that is not a valid value throws `FormatException` from `Parse`.

### Diagnostics

| ID          | Severity | Reported when                                                                            |
| ----------- | -------- | ---------------------------------------------------------------------------------------- |
| `AXVG0001` | Error    | A value type has more than one marker attribute.                                         |
| `AXVG0002` | Error    | A value type does not implement the value interface its attribute needs.                  |
| `AXVG0003` | Error    | `Json` asks for a converter the underlying type cannot use, or the type is nested in a generic type. |
| `AXVG0004` | Warning  | `Json` is set on a type that already declares `[JsonConverter]` or an attribute derived from it. The hand-written one is kept. |
| `AXVG0005` | Warning  | `Json` is set and the same project declares a `[JsonSerializable]` context, which cannot see the generated attribute. |
| `AXVG0006` | Error    | The generator cannot complete the EF Core converter, for example because the class or a containing type lacks `partial`, or the store type has no suitable conversion. |
| `AXVG0007` | Error    | The struct is generic or a record, the outermost type is file-local, or the struct or a containing type lacks `partial`. |

### Customization hooks

- Implement `IsValidValue(T)` publicly or implement `IValue<TSelf, T>.IsValidValue` explicitly. Generated code uses
  the interface implementation even when the struct has another overload.
- Define a static `GetString(string)` or `GetString(ReadOnlySpan<char>)` method returning `string` on the struct to
  route formatted strings through interning or pooling.
- Define `Equals(TSelf)`, `CompareTo(TSelf)`, `GetHashCode()`, `TryFormat`, `ToString`, `Parse` or `TryParse` on the
  struct to opt out of generating that member. The generator matches by signature, not just name, and an alias, a
  qualified name or a nullable annotation makes no difference. An `Equals(object)` override is kept too.
- Implement `IEquatable<TSelf>.Equals` or `IComparable<TSelf>.CompareTo` explicitly and the generator emits a public
  member that calls it, so the operators use your implementation. If you change equality, override `GetHashCode()`
  so that equal values have the same hash code.
- Explicit implementations for other types, such as `IEquatable<object>.Equals` and `IParsable<int>.Parse`, leave
  the wrapper's own members in place.
- Generated convenience overloads also call explicit implementations of `IFormattable.ToString`,
  `ISpanFormattable.TryFormat` and `ISpanParsable<TSelf>.TryParse`.

## Pipeline

1. `SyntaxProvider.ForAttributeWithMetadataName` registers an incremental pipeline for each of the four marker
   attributes (`EquatableValueAttribute`, `ComparableValueAttribute`, `AddableValueAttribute` and
   `DivisibleValueAttribute`).
2. `Analyze` checks the markers and resolves the required interface for the annotated struct. `GetValueTypeSpec` reads
   attribute arguments and inspects members across partial declarations to build a value-equatable `ValueTypeSpec`.
3. `Emitter.GenerateValueStruct` writes one source file per value type via `RegisterSourceOutput`.
   Its hint combines the metadata name of the type, which includes the namespace and the containing types, with a
   stable digest of that name and the declarations of the containing types. Types with equal simple names, names that
   differ only by case, or containing types that differ only in kind therefore get different hints.
4. `AXVG0005` combines the analysis with whether the compilation declares a `[JsonSerializable]` context, so
   it appears only where it applies.
5. `EfCoreValueConverterGenerator` runs its own `ForAttributeWithMetadataName` pipeline over
   `EfCoreValueConverterAttribute<TValue, TStore>` and emits one converter per marked class.

## Building and debugging

Build and test from the repository root with the [repository's commands](https://github.com/axiotypic/axiotypic-dotnet#build-and-test).
Define `LAUNCH_DEBUGGER` when building the generator to enable the debugger call in
`ValueTypesGenerator.Initialize`.

After an intended change to the generated source, run the generator tests with
`AXIOTYPIC_UPDATE_SNAPSHOTS=1` to rewrite the snapshots, then review the difference.

## References

- [Microsoft.Extensions.Logging.Abstractions source generator](https://github.com/dotnet/runtime/tree/main/src/libraries/Microsoft.Extensions.Logging.Abstractions/gen)
- [System.Text.Json source generator](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Text.Json/gen/JsonSourceGenerator.Emitter.cs)
- [CommunityToolkit.Mvvm source generators](https://github.com/CommunityToolkit/dotnet/tree/main/src/CommunityToolkit.Mvvm.SourceGenerators)
- [Creating a source generator, a series by Andrew Lock](https://andrewlock.net/series/creating-a-source-generator/)
