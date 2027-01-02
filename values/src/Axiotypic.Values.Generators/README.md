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
- Arithmetic operators `+`, `-`, `++`, `--`, unary `+`, unary `-` (Addable kind and above; for unsigned underlying
  types, unary negation throws `OverflowException` unless the value is zero).
- `*`, `/`, `%` operators (Divisible kind).
- `ISpanFormattable` / `IFormattable` members: `ToString()`, `ToString(string?, IFormatProvider?)`, `TryFormat(...)`.
  They write the text of the underlying type, except for a [date](#dates-and-times).
- `IParsable<TSelf>` and `ISpanParsable<TSelf>` members: `Parse` / `TryParse` (string and `ReadOnlySpan<char>`
  overloads, each with and without a provider). A value that wraps a `CharSequence` keeps the string that it parses, and
  copies the characters of a span. The generated `Parse` for strings calls the string `TryParse`. If you declare only a
  span `TryParse`, strings go through it too.
- UTF-8 formatting and parsing when the underlying type implements the matching UTF-8 interfaces and the value type
  implements `IUtf8SpanSerializable<TSelf>`. Supply `MaxSerializedByteLength` yourself.
- `MaxSerializedCharLength` static property when supplied via the attribute.
- An explicit conversion from `T`, and a conversion to `T` that is implicit by default or explicit when `ImplicitDowncast=false`.
- `AsAsciiString()` and an implicit conversion to `AsciiString` when `AsciiStringConversion=true`.
- `[JsonConverter]` naming one of the shared converters in `Axiotypic.Values.Text.Json.Serialization` when `Json` is set.
- A guard and a `TryGetValue(out T value)` method when `RejectDefault=true`.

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

These interfaces are for the struct. A generic method seldom needs everything that one lists, so
[choose a narrower constraint](https://github.com/axiotypic/axiotypic-dotnet/blob/main/values/src/Axiotypic.Values.Abstractions/README.md#choose-a-constraint-for-generic-code)
there.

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
- `TryFormatDefault` lets your own `TryFormat` write text for an uninitialized instance of a type that sets
  `RejectDefault`. See [Write text for the default](#write-text-for-the-default). Defaults to `false`.
- `Json` attaches a generated `[JsonConverter]`. See [JSON converters](#json-converters). Defaults to `ValueJson.None`.

### Arithmetic operators

Generated arithmetic runs in a checked context, even in an `unchecked` block. Overflow of a built-in integer or
`decimal` throws `OverflowException`. Floating-point operations can still return infinity or NaN. A custom type
controls overflow through its own operators. If `IsValidValue` rejects the result, the wrapper throws
`ArgumentOutOfRangeException`.

For `*`, `/` and `%`, a public operator taking and returning the underlying type takes precedence over an explicit
generic-math implementation. Other arithmetic operators use generic math. For a value that wraps an unsigned type
(`byte`, `ushort`, `uint`, `ulong`, `nuint`, `UInt128` or `char`), unary minus gives the same result as subtracting the
value from zero. Zero gives zero, and any other value throws `OverflowException`.

For addition alone, use `IAdditionOperators` from `System.Numerics`. For unary minus, require
`INegatableValue<TSelf>` from `Axiotypic.Values`. Declare it alongside `IAddableValue` or `IDivisibleValue` on a wrapper
whose domain supports negation. The generated operator satisfies both interfaces. A signed field alone cannot tell
the generator whether the domain allows negative values. For example, a temperature change can be negative, but
a percentage restricted to 0 through 100 cannot.

```csharp
static T Add<T>(T left, T right) where T : IAdditionOperators<T, T, T> => left + right;

static T Negate<T>(T value) where T : struct, INegatableValue<T> => -value;
```

```fsharp
let inline add<'T when 'T :> IAdditionOperators<'T, 'T, 'T>> (left: 'T) (right: 'T) = left + right

let inline negate<'T when 'T :> INegatableValue<'T>> (value: 'T) = -value
```

### Default guard

A value type is a struct, so `default(TSelf)` skips the constructor and its validation. Some value types accept their
default, such as a count that can be zero. Others reject it but can still format it: `Tag.Empty` is the default `Tag`,
and formats as empty text. A type whose `IsValidValue` rejects the default, such as an index that starts at one, can set
`RejectDefault = true`.

Use `TryGetValue` when the wrapper may be uninitialized. It returns `false` and sets the output to `default(T)` if
the field holds a default value that `IsValidValue` rejects. For a reference type, a null field always fails without
calling `IsValidValue`. A valid default, such as zero, succeeds. Both settings of `ImplicitDowncast` give the same
result. These examples read a guarded three-letter code.

```csharp
if (code.TryGetValue(out var raw))
{
    Console.WriteLine(raw);
}
```

```fsharp
match code.TryGetValue() with
| true, raw -> printfn "%O" raw
| false, _ -> ()
```

Conversions to `T` and `AsciiString`, `AsAsciiString()`, formatting (including UTF-8) and arithmetic still throw
`InvalidOperationException` for an uninitialized instance. They use a private check even if you supply your own
`TryGetValue`.

The shared JSON converters check the guard before they write a value or a property name, even if the type has a custom
formatter. Without the guard, they still throw `InvalidOperationException` for a default that they could not read back,
because `TryParse` rejects its text or `TryFromValue` rejects its number. `Equals`, `GetHashCode`,
`CompareTo` and the equality and comparison operators still read the field directly. The guard adds no field, so the
struct's size and layout do not change. Calling a member you write yourself bypasses the guard. Generated formatting
overloads check the guard before calling a custom formatter, unless you set `TryFormatDefault`. A matching
`TryGetValue(out T)` that you declare in a partial struct takes precedence over the generated method.

#### Write text for the default

A log or an error message may need to show an uninitialized value. Define `TryFormat` on the struct and set
`TryFormatDefault = true` with `RejectDefault = true`:

```csharp
[EquatableValue(RejectDefault = true, TryFormatDefault = true, MaxSerializedCharLength = 15)]
public readonly partial struct DiagnosticId : IEquatableValue<DiagnosticId, int>
{
    public static bool IsValidValue(int value) => value > 0;

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (TryGetValue(out var value))
        {
            return value.TryFormat(destination, out charsWritten, format, provider);
        }

        const string text = "<uninitialized>";
        var success = text.TryCopyTo(destination);
        charsWritten = success ? text.Length : 0;
        return success;
    }
}
```

The generated overloads then write the same text as your method:

```csharp
Span<char> buffer = stackalloc char[15];
default(DiagnosticId).TryFormat(buffer, out var written); // true, and writes "<uninitialized>"
```

```fsharp
let buffer = Array.zeroCreate<char> 15
let ok, written = Unchecked.defaultof<DiagnosticId>.TryFormat(buffer.AsSpan()) // true, and writes "<uninitialized>"
```

This applies to `TryFormat(Span<char>, out int)` and the three `TryFormatInvariant` overloads. Your method receives the
format and provider as usual, and can implement `ISpanFormattable.TryFormat` explicitly. Generated `ToString` methods,
UTF-8 formatting, conversions to `T` and the shared JSON converters still throw. The setting has no effect if
`RejectDefault` is `false` or the generator writes `TryFormat`.

Some callers use your four-argument method directly, whatever this setting is. An interpolated string in C# is one.

### Compatibility of generated operators

Keep the implicit conversion on existing wrappers. In `Axiotypic.Globalization`, `CountryCode`, `CountryCode3`,
`CurrencyCode` and `LanguageCode2` all expose it and reject their default. For a new wrapper, set
`ImplicitDowncast = false` if every throwing conversion should be visible at the call site. Both forms still validate.

Changing an existing wrapper to require a cast replaces `op_Implicit` with `op_Explicit`. In C#, replace
`AsciiChar3 raw = code` with `code.TryGetValue(out var raw)` and check the result, or use `(AsciiChar3)code` for a
known valid code. In F#, replace `CurrencyCode.op_Implicit code` with the match above, or use
`CurrencyCode.op_Explicit code` only after the wrapper changes. Such a change needs a separate release decision.
Regenerate the wrapper and rebuild its callers together.

The packages publish the arithmetic interfaces and generic collection methods. Generated arithmetic operators belong
to the consuming assemblies. `IAddableValue` and `IDivisibleValue` keep unary minus. Without it, generic `-value` calls
that require them would not compile, and nor would explicit implementations of `IUnaryNegationOperators`. Generic code
does not need a smaller `IAddableValue`, because it can require the separate interfaces above. To negate values, declare
`INegatableValue` on the types that support it.

Up to version 0.25.0, unary minus on a value that wraps an unsigned type always threw `NotImplementedException`, even
for zero. Later versions return zero for zero and throw `OverflowException` for any other value. Rebuild the project that
declares the wrapper to get this behavior, and update any handler or test that expects `NotImplementedException`. An
unsigned wrapper still cannot declare `INegatableValue`, because only zero has a negation that it can represent.

### Dates and times

A wrapper normally uses the text of its underlying type. For a `Guid`, `TimeSpan`, `Rune` or `IPNetwork`, that text holds
the whole value. For the date and time types it does not, or it depends on the culture:

| Underlying type | Text of the underlying type in the invariant culture | The wrapper |
| --- | --- | --- |
| `DateOnly` | `12/31/2026` | Writes `2026-12-31` |
| `TimeOnly` | `13:45`, without seconds | Must supply its own text, or `AXVG0010` is reported |
| `DateTime` | `12/31/2026 13:45:59`, without fractions of a second or the `Kind` | Must supply its own text, or `AXVG0010` is reported |
| `DateTimeOffset` | `12/31/2026 13:45:59 +02:00`, without fractions of a second | Must supply its own text, or `AXVG0010` is reported |

#### A date

If you give no format, a wrapper around `DateOnly` writes `yyyy-MM-dd` in the Gregorian calendar, whatever the culture.
This is also its text in JSON and in a `string` column.

```csharp
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 10)]
public readonly partial struct ShipDate : IComparableValue<ShipDate, DateOnly>
{
    public static bool IsValidValue(DateOnly value) => value.Year >= 2000;
}
```

```csharp
var thai = CultureInfo.GetCultureInfo("th-TH");
var date = ShipDate.FromValue(new DateOnly(2026, 12, 31));
string text = date.ToString();                   // "2026-12-31"
string local = date.ToString("dd/MM/yyyy", thai); // "31/12/2569"
```

```fsharp
let thai = CultureInfo.GetCultureInfo "th-TH"
let date = ShipDate.FromValue(DateOnly(2026, 12, 31))
let text = date.ToString() // "2026-12-31"
let local = date.ToString("dd/MM/yyyy", thai) // "31/12/2569"
```

`Parse` and `TryParse` read only `yyyy-MM-dd`, and ignore the provider. `01/02/2026` is January 2 in one culture and
February 1 in another, and in the Thai culture `DateOnly.Parse` reads `2026-12-31` as a day in 1483. To read other text,
call `DateOnly.ParseExact` with its format, then `ShipDate.FromValue`.

To accept more text everywhere, [declare your own `TryParse`](#customization-hooks). In it, call `DateOnly.TryParseExact`
and not `ValueParser.TryParseUnderlying`, which reads the date in the calendar of the provider.

#### A time, or a date with a time

Declare `TryFormat` for `Span<char>` and `TryParse` for `ReadOnlySpan<char>`. The `O` format keeps the whole value:

```csharp
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 33)]
public readonly partial struct RecordedAt : IComparableValue<RecordedAt, DateTime>
{
    public static bool IsValidValue(DateTime value)
        => value.Kind != DateTimeKind.Local || !TimeZoneInfo.Local.IsInvalidTime(value);

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        => _value.TryFormat(destination, out charsWritten, format.IsEmpty ? "O" : format, provider);

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out RecordedAt result)
    {
        if (DateTime.TryParseExact(s, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
        {
            return TryFromValue(value, out result);
        }

        result = default;
        return false;
    }
}
```

`RoundtripKind` keeps the `Kind`. Without it, a UTC time becomes a local time. For `DateTimeOffset` and `TimeOnly`, use
`DateTimeStyles.None`. The longest `O` text has 33 characters for `DateTime` and `DateTimeOffset`, and 16 for `TimeOnly`.

A local `DateTime` is written with its offset from UTC. A computer in another time zone reads the same instant, but as
its own local time. To keep the offset, wrap a `DateTimeOffset`.

When summer time starts, the clock skips some local times. In London, 01:30 on March 29, 2026 does not exist, and its
`O` text is read back as 02:30. `IsValidValue` above rejects such a time.

`DateTime` equality ignores the `Kind`, and `DateTimeOffset` equality ignores the offset. The wrappers do the same, so
EF Core does not save a change to only the `Kind` or the offset unless you
[add a comparer](https://github.com/axiotypic/axiotypic-dotnet/blob/main/values/src/Axiotypic.Values.EntityFrameworkCore/README.md#dates-with-times).

A wrapper nested in a generic type can take its underlying type from a type parameter. If the constraints allow
`DateOnly` or one of the types above, `AXVG0010` is reported, because the generator cannot know which type you will use.
Name the underlying type, add a constraint that these types do not meet, such as `INumber<T>`, or declare the members.

If the wrapper also implements `IUtf8SpanSerializable<TSelf>`, declare the UTF-8 `TryFormat` too. The generator cannot
check that your text keeps the whole value.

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
and `FromStore` methods, which EF Core compiled models call. The class name must differ from these names and
from the private helper `EnsureReadable`. Mappings that use the underlying type also reserve `GetUnderlying` and
`FromUnderlying`. The string formatting mapping reserves `FormatInvariant` and `ParseInvariant`.

The generator supplies the parameterless constructor. Omit the parentheses after the class name to avoid declaring
a primary constructor.

The generator picks the first mapping that applies:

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
If the type rejects zero, storing `0.5` as `int` throws.

Stored text that is not a valid value throws `FormatException` from `Parse`.

`ToStore` passes each result to `FromStore`, and throws `InvalidOperationException` if it cannot be read back. An
uninitialized value often cannot, so use a nullable property for a missing value. Up to version 0.27.0, `ToStore` stored
such a value as empty text or zero. Before you rebuild a converter with a later version,
[look for those rows](https://github.com/axiotypic/axiotypic-dotnet/blob/main/values/src/Axiotypic.Values.EntityFrameworkCore/README.md#find-empty-text-that-is-already-stored).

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
| `AXVG0008` | Error    | An unsigned wrapper with a generated unary minus declares `INegatableValue<TSelf>`. |
| `AXVG0009` | Warning  | A value type declares `Equals(TSelf)`, implements `IEquatable<TSelf>.Equals` explicitly or overrides `Equals(object)`, but does not override `GetHashCode()`. See [Custom equality](#custom-equality). |
| `AXVG0010` | Error    | A value type wraps `DateTime`, `DateTimeOffset`, `TimeOnly` or a type parameter that allows one of these or `DateOnly`, and the generator would write or read its text. The message names the members to declare. See [Dates and times](#dates-and-times). |

### Customization hooks

- Implement `IsValidValue(T)` publicly or implement `IValue<TSelf, T>.IsValidValue` explicitly. Generated code uses
  the interface implementation even when the struct has another overload.
- Define a static `GetString(string)` or `GetString(ReadOnlySpan<char>)` method returning `string` on the struct to
  route formatted strings through interning or pooling.
- Define `Equals(TSelf)`, `CompareTo(TSelf)`, `GetHashCode()`, `TryFormat`, `ToString`, `Parse` or `TryParse` on the
  struct to opt out of generating that member. The generator matches by signature, not just name, and an alias, a
  qualified name or a nullable annotation makes no difference. An `Equals(object)` override is kept too.
- The generator also keeps a `Parse`, `TryParse` or `TryFormat` that you declare without a provider, such as
  `Parse(ReadOnlySpan<char>)` or `Parse(ReadOnlySpan<char>, bool strict = true)`. If you declare the overload that takes
  a provider, the generator leaves out the matching one without a provider and the matching `Invariant` one. Declare
  those too if callers need them.
- To add a rule such as trimming to your own `TryParse`, call `ValueParser.TryParseUnderlying<TSelf, T>` with the changed
  text. Do not call `ValueParser.TryParse<TSelf>`, which calls your method again. For a wrapper around `DateOnly`, call
  `DateOnly.TryParseExact` instead. See [Dates and times](#dates-and-times).
- Implement `IEquatable<TSelf>.Equals` or `IComparable<TSelf>.CompareTo` explicitly and the generator emits a public
  member that calls it, so the operators use your implementation. If you change equality, override `GetHashCode()`
  too. See [Custom equality](#custom-equality).
- Explicit implementations for other types, such as `IEquatable<object>.Equals` and `IParsable<int>.Parse`, leave
  the wrapper's own members in place.
- Generated convenience overloads also call explicit implementations of `IFormattable.ToString`,
  `ISpanFormattable.TryFormat` and `ISpanParsable<TSelf>.TryParse`.

### Custom equality

Equal values must have equal hash codes. Otherwise `HashSet<T>` and `Dictionary<TKey, TValue>` can fail to find a value
that they hold. The generated `GetHashCode()` hashes the whole underlying value, so it may not match an `Equals` that
you write. `AXVG0009` asks you to override it. A `new` method that hides it is not enough, because collections never
call that method. Hash only what `Equals` compares:

```csharp
[EquatableValue(MaxSerializedCharLength = 11)]
public readonly partial struct Modulo : IEquatableValue<Modulo, int>
{
    public static bool IsValidValue(int value) => true;

    public bool Equals(Modulo other) => _value % 10 == other._value % 10;

    public override int GetHashCode() => _value % 10;
}
```

The generator does not work out what your `Equals` compares, so it also warns when the generated hash code would be
right. To keep that hash code, write it yourself: `public override int GetHashCode() => _value.GetHashCode();`. If the
underlying type is a reference type, use `_value?.GetHashCode() ?? 0`.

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
