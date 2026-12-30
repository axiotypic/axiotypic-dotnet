// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements.Tests;

public class VariableTests
{
    private static readonly DefinitionId Id = new("survey.frequency", 1);

    [Fact]
    public void IdRetainsCaseWhitespaceAndRevision()
    {
        Assert.Equal(Id, new DefinitionId("survey.frequency", 1));
        Assert.NotEqual(Id, new DefinitionId("Survey.frequency", 1));
        Assert.NotEqual(Id, new DefinitionId(" survey.frequency ", 1));
        Assert.NotEqual(Id, new DefinitionId("survey.frequency", 2));
        Assert.Throws<ArgumentException>(() => new DefinitionId(" ", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DefinitionId("k", 0));
        Assert.Throws<ArgumentException>(() => Variable.Numeric(default, MeasurementScale.Interval, new NumericDomain<int>(1, 1)));
        Assert.Throws<ArgumentException>(() => VariableCatalog.Create().Resolve<int>(default));
    }

    [Fact]
    public void ScaleCapabilitiesAgreeForEveryPair()
    {
        MeasurementScale[] levels = [MeasurementScale.Nominal, MeasurementScale.Ordinal,
            MeasurementScale.Interval, MeasurementScale.Ratio, MeasurementScale.Absolute];
        for (int i = 0; i < levels.Length; i++)
        {
            var scale = levels[i];
            for (int j = 0; j < levels.Length; j++)
            {
                Assert.Equal(j <= i, ScaleRules.CanAnalyzeAs(scale, levels[j]));
            }

            Assert.Equal(i >= 1, ScaleRules.SupportsOrder(scale));
            Assert.Equal(i >= 2, ScaleRules.SupportsDifferences(scale));
            Assert.Equal(i >= 3, ScaleRules.SupportsRatios(scale));
            Assert.Equal(i == 4, ScaleRules.HasFixedReference(scale));
            Assert.Equal(scale, Variable.Numeric(Id, scale, new NumericDomain<int>(0, 5)).Scale);
        }
    }

    [Theory]
    [InlineData(MeasurementScale.Unspecified)]
    [InlineData((MeasurementScale)99)]
    public void UnsupportedScalesFailExplicitly(MeasurementScale scale)
    {
        AssertNamed("declared", () => ScaleRules.CanAnalyzeAs(scale, MeasurementScale.Nominal));
        AssertNamed("requested", () => ScaleRules.CanAnalyzeAs(MeasurementScale.Absolute, scale));
        AssertNamed("scale", () => ScaleRules.SupportsOrder(scale));
        AssertNamed("scale", () => ScaleRules.SupportsDifferences(scale));
        AssertNamed("scale", () => ScaleRules.SupportsRatios(scale));
        AssertNamed("scale", () => ScaleRules.HasFixedReference(scale));
        AssertNamed("scale", () => Variable.Numeric(Id, scale, new NumericDomain<int>(0, 1)));
        AssertNamed("scale", () => Variable.Categorical(Id, scale, new Category<int>("a", 1, "A")));
        AssertNamed("scale", () => Variable.Quantity(Id, scale, KnownUnits.Minute, new NumericDomain<decimal>(0, 1)));

        static void AssertNamed(string parameter, Func<object> call)
        {
            Assert.Equal(parameter, Assert.Throws<ArgumentOutOfRangeException>(call).ParamName);
        }
    }

    [Fact]
    public void NumericBoundsAreFiniteInclusiveAndNeverProjectedToDouble()
    {
        var singleton = new NumericDomain<decimal>(1.0000000000000001m, 1.0000000000000001m);
        Assert.True(singleton.Contains(1.0000000000000001m));
        Assert.False(singleton.Contains(1m));
        var definition = Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<ulong>(1, ulong.MaxValue));
        Assert.True(definition.Domain.Contains(1));
        Assert.True(definition.Domain.Contains(ulong.MaxValue));
        Assert.Equal(ulong.MaxValue, definition.DescribeDomain().Maximum);
        Assert.Empty(definition.DescribeDomain().Categories);
        Assert.Null(definition.StorageUnit);
        Assert.Equal(new VariableMetadata(), definition.Metadata);
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericDomain<int>(2, 1));
        var domain = new NumericDomain<double>(-1, 1);
        foreach (double invalid in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            Assert.False(domain.Contains(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NumericDomain<double>(invalid, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NumericDomain<double>(0, invalid));
        }
    }

    [Fact]
    public void AnInvalidIdFailsBeforeTheCodebookIsIndexed()
    {
        var category = new Category<TrackedCode>("a", new TrackedCode(), "A");
        Assert.Throws<ArgumentException>("id", () => Variable.Categorical(default, MeasurementScale.Ordinal, category));
        Assert.False(category.Code.WasHashed);
    }

    private sealed class TrackedCode
    {
        public bool WasHashed { get; private set; }

        public override int GetHashCode()
        {
            WasHashed = true;
            return 0;
        }
    }

    [Fact]
    public void CodebookSnapshotsOrderAndProvidesTypedAndUntypedAccess()
    {
        Category<byte>[] choices = [new("never", 40, "Never"), new("sometimes", 10, "Sometimes"), new("often", 70, "Often")];
        var survey = Variable.Categorical(Id, MeasurementScale.Ordinal, choices);
        choices[1] = new("other", 30, "Other");
        var domain = Assert.IsType<CategoryDomain<byte>>(survey.Domain);
        Assert.True(domain.IsOrdered);
        Assert.True(domain.TryGetRank(10, out int rank));
        Assert.Equal(1, rank);
        Assert.False(domain.TryGetRank(30, out _));
        Assert.True(domain.TryGetCategory(40, out var category));
        Assert.Equal("never", category.Key);
        Assert.False(domain.TryGetCategory(30, out _));
        Assert.Equal("sometimes", domain.Categories[1].Key);
        var untyped = Assert.Single(VariableCatalog.Create(survey).Definitions);
        Assert.Equal(typeof(byte), untyped.ValueType);
        Assert.Equal(new CategoryDescription("sometimes", (byte)10, "Sometimes"), untyped.DescribeDomain().Categories[1]);
        Assert.True(survey.TryValidate(10, out var issue));
        Assert.Null(issue);
        Assert.False(survey.TryValidate(30, out issue));
        Assert.Equal("OutOfDomain", issue.Code);
        Assert.Equal("value", issue.Path);
        Assert.Equal(Id, issue.DefinitionId);
        Assert.DoesNotContain("30", issue.Message, StringComparison.Ordinal);
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => survey.Validate(30));
        Assert.Null(ex.ActualValue);
    }

    [Fact]
    public void NominalKeysAndCodesAreOrdinalAndLabelsNeedNotBeUnique()
    {
        var a = new Category<string>("yes", "y", "Same");
        var b = new Category<string>("YES", "Y", "Same");
        var definition = Variable.Categorical(Id, MeasurementScale.Nominal, a, b);
        var domain = Assert.IsType<CategoryDomain<string>>(definition.Domain);
        Assert.False(domain.IsOrdered);
        Assert.True(domain.Contains("y"));
        Assert.False(domain.TryGetRank("y", out _));
        Assert.False(definition.TryValidate(null!, out _));
        Assert.Throws<ArgumentException>(() => Variable.Categorical<string>(Id, MeasurementScale.Nominal));
        Assert.Throws<ArgumentException>(() => Variable.Categorical(Id, MeasurementScale.Nominal, a, null!));
        Assert.Throws<ArgumentException>(() => Variable.Categorical(Id, MeasurementScale.Nominal, a, new Category<string>("no", "y", "N")));
        Assert.Throws<ArgumentException>(() => Variable.Categorical(Id, MeasurementScale.Nominal, b, new Category<string>("YES", "n", "N")));
        Assert.Throws<ArgumentNullException>(() => new Category<string>("key", null!, "Label"));
        Assert.Throws<ArgumentException>(() => new Category<int>(" ", 0, "Label"));
        Assert.Throws<ArgumentException>(() => new Category<int>("key", 0, ""));
        Assert.Throws<ArgumentOutOfRangeException>(() => Variable.Categorical(Id, MeasurementScale.Interval, a));
    }

    [Fact]
    public void AnAuthorCannotChooseNumericCodesThatCrowdTheLookup()
    {
        const int Count = 2_000;

        // In a table of this size the default hash sends each sequence to one bucket. For wide codes, equal high
        // and low halves cancel in the default hash. The floating-point sequences keep the exponent fixed.
        const int Buckets = 2_003;
        AssertSpread(i => i * Buckets);
        AssertSpread(i => (uint)(i * Buckets));
        AssertSpread(i => BitConverter.Int32BitsToSingle(0x3F800000 + (i * Buckets)));
        AssertSpread(i => ((ulong)i << 32) | (uint)i);
        AssertSpread(i => ((long)i << 32) | (uint)i);
        AssertSpread(i => (Int128)(((long)i << 32) | (uint)i));
        AssertSpread(i => (UInt128)(((ulong)i << 32) | (uint)i));
        AssertSpread(i => BitConverter.Int64BitsToDouble(0x3FF0000000000000 + ((long)i << 32) + i));
        AssertSpread(i => new DateTime64(((long)i << 32) | (uint)i));
        AssertSpread(i => new DateTime(((long)i << 32) | (uint)i, DateTimeKind.Utc));
        AssertSpread(i => new DateTimeOffset(((long)i << 32) | (uint)i, TimeSpan.Zero));
        AssertSpread(i => new decimal(i, i, 0, isNegative: false, scale: 0));

        static void AssertSpread<T>(Func<int, T> getCode) where T : notnull
        {
            T[] codes = [.. Enumerable.Range(1, Count).Select(getCode)];
            Assert.Single(codes.Select(code => (uint)code.GetHashCode() % Buckets).Distinct());

            var definition = Variable.Categorical(Id, MeasurementScale.Ordinal,
                [.. codes.Select((code, i) => new Category<T>($"k{i}", code, "A"))]);
            var domain = (CategoryDomain<T>)definition.Domain;
            var comparer = GetComparer(domain);

            // If each hash were independent, this many codes would fill about 1,265 of the buckets.
            Assert.InRange(codes.Select(code => (uint)comparer.GetHashCode(code) % Buckets).Distinct().Count(), 1_100, Count);
            Assert.All(codes, (code, i) =>
            {
                Assert.True(domain.TryGetRank(code, out int rank));
                Assert.Equal(i, rank);
            });
        }

        static IEqualityComparer<T> GetComparer<T>(CategoryDomain<T> domain) where T : notnull
        {
            var field = typeof(CategoryDomain<T>).GetField("indices", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return Assert.IsType<Dictionary<T, int>>(field.GetValue(domain)).Comparer;
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(300)]
    public void EqualCodesWithDifferentRepresentationsShareAnIndex(int count)
    {
        Check(0.0, -0.0, i => (double)i);
        Check(double.NaN, BitConverter.Int64BitsToDouble(0x7FF8000000000001), i => (double)i);
        Check(DateTime.UnixEpoch, DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified),
            i => DateTime.UnixEpoch.AddTicks(i));
        Check(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(1)),
            i => DateTimeOffset.UnixEpoch.AddTicks(i));

        void Check<T>(T code, T equivalent, Func<int, T> distinct) where T : notnull
        {
            Category<T>[] categories = [new("first", code, "First"),
                .. Enumerable.Range(1, count - 1).Select(i => new Category<T>($"k{i}", distinct(i), "A"))];
            var domain = (CategoryDomain<T>)Variable.Categorical(Id, MeasurementScale.Ordinal, categories).Domain;
            Assert.True(domain.TryGetRank(equivalent, out int rank));
            Assert.Equal(0, rank);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(300)]
    public void EqualDecimalCodesMatchInCodebooksOfAnySize(int count)
    {
        Category<decimal>[] categories = [.. Enumerable.Range(0, count).Select(i => new Category<decimal>($"k{i}", i / 4m, "A"))];
        var domain = (CategoryDomain<decimal>)Variable.Categorical(Id, MeasurementScale.Nominal, categories).Domain;
        Assert.True(domain.Contains(0.500m));
        Assert.True(domain.Contains(-0.0m));
        Assert.False(domain.Contains(0.51m));
        Assert.Throws<ArgumentException>(() => Variable.Categorical(Id, MeasurementScale.Nominal,
            [.. categories, new Category<decimal>("last", 0.50m, "A")]));
    }

    [Fact]
    public void AnAuthorCannotChooseRevisionsThatCrowdACatalog()
    {
        const int Count = 2_000;
        const int Buckets = 36_353;
        DefinitionId[] ids = [.. Enumerable.Range(0, Count).Select(i => new DefinitionId("x", 1 + (i * Buckets)))];

        // If each hash were independent, this many IDs would fill about 1,946 of the buckets.
        Assert.InRange(ids.Select(id => (uint)id.GetHashCode() % Buckets).Distinct().Count(), 1_850, Count);
        Assert.Equal(new DefinitionId("x", 7).GetHashCode(), new DefinitionId("x", 7).GetHashCode());
        Assert.Equal(default(DefinitionId).GetHashCode(), default(DefinitionId).GetHashCode());
    }

    [Fact]
    public void QuantityValidatesInStorageUnitsAndChecksTheDeclaredScale()
    {
        var bounds = new NumericDomain<decimal>(0, 240);
        var timer = Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Minute, bounds);
        timer.Validate(UnitConverter.ConvertExact(new DecimalQuantity(300m, KnownUnits.Second), timer.StorageUnit!).Amount);
        Assert.False(timer.TryValidate(300m, out _));
        Assert.Same(KnownUnits.Minute, timer.StorageUnit);
        var cold = Variable.Quantity(Id, MeasurementScale.Interval, KnownUnits.Celsius, new NumericDomain<decimal>(-80, 25));
        cold.Validate(-5.2m);
        Assert.Throws<ArgumentException>(() => Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Celsius, bounds));
        Assert.Throws<ArgumentException>(() => Variable.Quantity(Id, MeasurementScale.Ordinal, KnownUnits.Second, bounds));
        Assert.Throws<ArgumentException>(() => Variable.Quantity(Id, MeasurementScale.Absolute, KnownUnits.Second, bounds));
        Assert.Throws<ArgumentException>(() => Variable.Quantity(Id, MeasurementScale.Absolute, KnownUnits.Percent, bounds));
        Variable.Quantity(Id, MeasurementScale.Absolute, KnownUnits.One, bounds).Validate(0m);
        var share = Variable.Quantity(Id, MeasurementScale.Absolute, KnownUnits.Fraction, new NumericDomain<decimal>(0, 1));
        share.Validate(UnitConverter.ConvertExact(new DecimalQuantity(75, KnownUnits.Percent), share.StorageUnit!).Amount);
    }

    [Fact]
    public void CustomDomainsAreInProcessOnly()
    {
        var a = Variable.Custom(Id, MeasurementScale.Nominal, new Nonempty());
        var b = Variable.Custom(Id, MeasurementScale.Nominal, new Nonempty());
        a.Validate(Guid.AllBitsSet);
        Assert.False(a.TryValidate(Guid.Empty, out _));
        Assert.Equal(DomainKind.Custom, a.DescribeDomain().Kind);
        Assert.Same(a, VariableCatalog.Create(a, a).Resolve<Guid>(Id));
        using var output = new MemoryStream();
        Assert.Throws<NotSupportedException>(() => CatalogJson.Write(output, VariableCatalog.Create(a)));
        var report = DefinitionCompatibility.Compare(a, b);
        Assert.False(report.HasSameRepresentation);
        Assert.Equal("UnsupportedDomain", Assert.Single(report.Differences).Code);
        Assert.Throws<ArgumentException>(() => Variable.Custom(Id, MeasurementScale.Interval, new NumericDomain<int>(1, 2)));
    }

    private sealed class Nonempty : IValueDomain<Guid>
    {
        public DomainKind Kind => DomainKind.Custom;
        public bool Contains(Guid value) => value != Guid.Empty;
    }
}
