// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;
using Axiotypic.Testing;
using Axiotypic.Values.Units;

namespace Axiotypic.Observations.Tests;

public class ObservationTests
{
    private static readonly DefinitionId Id = new("training.practice", 1);
    private static readonly ObservationContext Context = new("case-7");
    private static readonly VariableDefinition<decimal> Practice =
        Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0, 240));

    [Fact]
    public void KeysAreOpaqueAndUnknownFieldsStayUnknown()
    {
        var context = new ObservationContext(" case-7 ");
        Assert.Equal(" case-7 ", context.CaseKey);
        Assert.NotEqual(Context, context);
        Assert.NotEqual(Context, new ObservationContext("Case-7"));
        Assert.Null(context.RecordKey);
        Assert.Null(context.Effective);
        Assert.Null(context.SourceKey);
        Assert.Null(context.TargetKey);
        Assert.Null(context.ProcedureKey);
        Assert.Null(context.ResultAt);
        Assert.Null(context.RecordedAt);
        Assert.Throws<ArgumentNullException>(() => new ObservationContext(null!));
        Assert.Throws<ArgumentException>(() => new ObservationContext(" "));
        Assert.Throws<ArgumentException>(() => new ObservationContext("c", recordKey: ""));
        Assert.Throws<ArgumentException>(() => new ObservationContext("c", sourceKey: " "));
        Assert.Throws<ArgumentException>(() => new ObservationContext("c", targetKey: "\t"));
        Assert.Throws<ArgumentException>(() => new ObservationContext("c", procedureKey: ""));
    }

    [Fact]
    public void IntervalsUseAbsoluteTimeAndRetainBothOffsets()
    {
        var start = new DateTimeOffset(1994, 3, 10, 11, 0, 0, TimeSpan.FromHours(2)).AddTicks(7);
        var same = start.ToOffset(TimeSpan.FromHours(1));
        var end = same.AddTicks(1);
        Assert.Equal(EffectiveTime.At(start), EffectiveTime.At(same));
        Assert.Null(EffectiveTime.At(start).End);
        Assert.Throws<ArgumentOutOfRangeException>(() => EffectiveTime.During(start, same));
        Assert.Throws<ArgumentOutOfRangeException>(() => EffectiveTime.During(end, start));
        var interval = EffectiveTime.During(start, end);
        Assert.False(interval.IsInstant);
        Assert.True(start.EqualsExact(interval.Start));
        Assert.True(end.EqualsExact(interval.End!.Value));
        Assert.Equal(interval.End, EffectiveTime.During(end, end.AddHours(1)).Start);
    }

    [Fact]
    public void RecordingChecksTheDomainAfterExactConversion()
    {
        Assert.True(Observation.TryRecordQuantity(Practice, Context, new DecimalQuantity(300, KnownUnits.Second),
            out var row, out var issue));
        Assert.Null(issue);
        Assert.Equal(5m, row.Value);
        Assert.Same(Practice, row.Definition);
        Assert.Same(Context, row.Context);
        Assert.Equal(240m, Observation.RecordQuantity(Practice, Context, new DecimalQuantity(4, KnownUnits.Hour)).Value);
        var tooLong = new DecimalQuantity(5, KnownUnits.Hour);
        Assert.False(Observation.TryRecordQuantity(Practice, Context, tooLong, out row, out issue));
        Assert.Null(row);
        Assert.Equal("OutOfDomain", issue.Code);
        Assert.Equal(Id, issue.DefinitionId);
        Assert.Equal("value", issue.Path);
        Assert.Null(issue.ConversionError);
        Assert.Equal("input", Assert.Throws<ArgumentOutOfRangeException>(
            () => Observation.RecordQuantity(Practice, Context, tooLong)).ParamName);
        Assert.Equal("value", Assert.Throws<ArgumentOutOfRangeException>(
            () => Observation.RecordStored(Practice, Context, 300m)).ParamName);
    }

    [Fact]
    public void RecordingInTheStorageUnitNeedsOnlyTheObservationAndStillChecksBounds()
    {
        var input = new DecimalQuantity(1.50m, KnownUnits.Minute);
        var stored = Observation.RecordQuantity(Practice, Context, input);
        Assert.True(Observation.TryRecordQuantity(Practice, Context, input, out var attempted, out var issue));
        Assert.Null(issue);
        Assert.Equal(decimal.GetBits(input.Amount), decimal.GetBits(stored.Value));
        Assert.Equal(decimal.GetBits(input.Amount), decimal.GetBits(attempted.Value));

        long bytes = AllocationCounter.Allocated(() => Observation.RecordStored(Practice, Context, input.Amount));
        Assert.Equal(bytes, AllocationCounter.Allocated(() => Observation.RecordQuantity(Practice, Context, input)));
        Assert.Equal(bytes, AllocationCounter.Allocated(() =>
        {
            Observation.TryRecordQuantity(Practice, Context, input, out var row, out _);
            return row!;
        }));

        var outside = new DecimalQuantity(241m, KnownUnits.Minute);
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Observation.RecordQuantity(Practice, Context, outside));
        Assert.False(Observation.TryRecordQuantity(Practice, Context, outside, out var failed, out issue));
        Assert.Null(failed);
        Assert.Equal("OutOfDomain", issue.Code);
    }

    [Fact]
    public void ConversionFailuresPreserveTheValuesErrorAndThrowingContract()
    {
        Check<ArithmeticException>(Practice, new DecimalQuantity(1, KnownUnits.Second), ConversionError.Inexact, "input.amount");
        Check<ArgumentException>(Practice, new DecimalQuantity(1, KnownUnits.Kilogram), ConversionError.WrongKind, "input.unit");
        Check<OverflowException>(Practice, new DecimalQuantity(decimal.MaxValue, KnownUnits.Hour), ConversionError.Overflow, "input.amount");

        var score = Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<decimal>(0, 240));
        var input = new DecimalQuantity(1, KnownUnits.Minute);
        Assert.False(Observation.TryRecordQuantity(score, Context, input, out var result, out var issue));
        Assert.Null(result);
        Assert.Equal("MissingStorageUnit", issue.Code);
        Assert.Equal("definition.storageUnit", issue.Path);
        Assert.Equal("definition", Assert.Throws<ArgumentException>(
            () => Observation.RecordQuantity(score, Context, input)).ParamName);
        var rounded = UnitConverter.ConvertRounded(new DecimalQuantity(1, KnownUnits.Second), KnownUnits.Minute, 2, MidpointRounding.ToEven);
        Assert.Equal(0.02m, Observation.RecordQuantity(Practice, Context, rounded).Value);

        static void Check<T>(VariableDefinition<decimal> definition, DecimalQuantity input, ConversionError reason, string path)
            where T : Exception
        {
            Assert.False(Observation.TryRecordQuantity(definition, Context, input, out var row, out var issue));
            Assert.Null(row);
            Assert.Equal(reason, issue.ConversionError);
            Assert.Equal(reason.ToString(), issue.Code);
            Assert.Equal(definition.Id, issue.DefinitionId);
            Assert.Equal(path, issue.Path);
            var exception = Assert.Throws<T>(() => Observation.RecordQuantity(definition, Context, input));
            Assert.Equal(exception is ArgumentException ? "input" : null, (exception as ArgumentException)?.ParamName);
        }
    }

    [Fact]
    public void AFalseResponseIsPresentAndEveryAttemptHasItsOwnIdentity()
    {
        var answer = Variable.Categorical(Id, MeasurementScale.Nominal, new Category<bool>("no", false, "No"));
        var first = Observation.RecordStored(answer, Context, false);
        var second = Observation.RecordStored(answer, Context, false);
        Assert.NotEqual(first, second);
        Assert.True(first.HasValue);
        Assert.True(first.TryGetValue(out bool result));
        Assert.False(result);
        Assert.Null(first.Reason);
        Assert.False(Observation.TryRecordStored(answer, Context, true, out var invalid, out var issue));
        Assert.Null(invalid);
        Assert.Equal("OutOfDomain", issue.Code);
        Assert.DoesNotContain("true", issue.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(MissingReason.Unknown)]
    [InlineData(MissingReason.Declined)]
    [InlineData(MissingReason.NotApplicable)]
    [InlineData(MissingReason.NotCollected)]
    public void MissingResultsHaveNoImplicitValue(MissingReason reason)
    {
        var absent = Observation.Missing(Practice, Context, reason);
        Assert.False(absent.HasValue);
        Assert.False(absent.TryGetValue(out _));
        Assert.Equal(reason, absent.Reason);
        Assert.Throws<InvalidOperationException>(() => absent.Value);
        Assert.True(Observation.RecordStored(Practice, Context, 0m).HasValue);
    }

    [Fact]
    public void InvalidArgumentsThrowEvenForTryCalls()
    {
        var question = Variable.Categorical(Id, MeasurementScale.Nominal, new Category<string>("never", "N", "Never"));
        Assert.Throws<ArgumentNullException>(() => Observation.TryRecordStored(question, Context, null!, out _, out _));
        Assert.Throws<ArgumentNullException>(() => Observation.TryRecordStored(null!, Context, "N", out _, out _));
        Assert.Throws<ArgumentNullException>(() => Observation.TryRecordStored(question, null!, "N", out _, out _));
        Assert.Throws<ArgumentNullException>(() => Observation.TryRecordQuantity(Practice, Context, null!, out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => Observation.Missing(question, Context, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => Observation.Missing(question, Context, (MissingReason)50));
    }
}
