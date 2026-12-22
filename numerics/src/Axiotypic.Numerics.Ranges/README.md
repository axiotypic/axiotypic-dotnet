# Axiotypic.Numerics.Ranges

`Range<T>` includes both numeric endpoints. `UnboundedRange<T>` accepts comparable value types
and lets you omit either endpoint with `null`.

```csharp
using Axiotypic.Numerics;

var pages = new Range<int>(3, 5);
Console.WriteLine(pages.Includes(5)); // True
Console.WriteLine(pages.Difference); // 2

var since = new UnboundedRange<DateOnly>(new DateOnly(2026, 1, 1), null);
Console.WriteLine(since.Includes(new DateOnly(2026, 2, 1))); // True
```

`default(Range<int>)` is empty. `new Range<int>(0, 0)` contains zero.
`default(UnboundedRange<int>)` has no bounds.

System.Text.Json writes a range of 8 to 64-bit integers as a string such as `"3:5"`, and an empty
range as `""`. Add a converter for any other element type. Without one, serialization throws
`NotSupportedException`.

```csharp
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

var options = new JsonSerializerOptions { Converters = { JsonStringRangeConverter<double>.Default } };
Console.WriteLine(JsonSerializer.Serialize(new Range<double>(0.5, 2), options)); // "0.5:2"
```

`Difference` uses checked subtraction. For a wide integer interval, widen the endpoints
before subtracting, for example `(long)pages.End - pages.Start`.
