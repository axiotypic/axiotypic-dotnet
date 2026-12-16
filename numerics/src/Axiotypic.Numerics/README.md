# Numerical reductions and JSON

`Sequence` accepts `IEnumerable<T>` inputs, `SpanPrimitives` accepts spans and `SeriesPrimitives`
accepts series.

`SpanPrimitives` holds only what the BCL does not provide: the statistics below, checked sums and
element-wise equality by operator. It writes to a caller's span or returns a scalar, and never
allocates a result. For element-wise maths over spans, call `TensorPrimitives` directly.

`SeriesPrimitives` adds the series forms of those statistics, and element-wise operations that
allocate a new series for the result, carry the name across and drop categories and value labels.
`Sum`, `Max` and `Min` are there so that `series.Sum()` does not bind to LINQ. To write into an
existing buffer or to work in place, call `TensorPrimitives` with `AsSpan()` and `AsReadOnlySpan()`.
Choose the result type explicitly when the input's type cannot represent the calculation, such as
`Sequence.Variance<int, double>(values)`. Numeric conversions use `CreateChecked`; arithmetic and
rounding otherwise follow the selected numeric type. An integer result truncates fractional division.

## Mode and variance

Mode requires at least one value. If any value is missing, the mode is missing too: the result is NaN,
or NA for a result type that has it, so the mode of 1, 2, 2 and NaN is NaN. A missing value is one that
the element type reports as `IsNaN`, which covers floating NaN and the NA of `NaInt<T>` and `NaFloat<T>`.
`NaValue<T>` is not a numeric type, so it has no mode here. Other values are compared with
`EqualityComparer<T>.Default`. For tied final frequencies, the first value to reach that frequency wins.
The result is converted only after the mode is chosen. The input is read at most once, stopping at the
first missing value, and the count map uses memory proportional to its distinct values.

Sample variance requires two values and divides squared deviations by `n - 1`; population variance
requires one and divides by `n`. A supplied mean is used as the centre. Available spans are reused;
other input sequences are materialized once for the two passes. IEEE NaN and infinity follow
the arithmetic of the selected result type; no observations are silently omitted.

An integer or `decimal` result cannot hold NaN or NA. Mode, mean, median, variance, harmonic mean and
checked sum then throw `OverflowException` with a message that says the input contains a missing value.
A number outside the result type's range throws the same exception with its own overflow message. If an
input has both faults, the message names the one reached first.
Choose a result type such as `double` or `NaInt<T>` to get a missing result instead.

## Floating-point summation

All four `SummationCompensation` values are supported for spans and input sequences:

| Method | Evaluation |
| --- | --- |
| `None` | Existing vectorized span sum, or left-to-right streaming sum |
| `Pairwise` | Adjacent equal-sized blocks merge into a binary tree; remaining blocks combine largest first |
| `KahanBabushka` | A running sum with Kahan's subtraction correction |
| `KahanBabushkaNeumaier` | A running sum and Neumaier's correction for larger addends |

Compensated sums use the same order for span and sequence inputs. The streaming pairwise method retains at most
64 partial sums; it does not retain the sequence. Empty inputs return zero. NaN propagates; one signed
infinity remains that infinity, and opposite infinities produce NaN. IEEE overflow remains infinity;
compensation does not provide arbitrary precision. An unknown method is rejected even for empty input.

Quantiles use positions `(i / n) * (length + 1) - 1` in the sorted sample and clamp outside positions
to the endpoints. They do not extrapolate. A singleton repeats its value at each cut point.

## Series storage

A series holds one of the 38 element types that `SeriesDataType` tags. The `IEquatable<T>` constraint
cannot name them, so generic code checks `Series<T>.IsSupported`. Every creation path throws
`ArgumentException` for any other type before it allocates or copies.

A series is a view of its storage. An array or `Memory<T>` passed to a constructor, `Create` or an
implicit conversion is wrapped, not copied, and `AsReadOnly`, `Slice` and the `With` methods share
storage too. A span, a collection expression, a length or a scalar gives a series its own array, and so
does the JSON reader. `ToSeries`, `ToArray` and a slice taken with `copy: true` copy. A write through the
storage skips the category check that the indexer makes. A `ReadOnlySeries<T>` cannot write, but it sees
writes made elsewhere, so copy it for a snapshot.

Equality compares the name and the elements. The hash uses only the element type and the length, so a
series used as a key stays findable after its name or elements change.

## Value-label JSON

The type-erased mutable and read-only value-label converters read the embedded `d` data-type tag,
`l` length and `v` label-to-value object. The tag and length precede values. Empty collections may omit
`v`. Each metadata property may occur only once. All registered series element types, including their
NA forms, are supported through reflected and source-generated options. Read-only deserialization
produces a snapshot.

Every reader rejects a number outside the declared type's range with `JsonException`. For a
whole-number type it also rejects a number with a fractional part. A whole number written as `1.0` or
`1e3` is accepted and is read from its digits, so none is rounded away. A floating-point type takes
the nearest value it can hold, which must be finite: `1e39` is out of range for `float32`, and an
infinity is written as the string `"Infinity"`.
The series writer throws `JsonException` for a null in a `string` series, where `NaValue<string>` is
the type for missing text, and for a lone surrogate in a `char` series, which JSON cannot carry.

A data point writes a coordinate that is NaN or infinite as `"NaN"`, `"Infinity"` or `"-Infinity"`,
and reads exactly those three back, when the serializer options allow named floating-point literals.
Under strict number handling both directions fail with `JsonException`. The coordinate type is asked
what it holds, so a point of `NaFloat<T>` behaves like one of `T` and writes NA as `"NaN"`.

A series can hold `Int128`, `UInt128` and their `NaInt<T>` forms, but JSON does not carry them:
writing one throws `NotSupportedException`, and a payload naming one of their tags fails with
`JsonException`.

Lengths are bounded by 1,048,576 and must match the values present. Labels and values are each unique.
Unknown tags, missing metadata, duplicate names or values, nested values and invalid counts fail with
`JsonException`.
