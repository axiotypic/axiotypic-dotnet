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

`Difference` uses checked subtraction. For a wide integer interval, widen the endpoints
before subtracting, for example `(long)pages.End - pages.Start`.
