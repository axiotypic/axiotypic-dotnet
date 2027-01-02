#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.DataFrames/Axiotypic.DataFrames.csproj
#:project ../../src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
#:property IsPackable=false
#:property PublishAot=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Three tasks for exploring an unfamiliar file, with the calls that exist today. Run.fsx is the same in F#.
// Both compare what they print with expected.txt, which we worked out by hand up to the draws at its end.

using System.Globalization;
using System.Text.RegularExpressions;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var output = new List<string>();
void Show(string line) => output.Add(line);

// Line 1 of the file holds the names, so the first record is on line 2.
SurveyRow[] records = [new(2, "A-01", "A"), new(3, "A-02", "A"), new(4, "B-03", "A"), new(5, "C_04", "C"), new(6, null, "B")];
double[] weights = [1, 3, 2, 0, 4];
var id = Col.Named<string>("id");
var declared = Col.Named<string>("declared");
var code = Col.Named<NaValue<string>>("code");
var declaredLevels = ReadOnlyCategorySet.Create(["A", "B", "C"]);
var labels = new ReadOnlyValueLabelCollection<string>([new("A", "Ash"), new("B", "Birch"), new("C", "Cedar")]);
ReadOnlyDataFrame survey =
[
    ReadOnlySeries.Create([.. records.Select(record => record.Line)], "line"),
    ReadOnlySeries.Create([.. records.Select(record => record.Id!)], "id"),
    ReadOnlySeries.Create([.. records.Select(record => record.Declared)], "declared", declaredLevels, labels),
];

Show("== Extract a site code");
var pattern = new Regex(@"^([A-Z])-[0-9]{2}\z", RegexOptions.CultureInvariant);
var problem = Col.Named<NaValue<string>>("problem");
var coded = survey
    .WithColumn(id.Map("code", text => text is not null && pattern.Match(text) is { Success: true } match
        ? match.Groups[1].Value : NaValue<string>.Na))
    .WithColumn(id.Map("problem", text => text is null ? "missing" : pattern.IsMatch(text) ? NaValue<string>.Na : "malformed"));
var differs = Col.MatchesNullable(code, declared, (c, d) => c.HasValue ? c.Value != d : null, UnknownRowHandling.Discard);
var mismatch = coded.SelectRows(differs);
Show($"code: {List(coded.Column(code))}");
Show($"problem: {List(coded.Column(problem))}");
foreach (var reason in (string[])["malformed", "missing"])
{
    Show($"{reason} rows: {Positions(coded.SelectRows(problem.Matches(value => value.HasValue && value.Value == reason)))}");
}

var answers = Col.Map(code, declared, "disagreement", (c, d) => !c.HasValue ? "unknown" : c.Value != d ? "yes" : "no");
Show($"disagreement: {List(coded.WithColumn(answers).Column<string>("disagreement"))}");
Show($"rows that disagree: {Positions(mismatch)}");
var row = mismatch.Indices[0];
Show($"code at that row: {coded.Column(code)[row]}, declared {coded.Column(declared)[row]}");
foreach (var (name, series) in new[] { ("declared site", survey.Column(declared)),
    ("declared site after Map", survey.WithColumn(declared.Map(text => text)).Column(declared)) })
{
    Show($"{name}: categorical {series.IsCategorical}, labels {(series.HasValueLabels ? series.ValueLabels.Count : 0)}");
}

Show($"\"A-01\" with a line break after it: {(pattern.IsMatch("A-01\n") ? "accepted" : "malformed")}");

Show("== Count the codes");
var levels = ReadOnlyCategorySet.CreateOrdered<NaValue<string>>("A", "B", "C");
var table = CountLevels(coded.Column(code));
Show($"levels: {List(table.Column<NaValue<string>>("code"))}");
Show($"counts of the levels: {List(table.Column<int>("count"))}");
Show($"share of valid rows: {Shares(table)}");
var reasons = coded.FilterRows(problem.IsPresent()).GroupByColumns(problem).Summarize(Rows.Count());
Show($"excluded: {string.Join(", ", reasons.Column<int>("count").Zip(reasons.Column(problem), (count, reason) => $"{count} {reason}"))}");
Show($"observed groups: {Counts(CountObserved(coded))}");
Show($"distinct observed codes: {Distinct(coded)}");
Show($"distinct observed codes, from Profile: {coded.SelectColumns(code).Profile()[0].DistinctCount}");
Show($"levels with no rows: {List(table.FilterRows(Col.Named<int>("count").Matches(n => n == 0)).Column<NaValue<string>>("code"))}");

// Equal counts keep the order of the table that is sorted. The two tables start in different orders.
var tie = Codes("B", "A", "A", "B");
var most = Col.Named<int>("count").Descending(MissingPlacement.Last);
Show($"tie, by level: {Counts(CountLevels(tie.Column(code)).SortRows(most))}");
Show($"tie, by first row: {Counts(CountObserved(tie).SortRows(most))}");
var none = Codes(NaValue<string>.Na, NaValue<string>.Na);
Show($"no valid codes, by level: {Counts(CountLevels(none.Column(code)))}");
Show($"no valid codes, share: {Shares(CountLevels(none.Column(code)))}");
Show($"no valid codes, observed groups: {CountObserved(none).RowCount}");
Show($"no valid codes, distinct: {Distinct(none)}");

// A code that is not a declared level.
var unknown = Codes("A", "D", "A");
Show($"unknown code D, by level: {Outcome(() => CountLevels(unknown.Column(code)))}");
Show($"unknown code D, observed groups: {Counts(CountObserved(unknown))}");

Show("== Sample the rows");
var line = Col.Named<int>("line");
var repeats = RowSelection.Create(survey.RowCount, [2, 0, 2]);
Show($"positions 2, 0, 2: lines {List(survey.TakeRows(repeats).Column(line))}");
Show($"records: {List(repeats.Apply(records).Select(record => record.Id))}");
Show($"weights: {List(repeats.Apply(weights))}");
var drawn = WithReplacement(survey.RowCount, 8, new Pcg64Dxsm(1660));
Show($"with replacement, repeated: {drawn.Indices.SequenceEqual(WithReplacement(survey.RowCount, 8, new Pcg64Dxsm(1660)).Indices)}");
var three = WithoutReplacement(survey.RowCount, 3, new Pcg64Dxsm(1660));
Show($"without replacement, distinct: {three.Indices.Distinct().Count() == 3}");
Show($"without replacement, repeated: {three.Indices.SequenceEqual(WithoutReplacement(survey.RowCount, 3, new Pcg64Dxsm(1660)).Indices)}");
Show($"all rows, each once: {WithoutReplacement(survey.RowCount, 5, new Pcg64Dxsm(1660)).Indices.Order().SequenceEqual([0, 1, 2, 3, 4])}");
var empty = survey.TakeRows(WithoutReplacement(survey.RowCount, 0, new Pcg64Dxsm(1660)));
Show($"empty sample: {empty.RowCount} rows, columns {empty.Count}");
Show($"six rows of five without replacement: {Outcome(() => WithoutReplacement(survey.RowCount, 6, new Pcg64Dxsm(1660)))}");
Show($"three rows of an empty frame with replacement: {Outcome(() => WithReplacement(0, 3, new Pcg64Dxsm(1660)))}");

Show("== Sample with weights");
const int Draws = 20_000;
var weighted = Weighted(weights, Draws, new Pcg64Dxsm(1660));
var byRow = new int[weights.Length];
foreach (var position in weighted.Indices)
{
    byRow[position]++;
}

Show($"rows drawn: {weighted.Count} of {Draws}");
Show($"the row of zero weight: {byRow[3]}");
Show($"largest gap from the expected share: {Gap(byRow)}");
Show($"negative weight: {Outcome(() => Weighted([1, -1], 1, new Pcg64Dxsm(1660)))}");
Show($"all weights zero: {Outcome(() => Weighted([0, 0], 1, new Pcg64Dxsm(1660)))}");
Show($"NaN weight: {Outcome(() => Weighted([1, double.NaN], 1, new Pcg64Dxsm(1660)))}");
Show($"no rows: {Weighted(weights, 0, new Pcg64Dxsm(1660)).Count}, {WeightedWithoutReplacement(weights, 0, new Pcg64Dxsm(1660)).Count}");
Show($"no rows with all weights zero: {Outcome(() => Weighted([0, 0], 0, new Pcg64Dxsm(1660)))}, {Outcome(() => WeightedWithoutReplacement([0, 0], 0, new Pcg64Dxsm(1660)))}");
Show($"a sample of -1 rows: {Outcome(() => WithReplacement(5, -1, new Pcg64Dxsm(1660)))}, {Outcome(() => WithoutReplacement(5, -1, new Pcg64Dxsm(1660)))}, "
    + $"{Outcome(() => Weighted(weights, -1, new Pcg64Dxsm(1660)))}, {Outcome(() => WeightedWithoutReplacement(weights, -1, new Pcg64Dxsm(1660)))}");
var distinct = WeightedWithoutReplacement(weights, 4, new Pcg64Dxsm(1660));
Show($"without replacement, distinct: {distinct.Indices.Distinct().Count() == 4}");
Show($"without replacement, the row of zero weight: {(distinct.Indices.Contains(3) ? "drawn" : "absent")}");
Show($"without replacement, more rows than positive weights: {Outcome(() => WeightedWithoutReplacement(weights, 5, new Pcg64Dxsm(1660)))}");

// The first row that this method takes must follow the weights exactly as one weighted draw does.
var firsts = new int[weights.Length];
var random = new Pcg64Dxsm(1660);
for (int i = 0; i < Draws; i++)
{
    firsts[WeightedWithoutReplacement(weights, 1, random).Indices[0]]++;
}

Show($"without replacement, largest gap of the first row: {Gap(firsts)}");

// The smallest numbers must give the same rows as the same weights at an ordinary scale.
var tiny = weights.Select(weight => weight * 1e-310).ToArray();
Show($"weights times 1e-310, same rows: {Same(Weighted)}, {Same(WeightedWithoutReplacement)}");
bool Same(Func<double[], int, IRandomSource, RowSelection> sample) => Enumerable.Range(0, 200).All(seed =>
    sample(tiny, 3, new Pcg64Dxsm(seed)).Indices.SequenceEqual(sample(weights, 3, new Pcg64Dxsm(seed)).Indices));
Show($"a random word of zero: row {WeightedWithoutReplacement([double.Epsilon, 1], 1, new ZeroThenHalf()).Indices[0]} wins");
Show("== Draws with seed 1660, recorded and not worked out by hand");
Show($"with replacement: {List(drawn.Indices)}");
Show($"without replacement: {List(three.Indices)}");
Show($"weighted counts: {List(byRow)}");
Show($"weighted without replacement: {List(distinct.Indices)}");
var expected = File.ReadAllLines(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "expected.txt"));
output.ForEach(Console.WriteLine);
if (!output.SequenceEqual(expected))
{
    int first = output.Zip(expected).TakeWhile(pair => pair.First == pair.Second).Count();
    Console.Error.WriteLine($"Different from expected.txt at line {first + 1}:");
    Console.Error.WriteLine($"  expected: {expected.ElementAtOrDefault(first) ?? "no more lines"}");
    Console.Error.WriteLine($"  found: {output.ElementAtOrDefault(first) ?? "no more lines"}");

    return 1;
}

return 0;

// A row for each declared level, with the count and the share of the rows that have a code.
ReadOnlyDataFrame CountLevels(IReadOnlySeries<NaValue<string>> codes)
{
    var counts = ReadOnlySeries.Create([.. codes], "code", levels).CategoryCounts();
    double valid = counts.Sum();
    return
    [
        ReadOnlySeries.Create([.. levels], "code", levels),
        ReadOnlySeries.Create(counts, "count"),
        ReadOnlySeries.Create([.. counts.Select(count => count / valid)], "share"),
    ];
}

// A row for each code that occurs, in the order of the first row that has it.
ReadOnlyDataFrame CountObserved(ReadOnlyDataFrame frame) =>
    frame.FilterRows(code.IsPresent()).GroupByColumns(code).Summarize(Rows.Count());

// CountDistinct summarizes groups, so one constant column puts every row in the same group.
NaInt<int> Distinct(ReadOnlyDataFrame frame) => frame
    .WithColumn(code.Map("all", _ => true))
    .GroupByColumns(Col.Named<bool>("all"))
    .Summarize(code.CountDistinct(MissingValueHandling.Omit))
    .Column<NaInt<int>>("code_distinct")[0];

static ReadOnlyDataFrame Codes(params NaValue<string>[] codes) => [ReadOnlySeries.Create(codes, "code")];

static RowSelection WithReplacement(int rows, int count, IRandomSource random)
{
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    var positions = new int[count];
    for (int i = 0; i < count; i++)
    {
        positions[i] = random.NextInt32(rows);
    }

    return RowSelection.Create(rows, positions);
}

static RowSelection WithoutReplacement(int rows, int count, IRandomSource random)
{
    ArgumentOutOfRangeException.ThrowIfNegative(count);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(count, rows);
    int[] positions = [.. Enumerable.Range(0, rows)];
    random.Shuffle<int>(positions);
    return RowSelection.Create(rows, positions.AsSpan(0, count));
}

// With replacement. The multinomial distribution checks the weights and says how often to repeat each row.
static RowSelection Weighted(double[] weights, int count, IRandomSource random)
{
    var repeats = MultinomialDistribution.FromWeights(count, weights).Sample(random);
    return RowSelection.Create(weights.Length, [.. repeats.SelectMany((times, row) => Enumerable.Repeat(row, times))]);
}

// Efraimidis and Spirakis (2006), https://doi.org/10.1016/j.ipl.2005.11.003. The largest values of log(u) / weight win.
// That division overflows for tiny weights, so compare log(-log(u)) - log(weight) instead. The smallest values win.
// Here -log(u) comes from the exponential distribution, which never gives zero. A zero would win whatever its weight.
static RowSelection WeightedWithoutReplacement(double[] weights, int count, IRandomSource random)
{
    if (weights.Any(weight => !double.IsFinite(weight) || weight < 0))
    {
        throw new ArgumentOutOfRangeException(nameof(weights));
    }

    ArgumentOutOfRangeException.ThrowIfNegative(count);
    int positive = weights.Count(weight => weight > 0);
    // An empty sample needs a positive weight too, as in the multinomial distribution.
    ArgumentOutOfRangeException.ThrowIfZero(positive, nameof(weights));
    ArgumentOutOfRangeException.ThrowIfGreaterThan(count, positive);
    var exponential = new ExponentialDistribution(1);
    var keys = weights.Select(weight => Math.Log(exponential.Sample(random)) - Math.Log(weight)).ToArray();
    return RowSelection.Create(weights.Length, [.. Enumerable.Range(0, weights.Length).Where(row => weights[row] > 0)
        .OrderBy(row => keys[row]).Take(count)]);
}

string Positions(RowSelection selection) =>
    string.Join(", ", selection.Indices.Select(position => $"{position} (source line {records[position].Line})"));

static string Counts(ReadOnlyDataFrame table) =>
    string.Join(", ", table.Column<NaValue<string>>("code").Zip(table.Column<int>("count"), (level, count) => $"{level} {count}"));

static string Shares(ReadOnlyDataFrame table) =>
    string.Join(", ", table.Column<double>("share").Select(share => share.ToString("0.0000", CultureInfo.InvariantCulture)));

static string List<T>(IEnumerable<T> values) => string.Join(", ", values);

// Four standard errors of the largest share are 0.014. Equal shares would differ by 0.2, so they fail.
string Gap(int[] counts)
{
    var gap = counts.Select((count, i) => Math.Abs((count / (double)Draws) - (weights[i] / weights.Sum()))).Max();
    return gap < 0.02 ? "below 0.02" : gap.ToString(CultureInfo.InvariantCulture);
}

static string Outcome(Action action)
{
    try
    {
        action();
        return "accepted";
    }
    catch (ArgumentException)
    {
        return "rejected";
    }
}

/// <summary>The rarest draw, a word of zero, followed by words that give one half.</summary>
internal sealed class ZeroThenHalf : RandomSource
{
    private bool _started;

    public override ulong NextUInt64()
    {
        ulong word = _started ? 1UL << 63 : 0;
        _started = true;
        return word;
    }
}

internal sealed record SurveyRow(int Line, string? Id, string Declared);
