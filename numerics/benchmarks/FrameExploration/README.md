# Explore an unfamiliar file

Three tasks come up when an analyst opens a survey file for the first time. We tried each one with the calls that exist
today, in C# and F#.

| Task | Recommendation | Why |
| --- | --- | --- |
| Extract a code from text | A worked example | `Map` and a .NET pattern do it in a few lines. No API could choose the pattern or the reasons. |
| Build a frequency table | [A separate API proposal](#proposal-for-a-frequency-table) | Each caller must write about ten lines, and the shortest attempt leaves out unused levels without a warning. |
| Sample rows | A worked example | The random source, `MultinomialDistribution` and `TakeRows` cover all but weighted sampling without replacement. |

The survey has five records. Line 1 of the file holds the names, so position 0 in the frame is line 2 of the file.

| Position | Line | `id` | `declared` | Weight |
| ---: | ---: | --- | --- | ---: |
| 0 | 2 | A-01 | A | 1 |
| 1 | 3 | A-02 | A | 3 |
| 2 | 4 | B-03 | A | 2 |
| 3 | 5 | C_04 | C | 0 |
| 4 | 6 | missing | B | 4 |

[Run.cs](Run.cs) and [Run.fsx](Run.fsx) hold the full examples and checks. The parts below come from them.

## Extract a site code

```csharp
var pattern = new Regex(@"^([A-Z])-[0-9]{2}\z", RegexOptions.CultureInvariant);
var coded = survey
    .WithColumn(id.Map("code", text => text is not null && pattern.Match(text) is { Success: true } match
        ? match.Groups[1].Value : NaValue<string>.Na))
    .WithColumn(id.Map("problem", text => text is null ? "missing" : pattern.IsMatch(text) ? NaValue<string>.Na : "malformed"));
var differs = Col.MatchesNullable(code, declared, (c, d) => c.HasValue ? c.Value != d : null, UnknownRowHandling.Discard);
var mismatch = coded.SelectRows(differs); // position 2
```

```fsharp
let coded =
    survey
    |> Frame.withColumn (id.Map("code", extract))
    |> Frame.withColumn (id.Map("problem", explain))
let differs =
    Col.MatchesNullable(
        code,
        declared,
        (fun c d -> if c.HasValue then Nullable(c.Value <> d) else Nullable()),
        UnknownRowHandling.Discard
    )
let mismatch = coded |> Frame.selectRows differs // position 2
```

- **Result.** The codes are A, A, B, missing and missing. Position 3 is malformed and position 4 is missing. Position 2
  disagrees with its declared site, and its code stays B.
- **What callers write.** The pattern, the test for null and the second column with the reason. Without that column, the
  two problem rows look the same.
- **The end of the pattern.** Use `\z` rather than `$`, which also accepts a line break after the last digit.
- **What is lost.** `Map` drops the categories and labels of its input, as its documentation says. The declared site had
  three levels and three labels before `Map` and none after. The new code needs its own levels.

## Count the codes

```csharp
var levels = ReadOnlyCategorySet.CreateOrdered<NaValue<string>>("A", "B", "C");
var counts = ReadOnlySeries.Create([.. coded.Column(code)], "code", levels).CategoryCounts(); // 2, 1, 0
double valid = counts.Sum();                                                                 // 3, so A has 2/3
var observed = coded.FilterRows(code.IsPresent()).GroupByColumns(code).Summarize(Rows.Count()); // A 2, B 1
```

```fsharp
let levels = ReadOnlyCategorySet.CreateOrdered(ReadOnlySpan [| some "A"; some "B"; some "C" |])
let counts = ReadOnlySeries.Create(Seq.toArray (coded.Column code), "code", levels).CategoryCounts() // 2, 1, 0
let observed =
    coded
    |> Frame.filterRows (code.IsPresent())
    |> Frame.groupByColumns [ code ]
    |> Frame.summarize [ Rows.Count() ] // A 2, B 1
```

| | `CategoryCounts` | Grouped counts |
| --- | --- | --- |
| Unused level C | A count of 0 | **Absent** |
| Needs declared levels | Yes | No |
| Codes A, D, A, where D is not a level | **Throws**, and names D | A 2, D 1 |
| Missing values | Not counted, unless an unordered set lists the missing value | A group of their own, unless you filter them first |
| Order | The order of the levels | The first row that has each code |
| Codes B, A, A, B, sorted by count | A, B, C | B, A |
| No valid codes | 0, 0, 0 | No rows |

- **Denominator.** The shares here divide by the three rows with a valid code. Report the one malformed and one missing
  row beside the table. With no valid codes, every share is NaN.
- **Ties.** `SortRows` keeps tied rows in their earlier order, so the two approaches show ties in different orders.
- **Distinct codes.** `CountDistinct(MissingValueHandling.Omit)` gives 2, which confirms that one of the three levels is
  unused. It summarizes groups, so a count for the whole frame needs a constant column to group by. `Profile()` gives
  the same 2 without one. With no valid codes, `CountDistinct` gives a missing result.

### Proposal for a frequency table

The smallest example that no single call covers uses the codes A, A, B, missing, missing and the levels A, B and C. An
analyst wants one table with a row for each level, the unused one included, and the number of rows left out.

A later task passes if one call, in C# and in F#, gives:

- the levels A, B and C in that order, with counts of 2, 1 and 0
- shares of 2/3, 1/3 and 0, with the denominator of 3 stated
- 2 missing rows, reported apart from the levels
- counts of 0 and missing shares when every code is missing
- the codes in order of first appearance when the column has no levels
- for the codes A, D, A, an error that names D, or a separate count of codes that are not levels

It fails if C is absent, D disappears without a word, or a missing row enters the denominator.

## Sample the rows

```csharp
int[] positions = [.. Enumerable.Range(0, survey.RowCount)];
new Pcg64Dxsm(1660).Shuffle<int>(positions);
var three = RowSelection.Create(survey.RowCount, positions.AsSpan(0, 3)); // without replacement
var sample = survey.TakeRows(three);
var sampleWeights = three.Apply(weights); // the same rows
```

```fsharp
let positions = Array.init survey.RowCount (fun i -> i)
Pcg64Dxsm(1660).Shuffle(Span positions)
let three = RowSelection.Create(survey.RowCount, Array.truncate 3 positions) // without replacement
let sample = survey |> Frame.takeRows three
let sampleWeights = three.Apply weights // the same rows
```

For a sample with replacement, call `NextInt32(survey.RowCount)` once for each row.

- **Rows stay aligned.** Positions 2, 0, 2 give lines 4, 2, 4 of the file, the records B-03, A-01, B-03 and the weights
  2, 1, 2.
- **Draws repeat.** The same seed gives the same positions again, and the same positions in C# and F#.
- **Edge cases.** An empty sample keeps all three columns. `NextInt32` rejects an empty frame. A request for more rows
  than exist, or for fewer than zero, needs the caller's own check. F# needs both most, because `Array.truncate` returns
  fewer rows without an error.

### Weighted sampling

| Need | Existing tool | Zero weight | Negative, NaN or all-zero weights |
| --- | --- | --- | --- |
| With replacement | `MultinomialDistribution.FromWeights(count, weights).Sample(random)` | Never drawn | Rejected |
| Without replacement | None | The caller excludes it | The caller rejects them |

The multinomial draw says how often to take each row. Repeat each position that many times and pass the result to
`RowSelection.Create`. The rows come out in file order, so shuffle the positions if order matters.

For sampling without replacement, both examples include about ten lines that follow
[Efraimidis and Spirakis](https://doi.org/10.1016/j.ipl.2005.11.003). The usual rule, the largest `log(u) / weight`,
overflows for tiny weights and then favors the first row. The examples compare logarithms instead, so weights of 1e-310
give the same rows as weights of 1. They draw from `ExponentialDistribution`, which never returns zero. With
`NextDouble`, a rare draw of zero would let a row win whatever its weight. The method picks each next row with a
probability in proportion to its weight among the rows that are left. The chance that a row is in the final sample is
then not in proportion to its weight. Survey methods often need that, and they use other algorithms. We therefore do not
propose an API until someone needs a particular one. Its first check should be that weights 1, 3, 2, 0, 4 never select
position 3, and that asking for five rows fails.

In 20,000 draws with a fixed seed, each row's share was within 0.02 of its weight. This held for the multinomial draw
and for the first row that the other method picks.

## Run it again

Run these from the root of the repository:

```shell
dotnet run --file numerics/benchmarks/FrameExploration/Run.cs
dotnet fsi numerics/benchmarks/FrameExploration/Run.fsx
```

Each prints its results and fails if they differ from [expected.txt](expected.txt). We worked out that file by hand,
apart from the recorded draws at its end. We used .NET 11.0.1 and SDK 11.0.101 on Linux x64.
