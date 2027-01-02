// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FeaturePlanTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<double> Score = Col.Named<double>("score");

    private static ReadOnlyDataFrame Durations(params double[] values) => [ReadOnlySeries.Create(values, "hours")];

    private static ReadOnlyDataFrame Sites(params string[] values) => [ReadOnlySeries.Create(values, "site")];

    private static ReadOnlyDataFrame Visits(double[] hours, string[] sites) =>
        [ReadOnlySeries.Create(hours, "hours"), ReadOnlySeries.Create(sites, "site")];

    [Fact]
    public void AttendanceUsesFilledPopulationScaleAndNoIntercept()
    {
        ReadOnlyDataFrame train =
        [
            ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
            ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
            ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
        ];
        var features = Features.Combine(
            Hours.ImputeMean().Standardize(),
            Site.Trim().Treatment(reference: "A", levels: ["A", "B"]));
        var encoder = features.Fit(train, target: Score);
        var hours = Assert.IsType<FittedNumericFeature>(encoder.Features[0]);
        Assert.Equal(1, hours.FillValue);
        Assert.NotNull(hours.Standardizer);
        Assert.Equal(1, hours.Standardizer.Means[0]);
        Assert.Equal(Math.Sqrt(0.8), hours.Standardizer.Scales[0], 1e-12);
        var input = Assert.IsType<ContinuousInput<double>>(encoder.Schema.Inputs[0]);
        Assert.Equal(0, input.Center);
        Assert.Equal(1, input.Divisor);

        ReadOnlyDataFrame newVisits =
        [
            ReadOnlySeries.Create([double.NaN, 2d], "hours"),
            ReadOnlySeries.Create([" A ", "B"], "site"),
        ];
        var matrix = encoder.Transform(newVisits);
        Assert.Same(encoder.Schema, matrix.Schema);
        Assert.Equal(2, matrix.RowCount);
        Assert.Equal(2, matrix.ColumnCount);
        Assert.Empty(matrix.Missing);
        Assert.Equal("hours", matrix.Schema.Columns[0].DisplayName);
        Assert.Equal("site[B]", matrix.Schema.Columns[1].DisplayName);
        Assert.Equal(0, matrix[0, 0], 1e-12);
        Assert.Equal(0, matrix[0, 1]);
        Assert.Equal(1 / Math.Sqrt(0.8), matrix[1, 0], 1e-12);
        Assert.Equal(1, matrix[1, 1]);
        var storage = new double[5];
        encoder.TransformInto(newVisits, new TensorSpan<double>(storage, [2, 2], [1, 3]));
        Assert.Equal([0d, matrix[1, 0], 0, 0, 1], storage);
    }

    [Fact]
    public void PlansSnapshotOptionsAndFitsAreIndependentOfTrainingBuffers()
    {
        string[] keys = ["B", " A ", "C"];
        Feature[] branches = [Site.Trim().Treatment("A", keys), Hours.ImputeMean()];
        var plan = Features.Combine(branches);
        keys[0] = "Z";
        branches[0] = Hours.ImputeMean();
        double[] hours = [1, 3];
        string[] site = [" A", "B"];
        ReadOnlyDataFrame train = [ReadOnlySeries.Create(hours, "hours"), ReadOnlySeries.Create(site, "site")];
        var first = plan.Fit(train);
        hours[0] = 9;
        site[1] = "C";
        var second = plan.Fit(train);

        ReadOnlyDataFrame query = [ReadOnlySeries.Create([" C ", " B"], "site"), ReadOnlySeries.Create([double.NaN, 7d], "hours")];
        var matrix = first.Transform(query);
        Assert.Equal([0d, 1, 2], matrix.RowSpan(0).ToArray());
        Assert.Equal([1d, 0, 7], matrix.RowSpan(1).ToArray());
        Assert.Equal(6, second.Transform(query)[0, 2]);
        var category = Assert.IsType<CategoricalInput<string>>(matrix.Schema.Inputs[0]);
        Assert.Equal(1, category.ReferenceIndex);
        Assert.Equal(["B", "A", "C"], category.Levels.Keys);
        Assert.Same(category, Assert.Single(matrix.Schema.Columns[1].Components).Input);
        Assert.Equal("site", first.Features[matrix.Schema.Columns[1].TermId].Source.Name);
        Assert.Null(Assert.IsType<FittedNumericFeature>(first.Features[1]).Standardizer);
    }

    [Fact]
    public void InferredLevelsComeOnlyFromTheCurrentTrainingSplit()
    {
        var plan = Features.Combine(Site.Trim().Treatment("A"));
        string[] keys = [" B", "A", "B", " C "];
        var train = Sites(keys);
        var first = plan.Fit(train.SliceRows(0, 3));
        var second = plan.Fit(train);
        keys[0] = "Z";
        Assert.Equal(["B", "A"], Assert.IsType<FittedTreatmentFeature>(first.Features[0]).Levels.Keys);
        Assert.Equal(1, first.Transform(Sites(" B "))[0, 0]);
        var error = Assert.Throws<ArgumentException>(() => first.Transform(Sites("B", "C")));
        Assert.Contains("site", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, second.Transform(Sites("C"))[0, 1]);
    }

    [Fact]
    public void UnusedOrderedLevelsKeepTheirPositionsAfterTrimming()
    {
        var categories = ReadOnlyCategorySet.CreateOrdered(" Z ", "A", "Z", "B");
        ReadOnlyDataFrame train = [ReadOnlySeries.Create(["A", "A"], "site", categories)];
        var encoder = Features.Combine(Site.Trim().Treatment("A")).Fit(train);
        var matrix = encoder.Transform(Sites(" B ", " Z "));
        Assert.Equal("site[Z]", matrix.Schema.Columns[0].DisplayName);
        Assert.Equal([0d, 1], matrix.RowSpan(0).ToArray());
        Assert.Equal([1d, 0], matrix.RowSpan(1).ToArray());
        Assert.ThrowsAny<ArgumentException>(() => Features.Combine(Site.Trim().Treatment("A", ["A", "Z", "B"])).Fit(train));
    }

    [Fact]
    public void TrainedComparerAndUnknownIndicatorSurviveAChangeOfKeys()
    {
        static ReadOnlyDataFrame Frame(string[] values, StringComparer comparer) =>
            [ReadOnlySeries.Create(values, "site", ReadOnlyCategorySet.Create(new HashSet<string>(values, comparer)))];

        var plan = Features.Combine(Site.Trim().Treatment("a", unknownLevel: "Other"));
        var encoder = plan.Fit(Frame(["A", " B "], StringComparer.OrdinalIgnoreCase));
        var heldOut = Frame(["b", "c", "A"], StringComparer.OrdinalIgnoreCase);
        var matrix = encoder.Transform(heldOut);
        Assert.Equal("site[Other]", encoder.Schema.Columns[1].DisplayName);
        Assert.Equal([1d, 0], matrix.RowSpan(0).ToArray());
        Assert.Equal([0d, 1], matrix.RowSpan(1).ToArray());
        Assert.Equal([0d, 0], matrix.RowSpan(2).ToArray());
        Assert.Throws<ArgumentException>(() => encoder.Transform(Frame(["A"], StringComparer.Ordinal)));
        Assert.Throws<ArgumentException>(() => encoder.Transform(Sites("A")));
        Assert.Throws<ArgumentException>(() => plan.Fit(Frame(["A", "other"], StringComparer.OrdinalIgnoreCase)));
    }

    [Fact]
    public void SortedCategoryMetadataIsCopiedWithoutKeepingTheTrainingSet()
    {
        var trainKeys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "A", "B", "C" };
        ReadOnlyDataFrame train = [ReadOnlySeries.Create(["A", "b"], "site", ReadOnlyCategorySet.Create(trainKeys))];
        var encoder = Features.Combine(Site.Trim().Treatment("a")).Fit(train);
        trainKeys.Clear();
        var queryKeys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "c" };
        ReadOnlyDataFrame query = [ReadOnlySeries.Create(["c"], "site", ReadOnlyCategorySet.Create(queryKeys))];
        var matrix = encoder.Transform(query);
        Assert.Equal([0d, 1], matrix.RowSpan(0).ToArray());
    }

    [Fact]
    public void DefaultStringOrderKeepsTheTrainingCulture()
    {
        static ReadOnlyDataFrame Frame(IComparer<string> comparer) =>
            [ReadOnlySeries.Create(["A", "B"], "site", ReadOnlyCategorySet.Create(new SortedSet<string>(comparer) { "A", "B" }))];

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var original = StringComparer.CurrentCulture;
            var encoder = Features.Combine(Site.Trim().Treatment("A")).Fit(Frame(Comparer<string>.Default));
            Assert.Equal(1, encoder.Transform(Frame(Comparer<string>.Default))[1, 0]);

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
            Assert.Throws<ArgumentException>(() => encoder.Transform(Frame(Comparer<string>.Default)));
            Assert.Equal(1, encoder.Transform(Frame(original))[1, 0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void ChangingHowOneComparerMatchesKeysIsRejected()
    {
        // The same object compares case-insensitively for sorting but uses exact equality for a hash set.
        var comparer = new SiteComparer();
        var sorted = ReadOnlyCategorySet.Create(new SortedSet<string>(comparer) { "A", "B" });
        var hashed = ReadOnlyCategorySet.Create(new HashSet<string>(comparer) { "A", "B", "a" });
        ReadOnlyDataFrame train = [ReadOnlySeries.Create(["A", "B"], "site", sorted)];
        ReadOnlyDataFrame query = [ReadOnlySeries.Create(["a"], "site", hashed)];
        var encoder = Features.Combine(Site.Trim().Treatment("A", unknownLevel: "other")).Fit(train);
        Assert.Throws<ArgumentException>(() => encoder.Transform(query));
    }

    private sealed class SiteComparer : IEqualityComparer<string>, IComparer<string>
    {
        public bool Equals(string? x, string? y) => StringComparer.Ordinal.Equals(x, y);
        public int GetHashCode(string obj) => StringComparer.Ordinal.GetHashCode(obj);
        public int Compare(string? x, string? y) => StringComparer.OrdinalIgnoreCase.Compare(x, y);
    }

    [Fact]
    public void UnknownIndicatorIsReservedAtFitAndCannotHideMissingOrInvalidTrainingValues()
    {
        var plan = Features.Combine(Site.Trim().Treatment("A", ["A", "B"], unknownLevel: "other"));
        var encoder = plan.Fit(Sites("A"));
        Assert.Equal(2, encoder.Schema.ColumnCount);
        var matrix = encoder.Transform(Sites("B", " C "));
        Assert.Equal([1d, 0], matrix.RowSpan(0).ToArray());
        Assert.Equal([0d, 1], matrix.RowSpan(1).ToArray());
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(Sites("A", null!)));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Sites("A", null!)));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Sites("A", "other")));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Sites("A", "C")));
        Assert.Throws<ArgumentException>(() => Features.Combine(Site.Trim().Treatment("A", ["A", " A "])).Fit(Sites("A")));
        Assert.Throws<ArgumentException>("train", () => Features.Combine(Site.Trim().Treatment("Z")).Fit(Sites("A", "B")));
        Assert.Throws<ArgumentException>(() => Site.FillMissing("A").Treatment("A"));
    }

    [Fact]
    public void ShapeAndValuesAreCheckedBeforeAnyWrite()
    {
        var encoder = Features.Combine(Site.Trim().Treatment("A")).Fit(Sites("A", "B"));
        var invalid = Sites("A", "Z");
        double[] storage = [7, 8];
        Assert.Throws<ArgumentException>("destination", () => encoder.TransformInto(invalid, new TensorSpan<double>(storage, [1, 2])));
        Assert.Throws<ArgumentException>("destination", () => encoder.TransformInto(invalid, new TensorSpan<double>(storage, [2])));
        Assert.Throws<ArgumentException>("destination", () => encoder.TransformInto(Sites("Z"), new TensorSpan<double>(storage, [1, 2])));
        Assert.Throws<ArgumentException>(() => encoder.TransformInto(invalid, new TensorSpan<double>(storage, [2, 1])));
        Assert.Equal([7d, 8], storage);
    }

    [Fact]
    public void TransformIntoHonorsColumnMajorStorage()
    {
        var plan = Features.Combine(Hours.ImputeMean(), Site.Trim().Treatment("A", ["A", "B", "C"]));
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, 3], "hours"), ReadOnlySeries.Create(["B", "C"], "site")];
        var encoder = plan.Fit(frame);
        var output = new double[6];
        encoder.TransformInto(frame, new TensorSpan<double>(output, [2, 3], [1, 2]));
        Assert.Equal([2d, 3, 1, 0, 0, 1], output);
    }

    [Fact]
    public void FillingAConstantFractionPreservesUnitScale()
    {
        var plan = Features.Combine(Hours.ImputeMean().Standardize());
        var encoder = plan.Fit(Durations(0.1, double.NaN, 0.1, 0.1));
        var feature = Assert.IsType<FittedNumericFeature>(encoder.Features[0]);
        Assert.Equal(0.1, feature.FillValue);
        Assert.Equal(1, feature.Standardizer!.Scales[0]);
        var transformed = encoder.Transform(Durations(double.NaN, 0.1, 1.1));
        Assert.Equal(0, transformed[0, 0]);
        Assert.Equal(0, transformed[1, 0]);
        Assert.Equal(1, transformed[2, 0]);
    }

    [Fact]
    public void LargeOppositeValuesDoNotCancelTheSmallContributionToTheMean()
    {
        var plan = Features.Combine(Hours.ImputeMean());
        var encoder = plan.Fit(Durations(1e16, 1, -1e16));
        Assert.Equal(1d / 3, encoder.Transform(Durations(double.NaN))[0, 0]);
    }

    [Fact]
    public void ConstantColumnUsesUnitScaleForNewValues()
    {
        var encoder = Features.Combine(Hours.ImputeMean().Standardize()).Fit(Durations(3, 3));
        var numeric = Assert.IsType<FittedNumericFeature>(encoder.Features[0]);
        Assert.Equal(1, numeric.Standardizer!.Scales[0]);
        var matrix = encoder.Transform(Durations(double.NaN, 5));
        Assert.Equal(0, matrix[0, 0]);
        Assert.Equal(2, matrix[1, 0]);
    }

    [Fact]
    public void OnePresentValueDeterminesBothTheFillAndCenter()
    {
        var plan = Features.Combine(Hours.ImputeMean().Standardize());
        foreach (var train in new[] { Durations(4), Durations(double.NaN, 4, double.NaN) })
        {
            var matrix = plan.Fit(train).Transform(Durations(3, double.NaN));
            Assert.Equal(-1, matrix[0, 0]);
            Assert.Equal(0, matrix[1, 0]);
        }
    }

    [Fact]
    public void ScalingRetainsTheCenterRemainderBetweenAdjacentDoubles()
    {
        var encoder = Features.Combine(Hours.ImputeMean().Standardize()).Fit(Durations(1, double.BitIncrement(1)));
        var matrix = encoder.Transform(Durations(1, double.BitIncrement(1)));
        Assert.Equal(-1, matrix[0, 0], 1e-12);
        Assert.Equal(1, matrix[1, 0], 1e-12);
    }

    [Fact]
    public void ColumnScalingMatchesTheTensorScalerAtTheLimitsOfDoublePrecision()
    {
        var plan = Features.Combine(Hours.ImputeMean().Standardize());
        var large = plan.Fit(Durations(-double.MaxValue, 0));
        Assert.Equal(3, large.Transform(Durations(double.MaxValue))[0, 0], 1e-12);

        var tiny = plan.Fit(Durations(0, 3 * double.Epsilon));
        var query = Math.ScaleB(1, -50);
        var expected = new double[1];
        var scaler = Assert.IsType<FittedNumericFeature>(tiny.Features[0]).Standardizer!;
        scaler.TransformInto(new ReadOnlyTensorSpan<double>(new[] { query }, [1, 1]), expected);
        Assert.Equal(expected[0], tiny.Transform(Durations(query))[0, 0]);
        Assert.Throws<OverflowException>(() => tiny.Transform(Durations(Math.ScaleB(7, -52))));
    }

    [Fact]
    public void ScalingErrorsIdentifyTheSourceColumnAndLeaveTheDestinationIntact()
    {
        var plan = Features.Combine(Site.Trim().Treatment("A"), Hours.ImputeMean().Standardize());
        static ReadOnlyDataFrame Frame(double high) =>
            [ReadOnlySeries.Create(["A", "B"], "site"), ReadOnlySeries.Create([0d, high], "hours")];
        var fitFailure = Assert.Throws<OverflowException>(() => plan.Fit(Frame(double.Epsilon)));
        Assert.Contains("hours", fitFailure.Message, StringComparison.Ordinal);

        var encoder = plan.Fit(Frame(1e-200));
        double[] output = [7, 7, 7, 7];
        var failure = Assert.Throws<OverflowException>(() =>
            encoder.TransformInto(Frame(double.MaxValue), new TensorSpan<double>(output, [2, 2])));
        Assert.Contains("hours", failure.Message, StringComparison.Ordinal);
        Assert.Contains("row 1", failure.Message, StringComparison.Ordinal);
        Assert.Equal([7d, 7, 7, 7], output);
    }

    [Fact]
    public void ReservedRolesAreCheckedOnlyAtFit()
    {
        var plan = Features.Combine(Hours.ImputeMean());
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([1d, 3], "hours"),
            ReadOnlySeries.Create([1d, 2], "score"),
            ReadOnlySeries.Create(["A", "B"], "site"),
        ];
        var encoder = plan.Fit(frame, target: Score, splitKey: Site);
        Assert.Equal(2, encoder.Transform(Durations(double.NaN))[0, 0]);
        Assert.Throws<ArgumentException>(() => plan.Fit(frame, splitKey: Col.Named<double>("site")));
        Assert.Throws<ArgumentException>(() => plan.Fit(Durations(1), target: Score));
    }

    [Fact]
    public void InvalidNumbersAndIncompatibleColumnsFail()
    {
        var plan = Features.Combine(Hours.ImputeMean());
        Assert.ThrowsAny<ArgumentException>(() => plan.Fit(Durations()));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Durations(double.NaN, double.NaN)));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Durations(1, double.PositiveInfinity)));
        var encoder = plan.Fit(Durations(1, 2));
        Assert.ThrowsAny<ArgumentException>(() => encoder.Transform(Durations()));
        ReadOnlyDataFrame ambiguous = [ReadOnlySeries.Create([1d], "hours"), ReadOnlySeries.Create(["A"], "hours")];
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(ambiguous));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(ambiguous));
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(Durations(double.NegativeInfinity)));
        Assert.Throws<ArgumentException>(() => encoder.Transform(Sites("A")));
        ReadOnlyDataFrame integers = [ReadOnlySeries.Create([1], "hours")];
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(integers));
        ReadOnlyDataFrame codes = [ReadOnlySeries.Create([1d], "hours", categories: [1d, 2])];
        Assert.Throws<ArgumentException>("train", () => plan.Fit(codes));
        // The target must be there too, and hold doubles.
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Durations(1, 2), target: Score));
        ReadOnlyDataFrame counts = [ReadOnlySeries.Create([1d, 2], "hours"), ReadOnlySeries.Create([3, 4], "score")];
        Assert.Throws<ArgumentException>("train", () => plan.Fit(counts, target: Score));
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(codes));
    }

    [Fact]
    public void OnlyTheEncoderPreparesRawRows()
    {
        // The training mean and the population standard deviation are both 1.
        var encoder = Features.Combine(Hours.ImputeMean().Standardize()).Fit(Durations(0, 2));
        Assert.Equal("hours", Assert.Single(encoder.Columns).DisplayName);
        Assert.Equal(2, encoder.Transform(Durations(3))[0, 0]);
        Assert.Equal(3, encoder.Schema.Transform(Durations(3))[0, 0]);
    }

    [Theory]
    [InlineData("A", new[] { "site[B]", "site[C]" })]
    [InlineData(" B ", new[] { "site[A]", "site[C]" })]
    [InlineData("C", new[] { "site[B]", "site[A]" })]
    public void TheReferenceLevelHasNoColumnWhetherLevelsAreSuppliedOrLearned(string reference, string[] names)
    {
        ArgumentNullException.ThrowIfNull(reference);

        // The first occurrences give the same order as the supplied keys.
        var train = Visits([1, 2, 3, 4], ["B", " A ", "C", "A"]);
        foreach (var levels in new[] { null, new[] { "B", " A ", "C" } })
        {
            foreach (var unknown in new[] { null, " Other " })
            {
                var encoder = Features.Combine(Hours.ImputeMean(), Site.Trim().Treatment(reference, levels, unknown))
                    .Fit(train);
                var site = Assert.IsType<FittedTreatmentFeature>(encoder.Features[1]);
                Assert.Equal(reference.Trim(), site.ReferenceLevel);
                Assert.Equal(unknown?.Trim(), site.UnknownLevel);
                string[] expected = ["hours", .. names, .. unknown is null ? [] : new[] { "site[Other]" }];
                Assert.Equal(expected, encoder.Columns.Select(column => column.DisplayName));
                Assert.Equal(Enumerable.Range(0, expected.Length), encoder.Columns.Select(column => column.Index));

                // Each level sets the column that names it. The reference sets none.
                var matrix = encoder.Transform(Visits([0, 0, 0], ["A", "B", "C"]));
                Assert.Equal(expected.Length, matrix.ColumnCount);
                string[] keys = ["A", "B", "C"];
                for (var row = 0; row < keys.Length; row++)
                {
                    Assert.Equal(expected.Select(name => name == $"site[{keys[row]}]" ? 1d : 0), matrix.RowSpan(row).ToArray());
                }
            }
        }
    }

    [Fact]
    public void AnUnseenLevelIsNotTheReference()
    {
        var encoder = Features.Combine(Site.Trim().Treatment("B", unknownLevel: "Other")).Fit(Sites("A", "B"));
        var site = Assert.IsType<FittedTreatmentFeature>(encoder.Features[0]);
        Assert.Equal(("B", "Other"), (site.ReferenceLevel, site.UnknownLevel));
        var matrix = encoder.Transform(Sites("B", "D"));
        Assert.Equal([0d, 0], matrix.RowSpan(0).ToArray());
        Assert.Equal([0d, 1], matrix.RowSpan(1).ToArray());
    }

    [Fact]
    public void TheReferenceLevelIsTheFittedKeyIfKeysIgnoreCase()
    {
        string[] keys = ["X", "a"];
        ReadOnlyDataFrame train = [ReadOnlySeries.Create(keys, "site",
            ReadOnlyCategorySet.Create(new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase)))];
        var encoder = Features.Combine(Site.Trim().Treatment("A", keys)).Fit(train);
        Assert.Equal("a", Assert.IsType<FittedTreatmentFeature>(encoder.Features[0]).ReferenceLevel);
        Assert.Equal("site[X]", Assert.Single(encoder.Columns).DisplayName);
    }

    [Fact]
    public void TheListOfColumnsCannotChangeTheEncoder()
    {
        var encoder = Features.Combine(Hours.ImputeMean(), Site.Trim().Treatment("A", ["A", "B"]))
            .Fit(Visits([1, 3], ["A", "B"]));
        Assert.Equal(encoder.Schema.Columns, encoder.Columns);
        var columns = Assert.IsAssignableFrom<System.Collections.IList>(encoder.Columns);
        Assert.Throws<NotSupportedException>(() => columns[0] = columns[1]);
        Assert.Throws<NotSupportedException>(columns.Clear);
        Assert.Throws<NotSupportedException>(() => columns.RemoveAt(0));

        // The object to lock on must not be the storage behind the list.
        Assert.False(columns.SyncRoot is Array or List<DesignColumn>);
        if (encoder.Columns is ICollection<DesignColumn> collection)
        {
            Assert.True(collection.IsReadOnly);
            Assert.Throws<NotSupportedException>(collection.Clear);
        }

        Assert.Equal(["hours", "site[B]"], encoder.Columns.Select(column => column.DisplayName));
    }

    [Fact]
    public void ReplacingAnInputThroughTheSchemaCannotBypassTheTargetCheck()
    {
        var plan = Features.Combine(Hours.ImputeMean());
        if (plan.Inputs.Fields is System.Collections.ICollection collection)
        {
            Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
        }

        if (plan.Inputs.Fields is IList<ColumnRef> fields)
        {
            Assert.Throws<NotSupportedException>(() => fields[0] = Score);
        }

        ReadOnlyDataFrame train = [ReadOnlySeries.Create([1d], "hours"), ReadOnlySeries.Create([2d], "score")];
        Assert.Throws<ArgumentException>(() => plan.Fit(train, target: Hours));
    }

    [Fact]
    public void RepeatedNamesRolesAndScalingAreRejected()
    {
        var branch = Hours.ImputeMean().Standardize();
        Assert.Throws<InvalidOperationException>(() => branch.Standardize());
        Assert.Throws<ArgumentException>(() => Features.Combine(branch, Col.Named<double>("hours").ImputeMean()));
        var plan = Features.Combine(branch);
        var train = Durations(1, 2);
        Assert.Throws<ArgumentException>(() => plan.Fit(train, target: Col.Named<double>("hours")));
        Assert.Throws<ArgumentException>(() => plan.Fit(train, splitKey: Hours));
        Assert.Throws<ArgumentException>(() => plan.Fit(train, target: Score, splitKey: Score));
    }

    [Fact]
    public void TargetMustBeFiniteAndIsNeverImputed()
    {
        var plan = Features.Combine(Hours.ImputeMean());
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1d, double.NaN], "hours"), ReadOnlySeries.Create([1d, bad], "score")];
            var error = Assert.Throws<ArgumentException>(() => plan.Fit(frame, target: Score));
            Assert.Contains("score", error.Message, StringComparison.Ordinal);
            Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CombineNamesTheFeaturesIfThereAreNoneOrOneIsNull()
    {
        var branch = Hours.ImputeMean();
        Assert.Throws<ArgumentOutOfRangeException>("features", () => Features.Combine());
        Assert.Throws<ArgumentNullException>("features", () => Features.Combine(null!));
        Assert.Throws<ArgumentNullException>("features", () => Features.Combine(branch, null!));
    }
}
