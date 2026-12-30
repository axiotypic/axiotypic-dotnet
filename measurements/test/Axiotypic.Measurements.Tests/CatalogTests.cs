// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements.Tests;

public class CatalogTests
{
    private static readonly DefinitionId Id = new("question", 1);
    private static readonly DefinitionId Next = new("question", 2);
    private static readonly string[] ChangedPaths = ["scale", "quantityKind", "unit", "metadata.propertyKey",
        "metadata.populationKey", "domain.minimum", "domain.maximum"];

    [Fact]
    public void SnapshotsRetainExactRevisionsAndReportTypeAndIdentityErrors()
    {
        var old = Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<int>(1, 5));
        var replacement = Variable.Numeric(Next, MeasurementScale.Ordinal, new NumericDomain<int>(1, 6));
        IVariableDefinition[] source = [old];
        var first = VariableCatalog.Create(source);
        source[0] = replacement;
        var both = first.WithDefinitions(replacement);
        Assert.False(first.TryResolve<int>(Next, out var missing, out var failure));
        Assert.Null(missing);
        Assert.Equal("UnknownDefinition", failure.Code);
        Assert.Equal(Next, failure.DefinitionId);
        Assert.Throws<KeyNotFoundException>(() => both.Resolve<int>(new DefinitionId("Question", 1)));
        Assert.Throws<InvalidOperationException>(() => both.Resolve<decimal>(Id));
        Assert.False(both.TryResolve<decimal>(Id, out _, out var wrongType));
        Assert.Equal("ValueTypeMismatch", wrongType.Code);
        Assert.True(both.TryResolve<int>(Id, out var resolved, out var success));
        Assert.Null(success);
        Assert.Same(old, resolved);
        Assert.Equal(new[] { Id, Next }, both.Definitions.Select(d => d.Id));
        Parallel.For(0, 500, i => Assert.Same(i % 2 == 0 ? old : replacement, both.Resolve<int>(i % 2 == 0 ? Id : Next)));
    }

    [Fact]
    public void InvalidDefinitionsNameTheParameterOfTheCalledMethod()
    {
        Assert.Throws<ArgumentNullException>("definitions", () => VariableCatalog.Create(null!));
        Assert.Throws<ArgumentException>("definitions", () => VariableCatalog.Create([null!]));
        var empty = VariableCatalog.Create();
        Assert.Throws<ArgumentNullException>("additions", () => empty.WithDefinitions(null!));
        Assert.Throws<ArgumentException>("additions", () => empty.WithDefinitions([null!]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInvalidFirstDefinitionDoesNotReserveSpaceForTheRemainingEntries(bool extend)
    {
        var catalog = VariableCatalog.Create(Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<int>(1, 5)));
        Func<IVariableDefinition[], VariableCatalog> register = extend ? catalog.WithDefinitions : VariableCatalog.Create;
        long RejectionCost(int length)
        {
            var input = new IVariableDefinition[length];
            return AllocationCounter.Allocated(() =>
                Assert.Throws<ArgumentException>(extend ? "additions" : "definitions", () => register(input)));
        }

        // Allow a small initial buffer, independent of the number of unchecked entries.
        long single = RejectionCost(1);
        Assert.InRange(RejectionCost(65_536), 0, single + 1024);
    }

    [Fact]
    public void GrowingTheSnapshotPreservesRegistrationOrderAndSkipsRepeatedIds()
    {
        var domain = new NumericDomain<int>(1, 5);
        var entries = Enumerable.Range(1, 200).Select(revision =>
            Variable.Numeric(new DefinitionId("question", revision), MeasurementScale.Ordinal, domain)).ToArray();
        var first = VariableCatalog.Create(entries[..100]);
        var all = first.WithDefinitions(entries[99..]);
        Assert.Equal(entries[..100], first.Definitions);
        Assert.Equal(entries, all.Definitions);
    }

    [Fact]
    public void TranslationAndNominalDisplayOrderPreserveTheFirstPresentation()
    {
        var first = Variable.Categorical(Id, MeasurementScale.Nominal,
            new Category<byte>("no", 0, "No"), new Category<byte>("yes", 1, "Yes"));
        var translated = Variable.Categorical(Id, MeasurementScale.Nominal,
            [new Category<byte>("yes", 1, "Oui"), new Category<byte>("no", 0, "Non")],
            new VariableMetadata(Label: "Réponse"));
        var comparison = DefinitionCompatibility.Compare(first, translated);
        Assert.True(comparison.HasSameId);
        Assert.True(comparison.HasSameRepresentation);
        Assert.Empty(comparison.Differences);
        Assert.Same(first, Assert.Single(VariableCatalog.Create(first, translated).Definitions));
        var changed = Variable.Categorical(Id, MeasurementScale.Nominal,
            new Category<byte>("yes", 2, "Yes"), new Category<byte>("no", 0, "No"));
        Assert.Equal("domain.categories[1].code", Assert.Single(DefinitionCompatibility.Compare(first, changed).Differences).Path);
    }

    [Fact]
    public void ReorderedNominalDefinitionsReuseTheCodeIndex()
    {
        var categories = Enumerable.Range(0, 512).Select(i => new Category<decimal>($"key-{i}", i, "Item")).ToArray();
        var original = Variable.Categorical(Id, MeasurementScale.Nominal, categories);
        Array.Reverse(categories);
        categories[0] = new("key-511", 511.00m, "Translated");
        var reversed = Variable.Categorical(Id, MeasurementScale.Nominal, categories);
        Assert.True(DefinitionCompatibility.Compare(original, reversed).HasSameRepresentation);

        var before = AllocationCounter.Start();
        var report = DefinitionCompatibility.Compare(original, reversed);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Empty(report.Differences);
        Assert.Equal(0, allocated);

        categories[0] = new("key-511", 512m, "Changed");
        categories[1] = new("different", 510m, "Renamed");
        var changed = Variable.Categorical(Id, MeasurementScale.Nominal, categories);
        var differences = DefinitionCompatibility.Compare(original, changed).Differences;
        Assert.Collection(differences,
            issue => Assert.Equal("domain.categories[510].key", issue.Path),
            issue => Assert.Equal("domain.categories[511].code", issue.Path));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SparseNominalConflictsDoNotAllocateAnIndexOfAllKeys(bool changeFirst, bool renameLast)
    {
        long Compare(int count)
        {
            var categories = Enumerable.Range(0, count).Select(i => new Category<int>($"key-{i}", i, "Item")).ToArray();
            var left = Variable.Categorical(Id, MeasurementScale.Nominal, categories);
            Array.Reverse(categories);
            if (changeFirst) categories[^1] = new("key-0", count, "Changed");
            if (renameLast) categories[0] = new("other", count - 1, "Renamed");
            var right = Variable.Categorical(Id, MeasurementScale.Nominal, categories);
            var issues = DefinitionCompatibility.Compare(left, right).Differences;
            Assert.Equal(changeFirst && renameLast ? 2 : 1, issues.Count);
            if (changeFirst) Assert.Equal("domain.categories[0].code", issues[0].Path);
            if (renameLast) Assert.Equal(FormattableString.Invariant($"domain.categories[{count - 1}].key"), issues[^1].Path);
            return AllocationCounter.Allocated(() => DefinitionCompatibility.Compare(left, right));
        }

        // Allow for longer paths, independent of how many matching categories surround the conflicts.
        long small = Compare(8);
        Assert.InRange(Compare(4096), 0, small + 1024);
    }

    [Fact]
    public void NominalConflictsDistinguishMissingKeysFromSwappedCodesInLeftOrder()
    {
        var left = Variable.Categorical(Id, MeasurementScale.Nominal,
            new Category<int>("a", 1, "A"), new("b", 2, "B"), new("c", 3, "C"), new("d", 4, "D"), new("e", 5, "E"));
        var right = Variable.Categorical(Id, MeasurementScale.Nominal,
            new Category<int>("e", 3, "E"), new("b", 6, "B"), new("A", 1, "A"), new("c", 5, "C"));

        var differences = DefinitionCompatibility.Compare(left, right).Differences;
        Assert.Collection(differences,
            issue => Assert.Equal("domain.categories", issue.Path),
            issue => Assert.Equal("domain.categories[0].key", issue.Path),
            issue => Assert.Equal("domain.categories[1].code", issue.Path),
            issue => Assert.Equal("domain.categories[2].code", issue.Path),
            issue => Assert.Equal("domain.categories[3].key", issue.Path),
            issue => Assert.Equal("domain.categories[4].code", issue.Path));
    }

    [Fact]
    public void RepeatedCodebooksAreComparedOncePerCopyAndALaterConflictStillFails()
    {
        var a = new Category<int>("a", 1, "A");
        var b = new Category<int>("b", 2, "B");
        var first = Variable.Categorical(Id, MeasurementScale.Nominal, a, b);
        var second = Variable.Categorical(Id, MeasurementScale.Nominal, b, a);
        var third = Variable.Categorical(Id, MeasurementScale.Nominal, b, a);
        IVariableDefinition[] cycle = [first, second, third];
        var entries = Enumerable.Range(0, 512).Select(i => cycle[i % cycle.Length]).ToArray();
        var catalog = VariableCatalog.Create(first);

        Assert.Same(first, Assert.Single(VariableCatalog.Create(entries).Definitions));
        Assert.Same(first, Assert.Single(catalog.WithDefinitions(entries).Definitions));
        // Allow the initial snapshot and two reordered codebooks, independent of the number of repetitions.
        Assert.InRange(AllocationCounter.Allocated(() => VariableCatalog.Create(entries)), 0, 4096);
        Assert.InRange(AllocationCounter.Allocated(() => catalog.WithDefinitions(entries)), 0, 4096);

        var changed = Variable.Categorical(Id, MeasurementScale.Nominal, new Category<int>("b", 3, "B"), a);
        var error = Assert.Throws<DefinitionConflictException>(() => catalog.WithDefinitions([.. entries, changed]));
        Assert.Equal(entries.Length, error.Index);
        Assert.Equal("domain.categories[0].code", Assert.Single(error.Report.Differences).Path);
    }

    [Fact]
    public void OrdinalReorderingRejectsTheWholeAddition()
    {
        var a = new Category<int>("low", 40, "Low");
        var b = new Category<int>("high", 10, "High");
        var first = Variable.Categorical(Id, MeasurementScale.Ordinal, a, b);
        var second = Variable.Categorical(Next, MeasurementScale.Ordinal, a, b);
        var other = Variable.Categorical(Id, MeasurementScale.Ordinal, b, a);
        var comparison = DefinitionCompatibility.Compare(first, second);
        Assert.False(comparison.HasSameId);
        Assert.True(comparison.HasSameRepresentation);
        var catalog = VariableCatalog.Create(first);
        Assert.Throws<DefinitionConflictException>("definitions", () => VariableCatalog.Create(first, other));
        var failure = Assert.Throws<DefinitionConflictException>("additions", () => catalog.WithDefinitions(second, other));
        Assert.Equal(Id, failure.Id);
        Assert.Equal(1, failure.Index);
        Assert.Contains(failure.Report.Differences, d => d.Path == "domain.categories[0].key" && d.Code == "DefinitionConflict");
        Assert.Same(first, Assert.Single(catalog.Definitions));
        Assert.False(catalog.TryResolve<int>(Next, out _, out _));
    }

    [Fact]
    public void CompatibilityReportsSemanticAndRepresentationDifferences()
    {
        var duration = Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0, 10),
            new VariableMetadata("practice", "students"));
        var length = Variable.Quantity(Id, MeasurementScale.Interval, KnownUnits.Meter, new NumericDomain<decimal>(1, 11));
        var report = DefinitionCompatibility.Compare(duration, length);
        Assert.False(report.HasSameRepresentation);
        Assert.Equal(ChangedPaths, report.Differences.Select(d => d.Path));
        var seconds = Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Second, new NumericDomain<decimal>(0, 10),
            duration.Metadata);
        Assert.Equal("unit", Assert.Single(Assert.Throws<DefinitionConflictException>(() =>
            VariableCatalog.Create(duration, seconds)).Report.Differences).Path);
        var category = Variable.Categorical(Id, MeasurementScale.Nominal, new Category<bool>("yes", true, "Yes"));
        var differences = DefinitionCompatibility.Compare(duration, category).Differences;
        Assert.Contains(differences, d => d.Path == "domain.kind");
        Assert.Contains(differences, d => d.Path == "valueType");
    }
}
