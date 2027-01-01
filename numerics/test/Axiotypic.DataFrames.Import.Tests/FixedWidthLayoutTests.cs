// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

public sealed class FixedWidthLayoutTests
{
    private static readonly ColumnRef<int> s_year = Col.Named<int>("year");
    private static readonly ColumnRef<NaInt<int>> s_age = Col.Named<NaInt<int>>("age");
    private static readonly FixedWidthLayout s_empty = FixedWidthLayout.Create(10);

    [Fact]
    public void AnOverlapNamesBothFieldsAndTheirPositions()
    {
        var layout = s_empty.Field(s_year, 1, 4);
        var error = Assert.Throws<ArgumentException>("start", () => layout.Field(s_age, 4, 2));
        Assert.StartsWith("Field 'age' covers positions 4 to 5 and overlaps field 'year' at positions 1 to 4.", error.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("start", () => s_empty.Field(s_age, 4, 2).Field(s_year, 1, 4));
        Assert.Throws<ArgumentException>("start", () => s_empty.Field(s_age, 2, 1).Field(s_year, 1, 4));
    }

    [Fact]
    public void EitherFieldCanSayThatAnOverlapIsRight()
    {
        _ = s_empty.Field(s_year, 1, 4).OverlappingField(s_age, 4, 2);
        _ = s_empty.OverlappingField(s_age, 4, 2).Field(s_year, 1, 4);

        // The exception for one field does not cover two others.
        var layout = s_empty.OverlappingField(Col.Named<string>("all"), 1, 10).Field(s_year, 1, 4);
        Assert.Throws<ArgumentException>("start", () => layout.Field(s_age, 4, 2));
    }

    [Fact]
    public void FieldsNextToEachOtherAndAtBothEndsOfTheRecordAreAccepted() =>
        _ = s_empty.Field(s_age, 9, 2).Field(s_year, 1, 4).Field(Col.Named<string>("rest"), 5, 4);

    [Theory]
    [InlineData(10, 2, "covers positions 10 to 11, and a record has 10.")]
    [InlineData(1, 11, "covers positions 1 to 11, and a record has 10.")]
    [InlineData(int.MaxValue, int.MaxValue, "covers positions 2147483647 to 4294967293, and a record has 10.")]
    public void AFieldMustFitInTheRecord(int start, int width, string message)
    {
        var error = Assert.Throws<ArgumentException>(nameof(width), () => s_empty.Field(s_age, start, width));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PositionsCountFromOne()
    {
        Assert.Throws<ArgumentOutOfRangeException>("start", () => s_empty.Field(s_age, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>("width", () => s_empty.Field(s_age, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("recordLength", () => FixedWidthLayout.Create(0));
        Assert.Throws<ArgumentOutOfRangeException>("recordLength", () => FixedWidthLayout.Create(int.MaxValue));
    }

    [Fact]
    public void ANameCanBeUsedOnce()
    {
        var layout = s_empty.Field(s_year, 1, 4);
        Assert.Throws<ArgumentException>("column", () => layout.Field(Col.Named<string>("year"), 5, 2));
        Assert.Throws<ArgumentException>("column", () => layout.OverlappingField(s_year, 5, 2));
    }

    [Fact]
    public void OnlyTheLayoutSaysWhereAFieldIs()
    {
        Assert.Throws<ArgumentException>("column", () => s_empty.Field(s_age.From(0), 1, 2));
        Assert.Throws<ArgumentException>("column", () => s_empty.Field(s_age.From("years"), 1, 2));
    }

    [Fact]
    public void AMissingTextMustFitInItsField()
    {
        _ = s_empty.Field(s_age, 1, 2, "99", "", "  9");
        var error = Assert.Throws<ArgumentException>("missing", () => s_empty.Field(s_age, 1, 2, "99", "999"));
        Assert.StartsWith("The missing text '999' does not fit in the 2 positions of field 'age'.", error.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("missing", () => s_empty.Field(s_age, 1, 2, [null!]));
    }

    [Fact]
    public void AddingAFieldLeavesTheOriginalLayoutAsItWas()
    {
        _ = s_empty.Field(s_year, 1, 4);
        using var input = new MemoryStream();
        Assert.Throws<ArgumentException>("layout", () => FixedWidthFrames.ReadFrame(input, s_empty));
        Assert.Equal(10, s_empty.RecordLength);
        Assert.True(s_empty.HasLineEndings);
    }
}
