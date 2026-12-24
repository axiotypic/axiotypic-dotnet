// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class NaScalarsHelperTests
{
    [Theory]
    [InlineData(typeof(byte), false)]
    [InlineData(typeof(sbyte), false)]
    [InlineData(typeof(short), false)]
    [InlineData(typeof(ushort), false)]
    [InlineData(typeof(int), false)]
    [InlineData(typeof(uint), false)]
    [InlineData(typeof(long), false)]
    [InlineData(typeof(ulong), false)]
    [InlineData(typeof(Int128), false)]
    [InlineData(typeof(UInt128), false)]
    [InlineData(typeof(Half), true)]
    [InlineData(typeof(float), true)]
    [InlineData(typeof(double), true)]
    [InlineData(typeof(decimal), false)]
    [InlineData(typeof(DateTime64), false)]
    [InlineData(typeof(NaInt<byte>), false)]
    [InlineData(typeof(NaInt<int>), false)]
    [InlineData(typeof(NaInt<ulong>), false)]
    [InlineData(typeof(NaInt<DateTime64>), false)]
    [InlineData(typeof(NaFloat<Half>), false)]
    [InlineData(typeof(NaFloat<float>), false)]
    [InlineData(typeof(NaFloat<double>), false)]
    [InlineData(typeof(string), false)]
    [InlineData(typeof(bool), false)]
    [InlineData(typeof(DateTime), false)]
    [InlineData(typeof(Trilean), false)]
    [InlineData(typeof(NaValue<int>), false)]
    [InlineData(typeof(object), false)]
    public void TypeClassification_RecognizesTheKnownTypes(
        Type type,
        bool isFloatingPointIeee754)
    {
        Assert.Equal(isFloatingPointIeee754, NumericsNumberHelper.IsKnownFloatingPointIeee754Type(type));
    }

    [Fact]
    public void TypeClassification_GenericOverloads_MatchTheTypeOverloads()
    {
        Assert.True(NumericsNumberHelper.IsKnownFloatingPointIeee754Type<Half>());
        Assert.True(NumericsNumberHelper.IsKnownFloatingPointIeee754Type<float>());
        Assert.False(NumericsNumberHelper.IsKnownFloatingPointIeee754Type<decimal>());
    }

    [Fact]
    public void TypeClassification_OfExactConversionToDouble_DependsOnMoreThanTheSize()
    {
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<sbyte>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<char>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<int>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<uint>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<NaInt<int>>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<Half>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<float>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<double>());
        Assert.True(NumericsNumberHelper.ConvertsExactlyToDouble<NaFloat<double>>());

        // These have four bytes too.
        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<Decimal32>());
        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<NaFloat<Decimal32>>());

        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<long>());
        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<decimal>());
        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<Decimal64>());
        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<NaFloat<Decimal64>>());
        Assert.False(NumericsNumberHelper.ConvertsExactlyToDouble<Decimal128>());
    }

    [Fact]
    public void TypeClassification_NullType_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => NumericsNumberHelper.IsKnownFloatingPointIeee754Type(null!));
    }

    [Fact]
    public void CheckedConversions_InRange_ReturnTheValue()
    {
        Assert.Equal(42, 42L.ToInt32Checked());
        Assert.Equal(-42, (-42.9).ToInt32Checked());
        Assert.Equal(42u, 42.ToUInt32Checked());
        Assert.Equal(uint.MaxValue, ((long)uint.MaxValue).ToUInt32Checked());
        Assert.Equal(42L, 42.9.ToInt64Checked());
        Assert.Equal(long.MinValue, ((Int128)long.MinValue).ToInt64Checked());
        Assert.Equal(42UL, 42.ToUInt64Checked());
        Assert.Equal(ulong.MaxValue, ((UInt128)ulong.MaxValue).ToUInt64Checked());
    }

    [Fact]
    public void Conversions_FromNaScalars_UseTheUnderlyingValue()
    {
        NaInt<int> fortyTwo = 42;
        NaFloat<double> fraction = 42.9;

        Assert.Equal(42, fortyTwo.ToInt32Checked());
        Assert.Equal(42u, fortyTwo.ToUInt32Saturating());
        Assert.Equal(42L, fortyTwo.ToInt64Truncating());
        Assert.Equal(42UL, fortyTwo.ToUInt64Checked());
        Assert.Equal(42, fraction.ToInt32Truncating());
        Assert.Equal(42L, fraction.ToInt64Checked());
        Assert.Equal(42, new DateTime64(42).ToInt32Checked());
    }

    [Fact]
    public void Conversions_FromNa_ThrowCheckedAndAreZeroOtherwise()
    {
        var naInt = NaInt<int>.Na;
        var naFloat = NaFloat<double>.Na;

        _ = Assert.Throws<OverflowException>(() => naInt.ToInt32Checked());
        _ = Assert.Throws<OverflowException>(() => naInt.ToUInt64Checked());
        _ = Assert.Throws<OverflowException>(() => naFloat.ToInt64Checked());
        _ = Assert.Throws<OverflowException>(() => naFloat.ToUInt32Checked());
        Assert.Equal(0, naInt.ToInt32Saturating());
        Assert.Equal(0u, naInt.ToUInt32Truncating());
        Assert.Equal(0L, naFloat.ToInt64Saturating());
        Assert.Equal(0UL, naFloat.ToUInt64Truncating());
    }

    [Fact]
    public void Sum_EmptySequence_IsZero()
    {
        var sum = NaNumberPrimitives.Sum(ReadOnlySpan<NaInt<int>>.Empty);

        Assert.False(sum.IsNa);
        Assert.Equal(0, (int)sum);
    }

    [Fact]
    public void Sum_SingleElement_IsThatElement()
    {
        NaInt<int>[] value = [42];
        NaInt<int>[] na = [NaInt<int>.Na];

        Assert.Equal(42, (int)NaNumberPrimitives.Sum<int>(value));
        Assert.True(NaNumberPrimitives.Sum<int>(na).IsNa);
    }

    [Theory]
    [InlineData((byte)1)]
    [InlineData((sbyte)1)]
    [InlineData((short)1)]
    [InlineData((ushort)1)]
    [InlineData(1)]
    [InlineData(1u)]
    [InlineData(1L)]
    [InlineData(1UL)]
    public void SumAndAdd_ForEveryUnderlyingType_AddValuesAndPropagateNa<T>(T one)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var two = one + one;
        var three = two + one;
        NaInt<T>[] x = [one, two, three, one];
        NaInt<T>[] y = [three, three, NaInt<T>.Na, two];
        var destination = new NaInt<T>[4];

        Assert.Equal(three + three + one, (T)NaNumberPrimitives.Sum<T>(x));
        Assert.True(NaNumberPrimitives.Sum<T>(y).IsNa);

        NaNumberPrimitives.Add<T>(x, y, destination);

        Assert.Equal(three + one, (T)destination[0]);
        Assert.Equal(three + two, (T)destination[1]);
        Assert.True(destination[2].IsNa);
        Assert.Equal(three, (T)destination[3]);

        NaNumberPrimitives.Add<T>(x, x, destination);

        Assert.Equal(two, (T)destination[0]);
        Assert.Equal(two + two, (T)destination[1]);
        Assert.Equal(three + three, (T)destination[2]);
        Assert.Equal(two, (T)destination[3]);
    }

    [Fact]
    public void SumAndAdd_PastTheUnderlyingRange_WrapAndThrowOnlyOnTheSentinel()
    {
        NaInt<byte>[] wrapping = [(byte)100, (byte)100, (byte)100];
        NaInt<byte>[] ontoSentinel = [(byte)200, (byte)55];
        NaInt<byte>[] x = [(byte)50, (byte)60];
        NaInt<byte>[] y = [(byte)250, (byte)200];
        NaInt<byte>[] fiftyFive = [(byte)55, (byte)55];
        var destination = new NaInt<byte>[2];

        Assert.Equal((byte)44, (byte)NaNumberPrimitives.Sum<byte>(wrapping));
        _ = Assert.Throws<OverflowException>(() => NaNumberPrimitives.Sum<byte>(ontoSentinel));

        NaNumberPrimitives.Add<byte>(x, y, destination);
        Assert.Equal((byte)44, (byte)destination[0]);
        Assert.Equal((byte)4, (byte)destination[1]);

        _ = Assert.Throws<OverflowException>(() => NaNumberPrimitives.Add<byte>(y, fiftyFive, destination));
    }

    [Fact]
    public void Add_OfAnyLength_AgreesWithTheOperator()
    {
        for (var length = 0; length <= 70; length++)
        {
            AssertAgrees(length, static i => (sbyte)(i * 37));
            AssertAgrees(length, static i => (ushort)(i * 9001));
            AssertAgrees(length, static i => i * 715827883);
            AssertAgrees(length, static i => i * 6148914691236517205L);
            AssertAgrees(length, static i => (Int128)i);
        }

        static void AssertAgrees<T>(int length, Func<int, T> create)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            var x = new NaInt<T>[length];
            var y = new NaInt<T>[length];
            var expected = new NaInt<T>[length];
            for (var i = 0; i < length; i++)
            {
                x[i] = i % 5 == 4 ? NaInt<T>.Na : Avoid(create(i));
                y[i] = i % 7 == 2 ? NaInt<T>.Na : Avoid(create(3 * i + 1));
                if (!x[i].IsNa && !y[i].IsNa && (T)x[i] + (T)y[i] == NaInt<T>.Sentinel)
                {
                    y[i] = NaInt<T>.Na;
                }

                expected[i] = x[i] + y[i];
            }

            var destination = new NaInt<T>[length];
            NaNumberPrimitives.Add<T>(x, y, destination);
            Assert.Equal(expected, destination);

            // The destination can be an input.
            NaNumberPrimitives.Add<T>(x, y, x);
            Assert.Equal(expected, x);
        }

        static T Avoid<T>(T value)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T> => value == T.MaxValue ? T.Zero : value;
    }

    [Fact]
    public void Add_OntoTheSentinelAtAnyPosition_NamesTheIndex()
    {
        for (var length = 1; length <= 40; length++)
        {
            for (var position = 0; position < length; position++)
            {
                var x = new NaInt<int>[length];
                x[position] = NaInt<int>.MaxValue;
                var y = new NaInt<int>[length];
                y[position] = 1;

                var exception = Assert.Throws<OverflowException>(() => NaNumberPrimitives.Add<int>(x, y, x));
                Assert.Contains($"at index {position} ", exception.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Add_SpansOfDifferentLengths_ThrowsNumericsArgumentException()
    {
        NaInt<int>[] two = [1, 2];
        NaInt<int>[] three = [1, 2, 3];

        _ = Assert.Throws<NumericsArgumentException>(() => NaNumberPrimitives.Add<int>(two, three, new NaInt<int>[2]));
        _ = Assert.Throws<NumericsArgumentException>(() => NaNumberPrimitives.Add<int>(two, two, new NaInt<int>[3]));
    }

    [Fact]
    public void MemoryEnumerator_EnumeratesByReferenceAndResets()
    {
        int[] array = [1, 2, 3];
        Memory<int> memory = array;

        var enumerator = memory.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(2, enumerator.Current);
        enumerator.Current = 20;

        enumerator.Reset();
        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(20, enumerator.Current);
        Assert.True(enumerator.MoveNext());
        Assert.Equal(3, enumerator.Current);
        Assert.False(enumerator.MoveNext());

        foreach (ref var item in memory)
        {
            item *= 2;
        }

        int[] expected = [2, 40, 6];
        Assert.Equal(expected, array);
    }

    [Fact]
    public void ReadOnlyMemoryEnumerator_EnumeratesAndResets()
    {
        int[] array = [1, 2, 3];
        ReadOnlyMemory<int> memory = array;

        var enumerator = memory.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        Assert.True(enumerator.MoveNext());
        Assert.Equal(2, enumerator.Current);

        enumerator.Reset();
        Assert.True(enumerator.MoveNext());
        Assert.Equal(1, enumerator.Current);

        var sum = 0;

        foreach (var item in memory)
        {
            sum += item;
        }

        Assert.Equal(6, sum);
        Assert.False(ReadOnlyMemory<int>.Empty.GetEnumerator().MoveNext());
        Assert.False(Memory<int>.Empty.GetEnumerator().MoveNext());
    }
}
