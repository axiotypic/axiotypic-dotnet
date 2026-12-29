// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using static Axiotypic.Statistics.Modeling.PredictorFiles;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Checks predictions against values worked out by hand from the files in <see cref="PredictorFiles"/>.</summary>
public sealed class RegressionPredictorTests
{
    private const double Tolerance = 1e-14;

    [Fact]
    public void ABinomialPredictorGivesEachScale()
    {
        // The log odds are 0.5 - 2.5 = -2 and 0.5 + 0.5 = 1. The probabilities are 1 / (1 + e^2) and 1 / (1 + 1/e).
        var predictor = Load(BinomialFile());
        ReadOnlyDataFrame frame = [Numbers("x", -1.25, 0.25), Counts("n", 10, 1)];
        Assert.Equal([-2d, 1], predictor.Predict(frame, PredictionScale.LinearPredictor));
        Check([0.11920292202211755, 0.7310585786300049], predictor.Predict(frame, PredictionScale.Probability));
        Check([1.1920292202211755, 0.7310585786300049], predictor.Predict(frame, PredictionScale.ExpectedSuccesses));
        Assert.Equal(predictor.Predict(frame, PredictionScale.Probability), predictor.Predict(frame));
    }

    [Fact]
    public void ExpectedSuccessesKeepATailThatTheProbabilityLoses()
    {
        // The log odds are 0.5 - 746 = -745.5, whose exponential is below the smallest double. A thousand trials bring it back
        // to e^-738.592..., which is about 1.71e-321.
        var predictor = Load(BinomialFile());
        ReadOnlyDataFrame frame = [Numbers("x", -373, -373), Counts("n", 1000, 0)];
        Assert.Equal([0d, 0], predictor.Predict(frame));
        var expected = predictor.Predict(frame, PredictionScale.ExpectedSuccesses);
        Assert.Equal(Math.Exp(-745.5 + Math.Log(1000)), expected[0], 5 * double.Epsilon);
        Assert.NotEqual(0, expected[0]);
        Assert.Equal(0, expected[1]);
    }

    [Fact]
    public void APoissonPredictorGivesEachScale()
    {
        // The log of the rate is 0.5 + 0.5 = 1. An exposure of 3 multiplies the rate e by 3 and adds log 3 to its log.
        var predictor = Load(PoissonFile());
        ReadOnlyDataFrame frame = [Numbers("x", 0.25, 0.25), ReadOnlySeries.Create([3f, 1], name: "hours")];
        Check([2.09861228866811, 1], predictor.Predict(frame, PredictionScale.LinearPredictor));
        Check([8.154845485377136, Math.E], predictor.Predict(frame, PredictionScale.ExpectedCount));
        Check([Math.E, Math.E], predictor.Predict(frame, PredictionScale.Rate));
        Assert.Equal(predictor.Predict(frame, PredictionScale.ExpectedCount), predictor.Predict(frame));
    }

    [Fact]
    public void AGaussianPredictorGivesEachScale()
    {
        // The mean is 7 + 0.5 x + shift.
        var predictor = Load(GaussianFile());
        ReadOnlyDataFrame frame = [Counts("shift", 3, 0), Numbers("x", 10, -2)];
        Assert.Equal([15d, 6], predictor.Predict(frame, PredictionScale.Mean));
        Assert.Equal([15d, 6], predictor.Predict(frame, PredictionScale.LinearPredictor));
        Assert.Equal([15d, 6], predictor.Predict(frame));
    }

    [Fact]
    public void AMixedPredictorAddsTheEffectsOfEachGroup()
    {
        // The mean is 7 + 0.5 x, then 10 + x for b, 20 - 2 x for a and nothing for the group without rows.
        var predictor = Load(MixedFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["B", "a", "b", "unused"], name: "g"), Numbers("x", 3, 3, 0, 3)];
        Assert.Equal([21.5, 22.5, 17, 8.5], predictor.Predict(frame));
    }

    [Fact]
    public void AMissingNumberGivesNaNForItsRow()
    {
        var poisson = Load(PoissonFile());
        ReadOnlyDataFrame frame = [Numbers("x", 0.25, double.NaN, 0.25), ReadOnlySeries.Create([float.NaN, 1, 1], name: "hours")];
        Check([double.NaN, double.NaN, Math.E], poisson.Predict(frame));
        Check([double.NaN, double.NaN, 1], poisson.Predict(frame, PredictionScale.LinearPredictor));
        Check([Math.E, double.NaN, Math.E], poisson.Predict(frame, PredictionScale.Rate));

        ReadOnlyDataFrame groups = [ReadOnlySeries.Create(["a", "b"], name: "g"), Numbers("x", double.NaN, 0)];
        Assert.Equal([double.NaN, 17], Load(MixedFile()).Predict(groups));

        // The number of trials can be missing only if its type allows it.
        var binomial = Load(Wrap(Replace(Binomial, "\"type\":\"int32\"", "\"type\":\"na_int32\""), BinomialArrays()));
        ReadOnlyDataFrame trials = [Numbers("x", -1.25, -1.25), ReadOnlySeries.Create([NaInt<int>.Na, 10], name: "n")];
        Check([double.NaN, 1.1920292202211755], binomial.Predict(trials, PredictionScale.ExpectedSuccesses));
        Check([0.11920292202211755, 0.11920292202211755], binomial.Predict(trials));
    }

    [Fact]
    public void AMissingCategoryGivesNaNAndAnUnknownOneIsAnError()
    {
        var content = Replace(Poisson, """{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]""",
            """{"name":"k","kind":"categorical","type":"string","comparer":"ordinal","keys":["a","b"],"coding":"treatment","reference":0}],"terms":[[0]],"columns":["Intercept","k[b]"]""");
        var predictor = Load(Wrap(content, PoissonArrays()));
        Check([Math.Exp(2.5), double.NaN, Math.Exp(0.5)], predictor.Predict(Frame("b", null!, "a")));
        Fails("Unknown level of 'k' at row 1.", () => predictor.Predict(Frame("b", "B", "a")));

        static ReadOnlyDataFrame Frame(params string[] keys) =>
            [ReadOnlySeries.Create(keys, name: "k"), ReadOnlySeries.Create([.. keys.Select(_ => 1f)], name: "hours")];
    }

    [Fact]
    public void EachErrorNamesTheColumn()
    {
        var binomial = Load(BinomialFile());
        var poisson = Load(PoissonFile());
        var mixed = Load(MixedFile());
        var x = Numbers("x", 0, 0);
        var hours = ReadOnlySeries.Create([1f, 1], name: "hours");
        var keys = ReadOnlySeries.Create(["a", "b"], name: "g");

        Fails("Missing input 'x'.", () => poisson.Predict(new ReadOnlyDataFrame([hours])));
        Fails("Missing input 'hours'.", () => poisson.Predict(new ReadOnlyDataFrame([x])));
        Fails("Missing input 'g'.", () => mixed.Predict(new ReadOnlyDataFrame([x])));
        Fails("Missing input 'n'.", () => binomial.Predict(new ReadOnlyDataFrame([x]), PredictionScale.ExpectedSuccesses));
        Fails("Missing input 'x'.", () => poisson.Predict(new ReadOnlyDataFrame([Numbers("X", 0, 0), hours])));

        Fails("Input 'x' requires Double values.", () => poisson.Predict(new ReadOnlyDataFrame([Counts("x", 0, 0), hours])));
        Fails("Input 'hours' requires Single values.", () => poisson.Predict(new ReadOnlyDataFrame([x, Numbers("hours", 1, 1)])));
        Fails("Input 'g' requires String values.", () => mixed.Predict(new ReadOnlyDataFrame([x, Counts("g", 1, 2)])));
        Fails("Input 'n' requires Int32 values.",
            () => binomial.Predict(new ReadOnlyDataFrame([x, Numbers("n", 1, 2)]), PredictionScale.ExpectedSuccesses));

        Fails("Missing or unknown group 'g' at row 1.", () => mixed.Predict(new ReadOnlyDataFrame([x, ReadOnlySeries.Create(["a", "c"], name: "g")])));
        Fails("Missing or unknown group 'g' at row 1.", () => mixed.Predict(new ReadOnlyDataFrame([x, ReadOnlySeries.Create(["a", null!], name: "g")])));

        foreach (var exposure in new[] { 0, -1, float.PositiveInfinity })
        {
            Fails("'hours'", () => poisson.Predict(new ReadOnlyDataFrame([x, ReadOnlySeries.Create([1, exposure], name: "hours")])));
        }

        Fails("'x'", () => poisson.Predict(new ReadOnlyDataFrame([Numbers("x", 0, double.PositiveInfinity), hours])));
        Fails("Expected a non-negative Int32 count for 'n' at row 1.",
            () => binomial.Predict(new ReadOnlyDataFrame([x, Counts("n", 1, -1)]), PredictionScale.ExpectedSuccesses));
        Assert.Throws<ArgumentNullException>("data", () => poisson.Predict(null!));

        // These scales do not read the column, so it can be absent.
        Assert.Equal(2, binomial.Predict(new ReadOnlyDataFrame([x])).Length);
        Assert.Equal(2, poisson.Predict(new ReadOnlyDataFrame([x]), PredictionScale.Rate).Length);
        Assert.Equal(2, mixed.Predict(new ReadOnlyDataFrame([keys, x, hours])).Length);
    }

    [Fact]
    public void AScaleOfAnotherModelIsAnError()
    {
        var binomial = Load(BinomialFile());
        var poisson = Load(PoissonFile());
        var gaussian = Load(GaussianFile());
        foreach (var scale in Enum.GetValues<PredictionScale>())
        {
            Check(binomial, scale is PredictionScale.LinearPredictor or PredictionScale.Probability or PredictionScale.ExpectedSuccesses);
            Check(poisson, scale is PredictionScale.LinearPredictor or PredictionScale.ExpectedCount or PredictionScale.Rate);
            Check(gaussian, scale is PredictionScale.LinearPredictor or PredictionScale.Mean);

            void Check(RegressionPredictor predictor, bool isKnown)
            {
                ReadOnlyDataFrame frame = [Numbers("x", 0), Counts("n", 1), Counts("shift", 0), ReadOnlySeries.Create([1f], name: "hours")];
                if (isKnown)
                {
                    Assert.Single(predictor.Predict(frame, scale));
                    return;
                }

                Assert.Throws<ArgumentException>("scale", () => predictor.Predict(frame, scale));
                Assert.Throws<ArgumentException>("scale", () => predictor.PredictInto(frame, new double[1], scale));
            }
        }

        Assert.Throws<ArgumentException>("scale", () => gaussian.Predict(ReadOnlyDataFrame.Empty, (PredictionScale)99));

        // Without a column of trials or exposures, two scales have no meaning.
        var withoutTrials = Load(Wrap(Replace(Binomial, "\"trials\":{\"name\":\"n\",\"type\":\"int32\"},", ""), BinomialArrays()));
        ReadOnlyDataFrame rows = [Numbers("x", 0)];
        Fails("TrialsColumn", () => withoutTrials.Predict(rows, PredictionScale.ExpectedSuccesses));
        var withoutExposure = Load(Wrap(Replace(Poisson, "\"kind\":\"logExposure\"", "\"kind\":\"fixed\""), PoissonArrays()));
        Fails("exposures", () => withoutExposure.Predict(rows, PredictionScale.Rate));
    }

    [Fact]
    public void AFrameWithoutRowsGivesAnEmptyArray()
    {
        Assert.Empty(Load(BinomialFile()).Predict(new ReadOnlyDataFrame([Numbers("x"), Counts("n")]), PredictionScale.ExpectedSuccesses));
        Assert.Empty(Load(PoissonFile()).Predict(new ReadOnlyDataFrame([Numbers("x"), ReadOnlySeries.Create(Array.Empty<float>(), name: "hours")])));
        Assert.Empty(Load(GaussianFile()).Predict(new ReadOnlyDataFrame([Numbers("x"), Counts("shift")])));
        var mixed = Load(MixedFile());
        Assert.Empty(mixed.Predict(new ReadOnlyDataFrame([Numbers("x"), ReadOnlySeries.Create(Array.Empty<string>(), name: "g")])));

        // The columns still have to be right.
        Fails("Missing input 'g'.", () => mixed.Predict(new ReadOnlyDataFrame([Numbers("x")])));
        Fails("Input 'g' requires String values.", () => mixed.Predict(new ReadOnlyDataFrame([Numbers("x"), Counts("g")])));
    }

    [Fact]
    public void PredictIntoWritesAllRowsOrNone()
    {
        var predictor = Load(MixedFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["a", "b"], name: "g"), Numbers("x", 3, 0)];
        double[] destination = [-1, -1];
        predictor.PredictInto(frame, destination);
        Assert.Equal([22.5, 17], destination);

        destination = [-1, -1, -1];
        Assert.Throws<ArgumentException>("destination", () => predictor.PredictInto(frame, destination));
        Assert.Throws<ArgumentException>("destination", () => predictor.PredictInto(frame, destination.AsSpan(1, 1)));
        Assert.Throws<ArgumentException>("data", () => predictor.PredictInto(
            new ReadOnlyDataFrame([ReadOnlySeries.Create(["a", "b", "c"], name: "g"), Numbers("x", 3, 0, 1)]), destination));
        Assert.Throws<OverflowException>(() => Load(PoissonFile()).PredictInto(
            new ReadOnlyDataFrame([Numbers("x", 0, 1, 1000)]), destination, PredictionScale.Rate));
        Assert.Equal([-1d, -1, -1], destination);
        Assert.Throws<ArgumentNullException>("data", () => predictor.PredictInto(null!, destination));
    }

    [Fact]
    public void AnOverflowNamesTheRow()
    {
        // The log of the rate is 0.5 + 2000, whose exponential is out of range. Twice the largest double is too.
        var poisson = Load(PoissonFile());
        var hours = ReadOnlySeries.Create([1f, 1, 1], name: "hours");
        ReadOnlyDataFrame large = [Numbers("x", 0, double.NaN, 1000), hours];
        Assert.Contains("at row 2.", Assert.Throws<OverflowException>(() => poisson.Predict(large)).Message, StringComparison.Ordinal);
        Assert.Equal(2000.5, poisson.Predict(large, PredictionScale.LinearPredictor)[2]);
        ReadOnlyDataFrame largest = [Numbers("x", 0, double.NaN, double.MaxValue), hours];
        Assert.Contains("at row 2.", Assert.Throws<OverflowException>(() => poisson.Predict(largest, PredictionScale.LinearPredictor)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingNumberOfTrialsComesBeforeAnOverflow()
    {
        // Twice the largest double overflows. The first row is incomplete, so it has no prediction to overflow.
        var predictor = Load(Wrap(Replace(Binomial, "\"type\":\"int32\"", "\"type\":\"na_int32\""), BinomialArrays()));
        ReadOnlyDataFrame missing = [Numbers("x", double.MaxValue, 0.25), ReadOnlySeries.Create([NaInt<int>.Na, 1], name: "n")];
        Check([double.NaN, 0.7310585786300049], predictor.Predict(missing, PredictionScale.ExpectedSuccesses));

        ReadOnlyDataFrame known = [Numbers("x", 0.25, double.MaxValue), ReadOnlySeries.Create<NaInt<int>>([1, 1], name: "n")];
        Assert.Contains("at row 1.", Assert.Throws<OverflowException>(
            () => predictor.Predict(known, PredictionScale.ExpectedSuccesses)).Message, StringComparison.Ordinal);

        // The other scales do not use the number of trials.
        Assert.Contains("at row 0.", Assert.Throws<OverflowException>(() => predictor.Predict(missing)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASeriesOfTheCallerMustDescribeItselfCorrectly()
    {
        // Every kind of column goes through the same checks: a predictor, a group, an offset, an exposure and trials.
        var x = Numbers("x", 0, 0);
        Refuses(Load(PoissonFile()), PredictionScale.ExpectedCount, "x", new double[2], ReadOnlySeries.Create([1f, 1], name: "hours"));
        Refuses(Load(MixedFile()), PredictionScale.Mean, "g", ["a", "b"], x);
        Refuses(Load(GaussianFile()), PredictionScale.Mean, "shift", new int[2], x);
        Refuses(Load(PoissonFile()), PredictionScale.ExpectedCount, "hours", [1f, 1], x);
        Refuses(Load(BinomialFile()), PredictionScale.ExpectedSuccesses, "n", [1, 1], x);

        static void Refuses<T>(RegressionPredictor predictor, PredictionScale scale, string name, T[] values, IReadOnlySeries other)
            where T : IEquatable<T>
        {
            Assert.Equal(2, Predict(new CustomSeries<T>(name, 2, values)).Length);
            for (var supplied = 0; supplied < 2; supplied++)
            {
                Fails($"Column '{name}' reports 2 rows but supplies {supplied}.",
                    () => Predict(new CustomSeries<T>(name, 2, values[..supplied])));
            }

            Fails($"Column '{name}' reports 2 rows but supplies 3.", () => Predict(new CustomSeries<T>(name, 2, [.. values, values[0]])));

            // The first says that it has another type. The second says the right type and has no values of it.
            Fails($"Input '{name}' requires {typeof(T).Name} values.",
                () => Predict(new CustomSeries<T>(name, 2, values) { ItemType = typeof(short) }));
            Fails($"Input '{name}' requires {typeof(T).Name} values.",
                () => Predict(new CustomSeries<short>(name, 2, [1, 1]) { ItemType = typeof(T) }));

            double[] Predict(IReadOnlySeries series) => predictor.Predict(new CustomFrame(series, other), scale);
        }
    }

    [Fact]
    public void InputsCheckAFrameBeforeAPrediction()
    {
        var schema = FrameSchema.Create([.. Load(PoissonFile()).Inputs]);
        Assert.Empty(new ReadOnlyDataFrame([Numbers("x", 1), ReadOnlySeries.Create([1f], name: "hours")]).Check(schema).Issues);
        Assert.Equal(2, new ReadOnlyDataFrame([Counts("x", 1)]).Check(schema).Issues.Count);
    }

    [Fact]
    public void ManyThreadsCanUseOnePredictor()
    {
        var predictor = Load(MixedFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["B", "a", "b", "unused"], name: "g"), Numbers("x", 3, 3, 0, 3)];
        Parallel.For(0, 200, _ => Assert.Equal([21.5, 22.5, 17, 8.5], predictor.Predict(frame)));
    }

    [Fact]
    public void AnInputChecksItsArguments()
    {
        var input = new PredictorInput("x", typeof(double), PredictorInputRoles.Predictor | PredictorInputRoles.Group);
        Assert.Equal(("x", typeof(double), PredictorInputRoles.Predictor | PredictorInputRoles.Group), (input.Name, input.ItemType, input.Roles));
        Assert.Throws<ArgumentException>("name", () => new PredictorInput(" ", typeof(double), PredictorInputRoles.Predictor));
        Assert.Throws<ArgumentNullException>("name", () => new PredictorInput(null!, typeof(double), PredictorInputRoles.Predictor));
        Assert.Throws<ArgumentNullException>("itemType", () => new PredictorInput("x", null!, PredictorInputRoles.Predictor));
        Assert.Throws<ArgumentOutOfRangeException>("roles", () => new PredictorInput("x", typeof(double), PredictorInputRoles.None));
        Assert.Throws<ArgumentOutOfRangeException>("roles", () => new PredictorInput("x", typeof(double), (PredictorInputRoles)32));
    }

    [Fact]
    public void ALabelChecksItsText()
    {
        Assert.Equal(Hash, new PredictorLabel { SourceSha256 = Hash.ToUpperInvariant() }.SourceSha256);
        Assert.Throws<ArgumentException>("Name", () => new PredictorLabel { Name = " " });
        Assert.Throws<ArgumentException>("SourceSha256", () => new PredictorLabel { SourceSha256 = Hash[1..] });
        Assert.Throws<ArgumentException>("SourceSha256", () => new PredictorLabel { SourceSha256 = "g" + Hash[1..] });
    }

    private static ReadOnlySeries<double> Numbers(string name, params double[] values) => ReadOnlySeries.Create(values, name: name);

    private static ReadOnlySeries<int> Counts(string name, params int[] values) => ReadOnlySeries.Create(values, name: name);

    private static void Check(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], Tolerance);
        }
    }

    private static void Fails(string text, Func<double[]> predict) =>
        Assert.Contains(text, Assert.Throws<ArgumentException>(predict).Message, StringComparison.Ordinal);

    /// <summary>A series that a caller wrote. It can report a length and a type that do not match its values.</summary>
    private sealed class CustomSeries<T>(string name, int length, T[] values) : IReadOnlySeries<T> where T : IEquatable<T>
    {
        public string Name => name;
        public int Length => length;
        public int Count => length;
        public bool IsEmpty => length == 0;
        public bool IsCategorical => false;
        public bool IsNullable => false;
        public bool IsNumeric => true;
        public bool HasValueLabels => false;
        public SeriesDataType DataType => throw new NotSupportedException();
        public Type ItemType { get; init; } = typeof(T);
        public IReadOnlyCategorySet Categories => throw new NotSupportedException();
        public IReadOnlyValueLabelCollection<T> ValueLabels => throw new NotSupportedException();
        IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;
        public T this[int index] => values[index];
        public SeriesValue GetValue(int index) => throw new NotSupportedException();
        public ReadOnlySpan<T> AsReadOnlySpan() => values;
        public IReadOnlySeries<T> Slice(int start, int length) => throw new NotSupportedException();
        public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool Equals(IReadOnlySeries<T>? other) => ReferenceEquals(this, other);
    }

    private sealed class CustomFrame(params IReadOnlySeries[] columns) : IReadOnlyDataFrame
    {
        public string? Name => null;
        public int Count => columns.Length;
        public IReadOnlySeries this[int index] => columns[index];
        public IReadOnlySeries? this[string name] => throw new NotSupportedException();
        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => throw new NotSupportedException();
    }
}
