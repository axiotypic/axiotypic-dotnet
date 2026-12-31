// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Reflection;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// The element types a series can hold. The <c>IEquatable&lt;T&gt;</c> constraint cannot list the
/// tagged types, so <see cref="Series{T}.IsSupported"/> reports them, and every creation path
/// refuses any other type before it allocates or copies.
/// </summary>
public sealed class SeriesElementTypeTests
{
    // Far beyond the largest array .NET can allocate, so a path that allocated before checking
    // the type would fail with OutOfMemoryException and not ArgumentException.
    private const int TooLargeToAllocate = int.MaxValue;

    private static bool IsSupported(Type seriesDefinition, Type elementType)
    {
        var property = seriesDefinition.MakeGenericType(elementType)
            .GetProperty("IsSupported", BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(property);
        return (bool)property.GetValue(null)!;
    }

    public static TheoryData<SeriesDataType> DataTypes()
    {
        return [.. Enum.GetValues<SeriesDataType>()];
    }

    [Theory]
    [MemberData(nameof(DataTypes))]
    public void IsSupported_IsTrueForTheTypeOfEveryTag(SeriesDataType dataType)
    {
        var elementType = Series.GetType(dataType);

        Assert.True(IsSupported(typeof(Series<>), elementType));
        Assert.True(IsSupported(typeof(ReadOnlySeries<>), elementType));
    }

    [Fact]
    public void EveryTagHasAType()
    {
        Assert.Equal(42, Enum.GetValues<SeriesDataType>().Length);
        Assert.All(Enum.GetValues<SeriesDataType>(), t => Assert.True(Series.TryGetType(t, out _)));
    }

    [Theory]
    [InlineData(typeof(Guid))]
    [InlineData(typeof(TimeOnly))]
    [InlineData(typeof(TimeSpan))]
    [InlineData(typeof(Complex))]
    [InlineData(typeof(BigInteger))]
    [InlineData(typeof(nint))]
    [InlineData(typeof(NaValue<Guid>))]
    [InlineData(typeof(NaInt<nint>))]
    public void IsSupported_IsFalseForATypeWithoutATag(Type elementType)
    {
        Assert.False(IsSupported(typeof(Series<>), elementType));
        Assert.False(IsSupported(typeof(ReadOnlySeries<>), elementType));
        Assert.False(Series.TryGetDataType(elementType, out _));
    }

    [Fact]
    public void IsSupported_AgreesWithGetDataType()
    {
        Assert.True(Series<int>.IsSupported);
        Assert.True(ReadOnlySeries<NaValue<string>>.IsSupported);
        Assert.Equal(SeriesDataType.Int32, Series.GetDataType<int>());
        Assert.Equal(SeriesDataType.NaString, Series.GetDataType<NaValue<string>>());

        Assert.False(Series<nint>.IsSupported);
        _ = Assert.Throws<ArgumentException>(() => Series.GetDataType<nint>());
    }

    [Fact]
    public void TheErrorNamesTheTypeAndTheCheck()
    {
        var exception = Assert.Throws<ArgumentException>(() => new Series<nint>(1));

        Assert.Contains("System.IntPtr", exception.Message, StringComparison.Ordinal);
        Assert.Contains("IsSupported", exception.Message, StringComparison.Ordinal);
        Assert.Contains("42", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CreationPaths_RefuseAnUnsupportedType_BeforeAllocating()
    {
        _ = Assert.Throws<ArgumentException>(() => new Series<nint>(TooLargeToAllocate));
        _ = Assert.Throws<ArgumentException>(() => Series.Create<nint>(TooLargeToAllocate));
        _ = Assert.Throws<ArgumentException>(() => Series.Create(TooLargeToAllocate, (nint)1));
        _ = Assert.Throws<ArgumentException>(() => Series.CreateZeroes<nint>(TooLargeToAllocate));
        _ = Assert.Throws<ArgumentException>(() => Series.CreateOnes<nint>(TooLargeToAllocate));
        _ = Assert.Throws<ArgumentException>(() => Series.CreateUninitialized<nint>(TooLargeToAllocate));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(TooLargeToAllocate, Guid.Empty));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.CreateZeroes<nint>(TooLargeToAllocate));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.CreateOnes<nint>(TooLargeToAllocate));
    }

    [Fact]
    public void CreationPaths_RefuseAnUnsupportedType_BeforeCopying()
    {
        // A span cannot show whether it was copied, so these show only that the copying paths
        // throw the same exception as the others.
        nint[] values = [1, 2];

        _ = Assert.Throws<ArgumentException>(() => Series.Create(new ReadOnlySpan<nint>(values)));
        _ = Assert.Throws<ArgumentException>(() => Series.Create(new ReadOnlySpan<nint>(values), "named"));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(new ReadOnlySpan<nint>(values)));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(new ReadOnlySpan<nint>(values), "named"));
    }

    [Fact]
    public void ElementwiseOperations_RejectAnUnsupportedResultTypeBeforeCalculation()
    {
        // An external series may hold a type that a Series<T> result cannot hold.
        var values = new CoverageJsonCustomSeries<nint>(SeriesDataType.Int64, isNumeric: true, isNullable: false, nint.MinValue);
        var zero = new CoverageJsonCustomSeries<nint>(SeriesDataType.Int64, isNumeric: true, isNullable: false, 0);

        _ = Assert.Throws<ArgumentException>(() => values.Abs());
        _ = Assert.Throws<ArgumentException>(() => values.Divide((nint)0));
        _ = Assert.Throws<ArgumentException>(() => values.Divide(zero));
        Assert.True(values.LessThan(zero)[0]);
    }

    [Fact]
    public void EmptyReadOnlySeries_OfAnUnsupportedType_ThrowsTheSameException()
    {
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries<nint>.Empty);
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(ReadOnlySpan<nint>.Empty));
    }

    [Fact]
    public void ANegativeLength_OfASupportedType_IsStillAnOutOfRangeError()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Series<int>(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create<int>(-1));
    }
}
