// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Observations;
using Axiotypic.Testing;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements.Numerics.Tests;

public class ObservationProjectionTests
{
    private static VariableDefinition<int> Count(string key) =>
        Variable.Numeric(new DefinitionId(key, 1), MeasurementScale.Absolute, new NumericDomain<int>(0, 100));

    private static ObservationBatch<int> Answers(string key, params int?[] answers)
    {
        var definition = Count(key);
        return ObservationBatch.Create(definition, answers.Select((value, index) =>
        {
            var context = new ObservationContext(FormattableString.Invariant($"case-{index}"));
            return value.HasValue ? Observation.RecordStored(definition, context, value.Value)
                : Observation.Missing(definition, context, MissingReason.Declined);
        }));
    }

    [Fact]
    public void ARecordingAndAPlainColumnGiveTheSameSeriesWithoutMergingAttempts()
    {
        using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "observations-v1.json"));
        var dataset = ObservationJson.ReadDataset(input, new ObservationDatasetLimits(16384, 12, 2, 3, 2, 4));
        var ratings = Assert.IsType<ObservationBatch<byte>>(dataset.Batches[1]);
        var projected = MeasuredColumn.Project(ratings, "rating", MissingRowHandling.Reject);
        byte[] values = [50, 50];
        var plain = MeasuredColumn.Bind(ratings.Definition, values, "rating");
        Assert.Equal(plain.Series, projected.Values);
        Assert.Equal<int>([0, 2, 0], projected.CategoryCounts());
        Assert.Equal<int>([0, 1], projected.SourceIndices);
        Assert.Equal("attempt-1", ratings[projected.SourceIndices[0]].Context.RecordKey);
        Assert.Equal("attempt-2", ratings[projected.SourceIndices[1]].Context.RecordKey);
        var other = Observation.RecordStored(ratings.Definition,
            new ObservationContext("case-7", "attempt-3", targetKey: "word-9"), (byte)10);
        var all = ObservationBatch.Create(ratings.Definition, ratings[0], other, ratings[1]);
        Assert.Equal(2, all.Select(row => row.Context.TargetKey).Distinct(StringComparer.Ordinal).Count());
        var mask = all.Select(row => row.Context.TargetKey == "word-8").ToArray();
        var target = MeasuredColumn.Project(all, "target", MissingRowHandling.Reject, mask);
        Assert.Equal<int>([0, 2], target.SourceIndices);
        Assert.Equal(new ProjectionExclusion(1, ExclusionReason.NotSelected), Assert.Single(target.Exclusions));

        var durations = Assert.IsType<ObservationBatch<decimal>>(dataset.Batches[0]);
        var observed = MeasuredColumn.Project(durations, "duration", MissingRowHandling.Omit);
        Assert.Equal(1.5m, Assert.Single(observed.Values));
        Assert.Same(KnownUnits.Minute, observed.SourceDefinition.StorageUnit);
        Assert.Equal(MissingReason.NotCollected, durations[observed.Exclusions[0].SourceIndex].Reason);
        Assert.Equal(1, Assert.Throws<ProjectionException>(() =>
            MeasuredColumn.ProjectDouble(durations, "duration", MissingRowHandling.Reject)).SourceIndex);
    }

    [Fact]
    public void OneSharedSelectionPreventsDifferentCompleteCasesBeingPaired()
    {
        var successes = Answers("successes", 1, null, 4, 9);
        var trials = Answers("trials", 2, 5, null, 10);
        var first = MeasuredColumn.Project(successes, "successes", MissingRowHandling.Omit);
        var second = MeasuredColumn.Project(trials, "trials", MissingRowHandling.Omit);
        Assert.Equal(first.Values.Length, second.Values.Length);
        Assert.Throws<ArgumentException>(() => MeasuredFrame.Create(first, second));
        Assert.Throws<ArgumentException>(() => MeasuredColumn.Project(trials, "trials", MissingRowHandling.Omit, [true]));

        Assert.Equal(successes.Select(row => row.Context.CaseKey), trials.Select(row => row.Context.CaseKey));
        var include = successes.Zip(trials, (s, t) => s.HasValue && t.HasValue).ToArray();
        var x = MeasuredColumn.Project(successes, "successes", MissingRowHandling.Reject, include);
        var n = MeasuredColumn.Project(trials, "trials", MissingRowHandling.Reject, include);
        include[0] = false;
        var frame = MeasuredFrame.Create(x, n);
        Assert.Equal<int>([0, 3], frame.Columns[0].SourceIndices);
        Assert.Equal(x.SourceIndices, n.SourceIndices);
        Assert.Equal(0, x.MissingCount);
        Assert.Equal(2, x.Exclusions.Count);
        Assert.Equal(10, frame.Data.Rows[1][1].ToInt32());
        Assert.Equal(10m / 12m, x.Values.SumChecked<int, decimal>() / n.Values.SumChecked<int, decimal>());
        Assert.Equal(0.7m, x.Values.Zip(n.Values, (s, t) => (decimal)s / t).Average());

        var complete = MeasuredFrame.CreateCompleteCases(first, second);
        Assert.Equal<int>([0, 3], complete.Columns[0].SourceIndices);
        Assert.Equal(complete.Columns[0].SourceIndices, complete.Columns[1].SourceIndices);
        Assert.Equal<int>(x.Values, Assert.IsType<ReadOnlySeries<int>>(complete.Data[0]));
        Assert.Equal<int>(n.Values, Assert.IsType<ReadOnlySeries<int>>(complete.Data[1]));
    }

    [Fact]
    public void OneSelectionCoversPreservedOmittedAndPreviouslyUnselectedRows()
    {
        // After the initial selection the missing answer at source row 3 is at output position 2.
        var counts = Answers("count", 0, 1, 2, null, 4, 5);
        var x = MeasuredColumn.Project(counts, "x", MissingRowHandling.Preserve, [true, false, true, true, true, true]);
        var y = MeasuredColumn.ProjectDouble(
            Variable.Numeric(new DefinitionId("y", 1), MeasurementScale.Interval, new NumericDomain<decimal>(0, 10)),
            [1m, 2m, 3m, 4m, 5m, 6m], [true, true, false, true, true, true], "y", MissingRowHandling.Omit);
        var group = Variable.Categorical(new DefinitionId("group", 1), MeasurementScale.Ordinal,
            new Category<int>("first", 5, "First"), new Category<int>("last", 0, "Last"));
        var z = MeasuredColumn.Project(group, [5, 5, 5, 5, 5, 0], [true, true, true, true, false, true],
            "z", MissingRowHandling.Preserve);

        var frame = MeasuredFrame.CreateCompleteCases(columns: [x, y, z]);
        Assert.Equal(3, frame.Data.Count);
        Assert.All(frame.Columns, column =>
        {
            Assert.Equal(6, column.SourceCount);
            Assert.Equal<int>([0, 5], column.SourceIndices);
            Assert.Null(column.Present);
            Assert.Equal(0, column.MissingCount);
            Assert.Equal(MissingRowHandling.Reject, column.MissingRowHandling);
            Assert.All(column.Exclusions, exclusion => Assert.Equal(ExclusionReason.NotSelected, exclusion.Reason));
        });
        Assert.Equal<int>([0, 5], Assert.IsType<ReadOnlySeries<int>>(frame.Data[0]));
        Assert.Equal<double>([1, 6], Assert.IsType<ReadOnlySeries<double>>(frame.Data[1]));
        Assert.Same(y.SourceDefinition, frame.Columns[1].SourceDefinition);
        Assert.Equal(ProjectionPrecision.Approximate, frame.Columns[1].Precision);
        var categories = Assert.IsType<ReadOnlySeries<int>>(frame.Data[2]);
        Assert.Equal<int>([5, 0], categories);
        Assert.Equal(5, categories.CategoryMedian());
        Assert.Equal("Last", categories.ValueLabels[0]);
        Assert.Equal<int>([0, 2, 3, 4, 5], x.SourceIndices);
        Assert.False(x.Present![2]);
        Assert.Equal<int>([0, 2, 4, 5], x.PresentValues());
    }

    [Fact]
    public void CompleteCasesShareOneRowMapAndKeepTheirOwnColumnArray()
    {
        var x = MeasuredColumn.Project(Answers("x", 0, null, 2, 3), "x", MissingRowHandling.Omit);
        var y = MeasuredColumn.Project(Answers("y", 4, 5, null, 7), "y", MissingRowHandling.Preserve);
        ColumnProjection<int>[] inputs = [x, y];

        var frame = MeasuredFrame.CreateCompleteCases(inputs);
        Assert.Same(x, inputs[0]);
        Assert.Same(y, inputs[1]);
        inputs[0] = y;

        var first = frame.Columns[0];
        var second = frame.Columns[1];
        Assert.Same(x.SourceDefinition, first.SourceDefinition);
        Assert.Same(y.SourceDefinition, second.SourceDefinition);
        Assert.Equal<int>([0, 3], first.SourceIndices);
        Assert.Equal<int>([1, 2], first.Exclusions.Select(row => row.SourceIndex));
        Assert.Same(first.SourceIndices, second.SourceIndices);
        Assert.Same(first.Exclusions, second.Exclusions);
        Assert.Equal<int>([0, 2, 3], x.SourceIndices);
        Assert.Equal<int>([0, 1, 2, 3], y.SourceIndices);
    }

    [Fact]
    public void CompleteInputsReuseTheirSeriesWithoutAllocatingASelectionMask()
    {
        const int RowCount = 16_384;
        var values = new int[RowCount];
        var present = new bool[RowCount];
        Array.Fill(present, true);
        var x = MeasuredColumn.Bind(Count("x"), values, "x");
        var y = MeasuredColumn.Project(Count("y"), values, present, "y", MissingRowHandling.Preserve);
        ColumnProjection[] inputs = [x, y];

        var frame = MeasuredFrame.CreateCompleteCases(inputs);
        Assert.Equal(RowCount, frame.Data.RowCount);
        Assert.Equal(2, frame.Data.Count);
        Assert.Same(x.Output, frame.Data[0]);
        Assert.Same(y.Output, frame.Data[1]);
        Assert.All(frame.Columns, column =>
        {
            Assert.Null(column.Present);
            Assert.Equal(MissingRowHandling.Reject, column.MissingRowHandling);
            Assert.Empty(column.Exclusions);
            Assert.Equal(RowCount - 1, column.SourceIndices[^1]);
        });

        // Allow fixed frame overhead but no extra bool per source row.
        var allocated = AllocationCounter.Allocated(() => MeasuredFrame.CreateCompleteCases(inputs));
        Assert.InRange(allocated, 0, RowCount - 1);
    }

    [Fact]
    public void CompleteCasesCanBeEmptyAndRequireEqualSourceLengths()
    {
        var x = MeasuredColumn.Project(Answers("x", null, 1), "x", MissingRowHandling.Preserve);
        var y = MeasuredColumn.Project(Answers("y", 2, null), "y", MissingRowHandling.Omit);
        var frame = MeasuredFrame.CreateCompleteCases(x, y);
        Assert.All(frame.Columns, column =>
        {
            Assert.Empty(column.SourceIndices);
            Assert.Equal(2, column.SourceCount);
            Assert.Equal(0, column.Output.Length);
        });
        var shorter = MeasuredColumn.Bind(Count("other"), [1], "other");
        Assert.Throws<ArgumentException>("columns", () => MeasuredFrame.CreateCompleteCases(shorter, y));
        Assert.Throws<ArgumentException>("columns", () => MeasuredFrame.CreateCompleteCases(x, x));
        Assert.Throws<ArgumentException>("columns", () => MeasuredFrame.CreateCompleteCases(x, null!));
        Assert.Throws<ArgumentNullException>("columns", () => MeasuredFrame.CreateCompleteCases(null!));
        Assert.Empty(MeasuredFrame.CreateCompleteCases().Columns);
    }

    [Fact]
    public void CaseAndAttemptKeysDetectMismatchesThatPositionsCannot()
    {
        var definition = Count("answer");
        Observation<int> Row(string subject, string attempt, int value) =>
            Observation.RecordStored(definition, new ObservationContext(subject, attempt), value);
        var a1 = Row("a", "first", 1);
        var a2 = Row("a", "second", 2);
        var b1 = Row("b", "first", 3);
        var source = ObservationBatch.Create(definition, a1, a2, b1);
        var x = MeasuredColumn.Project(source, "x", MissingRowHandling.Reject);

        var swappedCases = ObservationBatch.Create(definition, b1, a2, a1);
        var swappedAttempts = ObservationBatch.Create(definition, a2, a1, b1);
        foreach (var other in new[] { swappedCases, swappedAttempts })
        {
            var y = MeasuredColumn.Project(other, "y", MissingRowHandling.Reject);
            Assert.Equal(x.SourceIndices, y.SourceIndices);
            Assert.False(source.Select(Key).SequenceEqual(other.Select(Key)));
        }

        static (string, string?) Key(Observation<int> row) => (row.Context.CaseKey, row.Context.RecordKey);
    }

    [Fact]
    public void ProjectionErrorsNameTheSuppliedValuesMaskOrSource()
    {
        var count = Count("answer");
        Assert.Throws<ProjectionException>("values", () => MeasuredColumn.Bind(count, [-1], "x"));
        Assert.Throws<ProjectionException>("values", () =>
            MeasuredColumn.Project(count, [-1], [true], "x", MissingRowHandling.Omit));
        Assert.Throws<ProjectionException>("present", () =>
            MeasuredColumn.Project(count, [1], [false], "x", MissingRowHandling.Reject));
        Assert.Throws<ProjectionException>("source", () =>
            MeasuredColumn.Project(Answers("answer", 1, null), "x", MissingRowHandling.Reject));
    }

    [Fact]
    public void ARepeatedNameDoesNotEnterTheErrorMessage()
    {
        const string Name = "answer\nprivate";
        var column = MeasuredColumn.Bind(Count("answer"), [1], Name);
        var error = Assert.Throws<ArgumentException>("columns", () => MeasuredFrame.Create(column, column));
        Assert.DoesNotContain(Name, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FrameChecksSourceLengthsAndValidityColumnNames()
    {
        var shortColumn = MeasuredColumn.Bind(Count("first"), [1, 2], "amount");
        var longer = MeasuredColumn.Project(Count("second"), [1, 2, 3], [true, true, false], "other", MissingRowHandling.Omit);
        Assert.Throws<ArgumentException>(() => MeasuredFrame.Create(shortColumn, longer));
        Assert.Throws<ArgumentException>(() => MeasuredFrame.Create(shortColumn, shortColumn));
        var masked = MeasuredColumn.Project(Answers("a", null, 2), "amount", MissingRowHandling.Preserve);
        var collision = MeasuredColumn.Bind(Count("b"), [1, 2], "amount.present");
        Assert.Throws<ArgumentException>(() => MeasuredFrame.Create(masked, collision));
        Assert.Throws<ArgumentException>(() => MeasuredFrame.Create(shortColumn, null!));
    }

    [Fact]
    public void NineRowDesignKeepsCountsAndDeclaredGroupCodingSeparate()
    {
        var age = Variable.Numeric(new DefinitionId("age", 1), MeasurementScale.Ratio, new NumericDomain<double>(0, 120));
        var group = Variable.Categorical(new DefinitionId("group", 1), MeasurementScale.Nominal,
            new Category<string>("a", "A", "A"), new Category<string>("b", "B", "B"), new Category<string>("c", "C", "C"));
        var ages = MeasuredColumn.Bind<double>(age, [8, 10, 12, 8, 10, 12, 8, 10, 12], "age");
        var groups = MeasuredColumn.Bind(group, ["A", "A", "A", "B", "B", "B", "C", "C", "C"], "group");
        var successes = MeasuredColumn.Bind(Count("successes"), [2, 3, 4, 3, 5, 7, 4, 6, 8], "successes");
        var trials = MeasuredColumn.Bind(Count("trials"), [10, 10, 10, 10, 10, 10, 10, 10, 10], "trials");
        ColumnProjection[] columns = [ages, groups, successes, trials];
        var frame = MeasuredFrame.Create(columns);
        columns[0] = groups;
        Assert.Same(ages, frame.Columns[0]);
        Assert.Equal(4, frame.Data.Count);
        Assert.Equal<int>([3, 3, 3], groups.CategoryCounts());
        Assert.Equal("a", groups.Definition.DescribeDomain().Categories[0].Key);
        Assert.Equal(7, frame.Data.Rows[5][2].ToInt32());
        Assert.Equal(10, frame.Data.Rows[5][3].ToInt32());
        Assert.Equal(42, successes.Values.SumChecked());
        Assert.Equal(90, trials.Values.SumChecked());
    }

    [Fact]
    public void ZeroExposureIsDistinctFromZeroEventsAndMissingExposure()
    {
        var events = MeasuredColumn.Project(Answers("events", 0, 0, 0), "events", MissingRowHandling.Reject);
        var exposure = MeasuredColumn.Project(Answers("exposure", 5, 0, null), "exposure", MissingRowHandling.Preserve);
        var frame = MeasuredFrame.Create(events, exposure);
        decimal? Rate(int index) => exposure.Present![index] && exposure.Values[index] > 0
            ? (decimal)events.Values[index] / exposure.Values[index] : null;

        Assert.Equal(3, frame.Data.Count);
        Assert.Equal(0m, Rate(0));
        Assert.True(exposure.Present![1]);
        Assert.Null(Rate(1));
        Assert.False(exposure.Present[2]);
        Assert.Null(Rate(2));
    }

    [Fact]
    public void EquivalentQuantitiesReachTheSameCenteredPredictor()
    {
        var definition = Variable.Quantity(new DefinitionId("practice", 1), MeasurementScale.Ratio,
            KnownUnits.Minute, new NumericDomain<decimal>(0m, 240m));
        var context = new ObservationContext("case");
        var source = ObservationBatch.Create(definition,
            Observation.RecordQuantity(definition, context, new DecimalQuantity(90m, KnownUnits.Second)),
            Observation.RecordQuantity(definition, context, new DecimalQuantity(1.5m, KnownUnits.Minute)));
        var predictor = MeasuredColumn.ProjectDouble(source, "practice", MissingRowHandling.Reject);
        Assert.Same(KnownUnits.Minute, predictor.SourceDefinition.StorageUnit);
        Assert.Equal(ProjectionPrecision.Approximate, predictor.Precision);
        const double trainingMeanMinutes = 1.25;
        Assert.Equal(0.25, predictor.Values[0] - trainingMeanMinutes);
        Assert.Equal(predictor.Values[0] - trainingMeanMinutes, predictor.Values[1] - trainingMeanMinutes);
    }

    [Fact]
    public void ApplicationChecksDisjointCoverageBeforeSummingInTheStorageUnit()
    {
        var definition = Variable.Quantity(new DefinitionId("elapsed", 1), MeasurementScale.Ratio,
            KnownUnits.Minute, new NumericDomain<decimal>(0m, 240m));
        var start = DateTimeOffset.UnixEpoch;
        Observation<decimal> Session(int offset, int length) => Observation.RecordQuantity(definition,
            new ObservationContext("a", effective: EffectiveTime.During(start.AddSeconds(offset), start.AddSeconds(offset + length))),
            new DecimalQuantity(length, KnownUnits.Second));

        // This protocol requires a complete ordered series of disjoint sessions.
        decimal? Total(params Observation<decimal>[] sessions)
        {
            var batch = ObservationBatch.Create(definition, sessions);
            var projected = MeasuredColumn.Project(batch, "elapsed", MissingRowHandling.Omit);
            if (projected.MissingCount != 0) return null;
            DateTimeOffset? previousEnd = null;
            foreach (var i in projected.SourceIndices)
            {
                var interval = batch[i].Context.Effective;
                if (interval?.End is null || interval.Start < previousEnd) return null;
                previousEnd = interval.End;
            }

            return projected.Values.SumChecked();
        }

        Assert.Equal(2m, Total(Session(0, 90), Session(90, 30)));
        Assert.Null(Total(Session(0, 90), Session(89, 30)));
        Assert.Null(Total(Session(0, 90), Observation.Missing(definition, new ObservationContext("a"), MissingReason.Unknown)));
    }
}
