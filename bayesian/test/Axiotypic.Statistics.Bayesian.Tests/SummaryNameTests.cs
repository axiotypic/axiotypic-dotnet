// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SummaryNameTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void GroupKeysNameTheirEffectsInKeyOrder()
    {
        // C comes first, and no row has D.
        var school = Series.Create(["B", "A", "C", "B"], name: "school",
            categories: new CategorySet<string>(["C", "A", "B", "D"], ordered: true));
        var spec = Gaussian(Series.Create([0.3, -0.4, 0.5, 0.7], name: "y")).On(Intercept + (Intercept | school));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        model.Observe("y", spec, beta, varying: [effects], standardDeviation: 1);
        model.Deterministic("double", 2 * effects.Effects[0]);
        var fit = model.Sample(new NutsOptions(3) { Chains = 1, Warmup = 20, Draws = 10 }, cancellationToken: Token);
        foreach (var draws in new ParameterDraws[] { fit, SavedPosteriorFiles.Reload(fit), fit.Reweight(_ => 0, cancellationToken: Token) })
        {
            Assert.Equal(["school.intercept.effect[C]", "school.intercept.effect[A]", "school.intercept.effect[B]",
                "school.intercept.effect[D]"], Names(draws["school.intercept.effect"]));
            Assert.Equal(["double[C]", "double[A]", "double[B]", "double[D]"], Names(draws["double"]));
            Assert.Equal(["beta[Intercept]"], Names(draws["beta"]));
            Assert.Equal(["school.intercept.scale"], Names(draws["school.intercept.scale"]));

            // The position still finds the element.
            Assert.Equal(draws["double"].Draws(2).Average(), draws["double"].Summary(2, 0.9, Token).Mean, 12);
        }
    }

    [Fact]
    public void ElementNamesReplacePositions()
    {
        string[] names = ["Leeds", "York"];
        var site = new Dimension("site", names);
        names[0] = "Hull";
        Assert.Equal(2, site.Length);
        Assert.Equal(["Leeds", "York"], site.ElementNames);
        Assert.False(site.ElementNames is string[]);
        Assert.Null(new Dimension("site", 2).ElementNames);
        Assert.Equal(["rate[Leeds]", "rate[York]"], NamesOf(site));
        Assert.Equal(["rate[0]", "rate[1]"], NamesOf(new Dimension("site", 2)));
        Assert.Equal(["rate[Leeds]"], NamesOf(new Dimension("site", ["Leeds"])));
    }

    [Fact]
    public void KeysHaveTheSameTextInEveryCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var current in new[]
            {
                CultureInfo.InvariantCulture,
                new CultureInfo("")
                {
                    NumberFormat = new NumberFormatInfo { NegativeSign = "minus ", NumberDecimalSeparator = "," },
                    DateTimeFormat = new DateTimeFormatInfo { ShortDatePattern = "dd.MM.yyyy" },
                },
            })
            {
                CultureInfo.CurrentCulture = current;
                Assert.Equal(["rate[-12]", "rate[3]"], NamesOf([-12, 3]));
                Assert.Equal(["rate[-12]", "rate[3]"], NamesOf([new NaInt<int>(-12), new NaInt<int>(3)]));
                Assert.Equal(["rate[-1.5]", "rate[2]"], NamesOf([-1.5, 2]));
                Assert.Equal(["rate[True]", "rate[False]"], NamesOf([true, false]));

                // These differ by less than a second.
                var time = new DateTime(2026, 12, 24, 9, 30, 0, DateTimeKind.Utc);
                string[] expected = ["rate[2026-12-24T09:30:00.0000000Z]", "rate[2026-12-24T09:30:00.0010000Z]"];
                Assert.Equal(expected, NamesOf([time, time.AddMilliseconds(1)]));
                Assert.Equal(expected, NamesOf<NaValue<DateTime>>([time, time.AddMilliseconds(1)]));
                var offset = new DateTimeOffset(2026, 12, 24, 9, 30, 0, TimeSpan.FromHours(1));
                Assert.Equal(["rate[2026-12-24T09:30:00.0000000+01:00]"], NamesOf([offset]));
                Assert.Equal(["rate[2026-12-24T09:30:00.0000000+01:00]"], NamesOf<NaValue<DateTimeOffset>>([offset]));

                Assert.Equal(["rate[1.25]", "rate[-2]"], NamesOf<NaValue<decimal>>([1.25m, -2m]));
                Assert.Equal(["rate[A]"], NamesOf<NaValue<string>>(["A"]));

                // With the month and the day swapped, each of these has the text of the other.
                var (november, december) = (new DateOnly(2026, 11, 12), new DateOnly(2026, 12, 11));
                Assert.Equal(["rate[2026-11-12]", "rate[2026-12-11]"], NamesOf([november, december]));
                Assert.Equal(["rate[2026-11-12]", "rate[2026-12-11]"], NamesOf<NaValue<DateOnly>>([november, december]));
                AssertLabelsFind<NaValue<DateOnly>>([november, december], "2026-11-12", "2026-12-11");
                AssertLabelsFind<NaValue<decimal>>([1.25m, -2m], "1.25", "-2");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        // The first lookup keeps the text, so each culture needs a new dimension.
        static void AssertLabelsFind<T>(T[] keys, params string[] labels) where T : notnull, IEquatable<T>
        {
            var model = new Model();
            model.Parameter("rate", new Normal(0, 1), Dimension.ForGroups(GroupIndex.Create(Series.Create(keys, name: "key"), keys)));
            var draws = model.SamplePrior(2, 1, Token);
            Assert.Equal([0, 1], labels.Select(label => draws.GetQuantity("rate", label).Element));
        }
    }

    [Fact]
    public void KeysWithTheSameTextKeepTheirPositions()
    {
        Assert.Equal(["rate[A]", "rate[B]"], NamesOf(new Room("A", 1), new Room("B", 1)));
        Assert.Equal(["rate[0]", "rate[1]", "rate[2]"], NamesOf(new Room("A", 1), new Room("B", 1), new Room("A", 2)));

        // Keys that share a text do not name the elements, so a prior has no order to compare.
        Room[] shared = [new("A", 1), new("B", 1), new("A", 2)];
        var model = new Model();
        var rate = model.Parameter("rate", new Normal(0, 1), Dimension.ForGroups(GroupIndex.Create(new Rooms(shared), shared)));
        model.Parameter("next", new Normal(rate, 1), new Dimension("site", ["B", "A", "C"]));

        // Series accepts a fixed list of types, so only a caller's own series can hold other keys.
        static string[] NamesOf(params Room[] rooms) =>
            SummaryNameTests.NamesOf(Dimension.ForGroups(GroupIndex.Create(new Rooms(rooms), rooms)));
    }

    [Fact]
    public void AnInvalidListOfNamesLeavesTheModelUnchanged()
    {
        var model = new Model();
        foreach (var names in new string[][] { [], [""], ["a", " "], ["a", null!], ["a", "b", "a"] })
        {
            var error = Assert.Throws<ArgumentException>(() => model.Parameter("rate", new Normal(0, 1), new Dimension("site", names)));
            Assert.Equal("elementNames", error.ParamName);
        }

        Assert.Throws<ArgumentNullException>("elementNames", () => new Dimension("site", null!));
        Assert.Throws<ArgumentException>("name", () => new Dimension(" ", ["a"]));

        // The name is still free, and names that differ only in case are different.
        model.Parameter("rate", new Normal(0, 1), new Dimension("site", ["a", "A"]));
        Assert.Equal(["rate[a]", "rate[A]"], Names(model.SamplePrior(2, 1, Token)["rate"]));
    }

    [Fact]
    public void ACalculationCannotReorderTheNamesOfItsParameters()
    {
        var model = new Model();
        var site = new Dimension("site", ["Leeds", "York"]);
        var swapped = new Dimension("site", ["York", "Leeds"]);
        var plain = model.Parameter("plain", new Normal(0, 1), new Dimension("site", 2));
        var rate = model.Parameter("rate", new Beta(2, 3), site);
        var spread = model.Parameter("spread", new HalfNormal(1), swapped);
        var effect = model.Parameter("effect", new Normal(0, 1),
            Dimension.ForGroups(GroupIndex.Create(Series.Create(["York", "Leeds"], name: "group"), ["York", "Leeds"])));
        AssertReordered(swapped, rate, 2 * rate, Functions.Log(1 - rate), plain / (1 + Functions.Exp(-rate)));
        AssertReordered(site, spread, effect, plain + effect);
        AssertReordered(site, rate - spread);
        AssertReordered(swapped, rate - spread);

        // Each step uses the last one twice, so a search that repeats work would never end.
        var shared = rate;
        for (var i = 0; i < 100; i++)
        {
            shared += shared;
        }

        AssertReordered(swapped, shared);

        // The failed names are still free.
        model.Deterministic("copy", Functions.Gather(rate, [1, 0]), swapped);
        model.Deterministic("same", 2 * rate, site);
        model.Deterministic("shared", shared, site);
        model.Deterministic("pair", rate - plain, new Dimension("pair", ["first", "second"]));
        model.Deterministic("overlap", 2 * rate, new Dimension("site", ["York", "Hull"]));
        model.Deterministic("total", Functions.Sum(rate) * plain, swapped);
        var draws = model.SamplePrior(5, 3, Token);
        Assert.Equal(["copy[York]", "copy[Leeds]"], Names(draws["copy"]));
        Assert.Equal(draws["rate"].Summary(0, 0.9, Token).Mean, draws["copy"].Summary(1, 0.9, Token).Mean, 12);
        Assert.NotEqual(draws["rate"].Summary(1, 0.9, Token).Mean, draws["copy"].Summary(1, 0.9, Token).Mean, 12);

        var batch = draws.BeginUpdate();
        Assert.Throws<ArgumentException>("dimension", () => batch.Deterministic("copy", 2 * batch.Fitted("rate"), swapped));

        void AssertReordered(Dimension names, params Expr[] values)
        {
            foreach (var value in values)
            {
                Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("copy", value, names));
            }
        }
    }

    [Fact]
    public void ManyElementsShareALongName()
    {
        // One copy of the name for each element would take 4 GB.
        const int Elements = 2_000;
        var name = new string('n', 1_000_000);
        var model = new Model();
        model.Parameter(name, new Normal(0, 1), new Dimension("site", Elements));
        var variable = model.SamplePrior(2, 1, Token)[name];
        var before = GC.GetAllocatedBytesForCurrentThread();
        var summaries = variable.Summaries(Token);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 40_000_000);
        Assert.Equal(Elements, summaries.Count);
        Assert.Equal(name + "[7]", summaries[7].Name);
    }

    [Fact]
    public void ASummaryComparesAndPrintsItsWholeName()
    {
        var model = new Model();
        model.Parameter("rate", new Normal(0, 1), new Dimension("site", ["Leeds", "York"]));
        var summary = model.SamplePrior(2, 1, Token)["rate"].Summary(1, 0.9, Token);
        var copy = new ElementSummary("rate[York]", summary.Mean, summary.StandardDeviation, summary.Lower, summary.Upper,
            summary.EffectiveSampleSize, summary.RHat)
        {
            IntervalLevel = summary.IntervalLevel,
            IntervalKind = summary.IntervalKind,
            QuantileMethod = summary.QuantileMethod,
            RankNormalizedRHat = summary.RankNormalizedRHat,
            BulkEffectiveSampleSize = summary.BulkEffectiveSampleSize,
            TailEffectiveSampleSize = summary.TailEffectiveSampleSize,
        };
        Assert.Equal(copy, summary);
        Assert.Equal(copy.GetHashCode(), summary.GetHashCode());
        Assert.NotEqual(copy with { Name = "rate[Leeds]" }, summary);

        // The record keeps the original labels and prints each statistic once.
        var values = typeof(ElementSummary).GetProperties()
            .Where(property => property.Name is not (nameof(ElementSummary.ClassicSplitRHat) or nameof(ElementSummary.MeanEffectiveSampleSize)))
            .Select(property => $"{property.Name} = {property.GetValue(summary)}").ToHashSet();
        var text = summary.ToString();
        Assert.StartsWith("ElementSummary { Name = rate[York], Mean = ", text, StringComparison.Ordinal);
        Assert.Equal(values, text["ElementSummary { ".Length..^" }".Length].Split(", ").ToHashSet());
        Assert.Equal("York", (summary with { Name = "York" }).Name);
        Assert.Equal(summary, summary with { });
    }

    private static string[] NamesOf<T>(T[] keys) where T : notnull, IEquatable<T> =>
        NamesOf(Dimension.ForGroups(GroupIndex.Create(Series.Create(keys, name: "group"), keys)));

    private static string[] NamesOf(Dimension dimension)
    {
        var model = new Model();
        model.Parameter("rate", new Normal(0, 1), dimension);
        return Names(model.SamplePrior(2, 1, Token)["rate"]);
    }

    private static string[] Names(VariableDraws variable) => [.. variable.Summaries().Select(summary => summary.Name)];

    internal readonly record struct Room(string Building, int Number)
    {
        public override string ToString() => Building;
    }

    internal sealed class Rooms(Room[] values) : IReadOnlySeries<Room>
    {
        public Room this[int index] => values[index];
        public string? Name => "room";
        public int Length => values.Length;
        public int Count => values.Length;
        public bool IsCategorical => false;
        public bool IsNumeric => false;
        public bool IsEmpty => values.Length == 0;
        public bool IsNullable => false;
        public bool HasValueLabels => false;
        public SeriesDataType DataType => SeriesDataType.String;
        public Type ItemType => typeof(Room);
        public IReadOnlyCategorySet Categories => new ReadOnlyCategorySet<Room>();
        public IReadOnlyValueLabelCollection<Room> ValueLabels => new ValueLabelCollection<Room>();
        IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;
        public ReadOnlySpan<Room> AsReadOnlySpan() => values;
        public SeriesValue GetValue(int index) => throw new NotSupportedException();
        public IReadOnlySeries<Room> Slice(int start, int length) => new Rooms(values[start..(start + length)]);
        public bool Equals(IReadOnlySeries<Room>? other) => ReferenceEquals(this, other);
        public override bool Equals(object? obj) => ReferenceEquals(this, obj);
        public override int GetHashCode() => values.Length;
        public IEnumerator<Room> GetEnumerator() => ((IEnumerable<Room>)values).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => values.GetEnumerator();
    }
}
