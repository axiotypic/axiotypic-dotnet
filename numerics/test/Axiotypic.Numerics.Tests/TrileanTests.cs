// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class TrileanTests
{
    public static IEnumerable<object[]> BoolToTrileanData()
    {
        yield return new object[] { true, Trilean.True };
        yield return new object[] { false, Trilean.False };
    }

    [Fact]
    public void DefaultValueIsUnknown()
    {
        Assert.Equal(Trilean.Na, default);
    }

    [Theory]
    [MemberData(nameof(BoolToTrileanData))]
    public void ImplicitBoolConversion_CreatesExpectedTrilean(bool input, Trilean expected)
    {
        Trilean t = input;
        Assert.False(t.IsNa);
        Assert.True(t.IsTrue == input);
        Assert.True(t.IsFalse == !input);
        Assert.True(t.IsTrue || t.IsFalse);
        Assert.True(t == expected);
        Assert.True(t.TernaryEquals(expected).IsTrue);
        Assert.Equal(expected, t);
    }

    [Fact]
    public void ImplicitNullableBoolConversion_ToUnknown()
    {
        bool? n = null;
        Trilean t = n;
        Assert.True(t.IsNa);
    }

    [Fact]
    public void ToNullableBoolean_ReturnsExpected()
    {
        Assert.True(Trilean.True.ToNullableBoolean());
        Assert.False(Trilean.False.ToNullableBoolean());
        Assert.Null(Trilean.Na.ToNullableBoolean());
    }

    [Fact]
    public void ToBoolean_ThrowsOnUnknown()
    {
        _ = Assert.Throws<NaValueException>(() => Trilean.Na.ToBoolean());
    }

    [Theory]
    [InlineData(1, "True")]
    [InlineData(0, "False")]
    [InlineData(2, "Unknown")]
    public void ToString_ReturnsExpected(byte value, string expected)
    {
        var t = Trilean.FromUnsignedNumber(value);
        Assert.Equal(expected, t.ToString());
    }

    /*
    If either operand is F → result F.
    Else if both operands are T → result T.
    Otherwise (the mixed / unknown cases) → result U.
     */
    [Theory]
    [InlineData(0, 0, 0)] // F AND F -> F
    [InlineData(0, 2, 0)] // F AND U -> F
    [InlineData(0, 1, 0)] // F AND T -> F
    [InlineData(2, 0, 0)] // U AND F -> F
    [InlineData(2, 2, 2)] // U AND U -> U
    [InlineData(2, 1, 2)] // U AND T -> U
    [InlineData(1, 0, 0)] // T AND F -> F
    [InlineData(1, 2, 2)] // T AND U -> U
    [InlineData(1, 1, 1)] // T AND T -> T
    public void LogicalAnd(byte leftVal, byte rightVal, byte expectedVal)
    {
        var left = Trilean.FromUnsignedNumber(leftVal);
        var right = Trilean.FromUnsignedNumber(rightVal);
        var result = left & right;
        Assert.Equal(expectedVal, result.ToUnsignedNumber<byte>());
    }

    /*
    If either operand is T → result T.
    Else if both operands are F → result F.
    Otherwise (the mixed / unknown cases) → result U.
     */
    [Theory]
    [InlineData(0, 0, 0)] // F OR F -> F
    [InlineData(0, 2, 2)] // F OR U -> U
    [InlineData(0, 1, 1)] // F OR T -> T
    [InlineData(2, 0, 2)] // U OR F -> U
    [InlineData(2, 2, 2)] // U OR U -> U
    [InlineData(2, 1, 1)] // U OR T -> T
    [InlineData(1, 0, 1)] // T OR F -> T
    [InlineData(1, 2, 1)] // T OR U -> T
    [InlineData(1, 1, 1)] // T OR T -> T
    public void LogicalOr(byte leftVal, byte rightVal, byte expectedVal)
    {
        var left = Trilean.FromUnsignedNumber(leftVal);
        var right = Trilean.FromUnsignedNumber(rightVal);
        var result = left | right;
        Assert.Equal(expectedVal, result.ToUnsignedNumber<byte>());
    }

    [Theory]
    [InlineData(0, 0, 0)] // F XOR F -> F
    [InlineData(0, 2, 2)] // F XOR U -> U
    [InlineData(0, 1, 1)] // F XOR T -> T
    [InlineData(2, 0, 2)] // U XOR F -> U
    [InlineData(2, 2, 2)] // U XOR U -> U
    [InlineData(2, 1, 2)] // U XOR T -> U
    [InlineData(1, 0, 1)] // T XOR F -> T
    [InlineData(1, 2, 2)] // T XOR U -> U
    [InlineData(1, 1, 0)] // T XOR T -> F
    public void LogicalXor(byte leftVal, byte rightVal, byte expectedVal)
    {
        var left = Trilean.FromUnsignedNumber(leftVal);
        var right = Trilean.FromUnsignedNumber(rightVal);
        var result = left ^ right;
        Assert.Equal(expectedVal, result.ToUnsignedNumber<byte>());
    }

    [Fact]
    public void Equals_SameValues_ReturnsTrue()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.True;
        Assert.True(t1.Equals(t2));
    }

    [Fact]
    public void Equals_DifferentValues_ReturnsFalse()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.False;
        Assert.False(t1.Equals(t2));
    }

    [Fact]
    public void Equals_NaValue_ReturnsFalse()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.Na;
        Assert.False(t1.Equals(t2));
    }

    [Fact]
    public void Equals_ComparesNaAsAValueAndAcceptsABoolean()
    {
        Assert.True(Trilean.Na.Equals(Trilean.Na));
        Assert.False(Trilean.Na.Equals(Trilean.False));
        Assert.True(Trilean.True.Equals(true));
        Assert.False(Trilean.False.Equals(true));
        Assert.False(Trilean.Na.Equals(false));
    }

    [Fact]
    public void Equals_BetweenTrileans_DoesNotAllocate()
    {
        Trilean[] values = [Trilean.True, Trilean.False, Trilean.Na];
        var equal = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 300; i++)
        {
            if (values[i % 3].Equals(Trilean.Na))
            {
                equal++;
            }
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(100, equal);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void EqualAndNotNa_BothTrue_ReturnsTrue()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.True;
        Assert.True(t1.EqualAndNotNa(t2));
    }

    [Fact]
    public void EqualAndNotNa_OneNa_ReturnsFalse()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.Na;
        Assert.False(t1.EqualAndNotNa(t2));
    }

    [Fact]
    public void EqualOrBothNa_BothNa_ReturnsTrue()
    {
        var t1 = Trilean.Na;
        var t2 = Trilean.Na;
        Assert.True(t1.EqualOrBothNa(t2));
    }

    [Fact]
    public void EqualOrBothNa_OneNa_ReturnsFalse()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.Na;
        Assert.False(t1.EqualOrBothNa(t2));
    }

    [Fact]
    public void EqualOrEitherNa_OneNa_ReturnsTrue()
    {
        var t1 = Trilean.True;
        var t2 = Trilean.Na;
        Assert.True(t1.EqualOrEitherNa(t2));
    }

    [Fact]
    public void EqualOrEitherNa_BothFalse_ReturnsTrue()
    {
        var t1 = Trilean.False;
        var t2 = Trilean.False;
        Assert.True(t1.EqualOrEitherNa(t2));
    }

    [Fact]
    public void LogicalNot_True_ReturnsFalse()
    {
        var t = Trilean.True;
        var result = Trilean.LogicalNot(t);
        Assert.True(result.IsFalse);
    }

    [Fact]
    public void LogicalNot_Na_ReturnsNa()
    {
        var t = Trilean.Na;
        var result = Trilean.LogicalNot(t);
        Assert.True(result.IsNa);
    }

    [Fact]
    public void FromBoolean_NullableTrue_ReturnsTrue()
    {
        bool? value = true;
        var t = Trilean.FromBoolean(value);
        Assert.True(t.IsTrue);
    }

    [Fact]
    public void FromBoolean_NullableFalse_ReturnsFalse()
    {
        bool? value = false;
        var t = Trilean.FromBoolean(value);
        Assert.True(t.IsFalse);
    }

    [Fact]
    public void FromBoolean_NullableNull_ReturnsNa()
    {
        bool? value = null;
        var t = Trilean.FromBoolean(value);
        Assert.True(t.IsNa);
    }

    [Fact]
    public void ToSignedNumber_True_ReturnsOne()
    {
        var t = Trilean.True;
        var result = t.ToSignedNumber<int>();
        Assert.Equal(1, result);
    }

    [Fact]
    public void ToSignedNumber_Na_ReturnsNegativeOne()
    {
        var t = Trilean.Na;
        var result = t.ToSignedNumber<int>();
        Assert.Equal(-1, result);
    }

    [Fact]
    public void ToUnsignedNumber_Na_ReturnsTwo()
    {
        var t = Trilean.Na;
        var result = t.ToUnsignedNumber<byte>();
        Assert.Equal(2, result);
    }

    [Fact]
    public void ToSignedInteger_True_ReturnsOne()
    {
        Assert.Equal((sbyte)1, Trilean.True.ToSignedInteger());
    }

    [Fact]
    public void ToSignedInteger_False_ReturnsZero()
    {
        Assert.Equal((sbyte)0, Trilean.False.ToSignedInteger());
    }

    [Fact]
    public void ToSignedInteger_Na_ReturnsNegativeOne()
    {
        Assert.Equal((sbyte)-1, Trilean.Na.ToSignedInteger());
    }

    [Fact]
    public void Parse_TrueString_ReturnsTrue()
    {
        var t = Trilean.Parse("True", null);
        Assert.True(t.IsTrue);
    }

    [Fact]
    public void Parse_UnknownString_ReturnsNa()
    {
        var t = Trilean.Parse("Unknown", null);
        Assert.True(t.IsNa);
    }

    [Fact]
    public void TryParse_InvalidString_ReturnsFalse()
    {
        var success = Trilean.TryParse("Invalid", null, out var result);
        Assert.False(success);
        Assert.True(result.IsNa);
    }

    [Fact]
    public void TryParse_EmptyString_ReturnsNa()
    {
        var success = Trilean.TryParse("", null, out var result);
        Assert.True(success);
        Assert.True(result.IsNa);
    }

    [Fact]
    public void Parse_NullString_ReturnsNa()
    {
        var t = Trilean.Parse("Null", null);
        Assert.True(t.IsNa);
    }

    [Fact]
    public void EqualityOperator_BothNa_ReturnsTrue()
    {
        var left = Trilean.Na;
        var right = Trilean.Na;
        Assert.True(left == right);
        Assert.False(left != right);
    }

    [Fact]
    public void EqualityOperator_NaAndTrue_ReturnsFalse()
    {
        var left = Trilean.Na;
        var right = Trilean.True;
        Assert.False(left == right);
        Assert.True(left != right);
    }

    [Fact]
    public void EqualityOperator_TrueAndTrue_ReturnsTrue()
    {
        var left = Trilean.True;
        var right = Trilean.True;
        Assert.True(left == right);
        Assert.False(left != right);
    }

    [Fact]
    public void TernaryEquals_Static_NaAndTrue_ReturnsNa()
    {
        Assert.True(Trilean.TernaryEquals(Trilean.Na, Trilean.True).IsNa);
    }

    [Fact]
    public void TernaryEquals_Static_TrueAndTrue_ReturnsTrue()
    {
        Assert.True(Trilean.TernaryEquals(Trilean.True, Trilean.True).IsTrue);
    }

    [Fact]
    public void TernaryEquals_Static_TrueAndFalse_ReturnsFalse()
    {
        Assert.True(Trilean.TernaryEquals(Trilean.True, Trilean.False).IsFalse);
    }

    [Fact]
    public void INaValue_Value_Na_ThrowsNaValueException()
    {
        INaValue naValue = Trilean.Na;
        _ = Assert.Throws<NaValueException>(() => naValue.Value);
    }

    [Fact]
    public void INaValue_Value_True_ReturnsTrue()
    {
        INaValue naValue = Trilean.True;
        var value = (Trilean)naValue.Value;
        Assert.True(value.IsTrue);
    }

    [Fact]
    public void INaValue_Value_False_ReturnsFalse()
    {
        INaValue naValue = Trilean.False;
        var value = (Trilean)naValue.Value;
        Assert.True(value.IsFalse);
    }

    [Fact]
    public void TryParse_NullString_ReturnsFalse()
    {
        var success = Trilean.TryParse(null, null, out _);
        Assert.False(success);
    }

    [Fact]
    public void Parse_NullString_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => Trilean.Parse(null!, null));
    }

    [Fact]
    public void Deconstruct_NullableBool_True()
    {
        Trilean.True.Deconstruct(out var value);
        Assert.True(value);
    }

    [Fact]
    public void Deconstruct_NullableBool_False()
    {
        Trilean.False.Deconstruct(out var value);
        Assert.False(value);
    }

    [Fact]
    public void Deconstruct_NullableBool_Na()
    {
        Trilean.Na.Deconstruct(out var value);
        Assert.Null(value);
    }

    [Fact]
    public void GetHashCode_TrueAndFalseDiffer()
    {
        Assert.NotEqual(Trilean.True.GetHashCode(), Trilean.False.GetHashCode());
        Assert.NotEqual(Trilean.True.GetHashCode(), Trilean.Na.GetHashCode());
    }

    [Fact]
    public void GetHashCode_SameValueSameHash()
    {
        Assert.Equal(Trilean.True.GetHashCode(), Trilean.True.GetHashCode());
    }

    [Fact]
    public void ToSqlBoolean_RoundTrips()
    {
        Assert.Equal(System.Data.SqlTypes.SqlBoolean.True, Trilean.True.ToSqlBoolean());
        Assert.Equal(System.Data.SqlTypes.SqlBoolean.False, Trilean.False.ToSqlBoolean());
        Assert.Equal(System.Data.SqlTypes.SqlBoolean.Null, Trilean.Na.ToSqlBoolean());
    }

    [Fact]
    public void ImplicitToSqlBoolean_RoundTrips()
    {
        System.Data.SqlTypes.SqlBoolean t = Trilean.True;
        System.Data.SqlTypes.SqlBoolean f = Trilean.False;
        System.Data.SqlTypes.SqlBoolean n = Trilean.Na;
        Assert.True(t.IsTrue);
        Assert.True(f.IsFalse);
        Assert.True(n.IsNull);
    }

    [Fact]
    public void ImplicitToNullableBool_RoundTrips()
    {
        bool? t = Trilean.True;
        bool? f = Trilean.False;
        bool? n = Trilean.Na;
        Assert.True(t);
        Assert.False(f);
        Assert.Null(n);
    }

    [Fact]
    public void ExplicitToBool_RoundTrips()
    {
        Assert.True((bool)Trilean.True);
        Assert.False((bool)Trilean.False);
        _ = Assert.Throws<NaValueException>(() => (bool)Trilean.Na);
    }

    [Fact]
    public void TryFormat_OneArg_WritesValue()
    {
        Span<char> buffer = stackalloc char[16];
        Assert.True(Trilean.True.TryFormat(buffer, out var written));
        Assert.Equal("True", new string(buffer[..written]));
    }

    [Fact]
    public void TryFormat_FourArgs_WritesValue()
    {
        Span<char> buffer = stackalloc char[16];
        Assert.True(Trilean.False.TryFormat(buffer, out var written, default, null));
        Assert.Equal("False", new string(buffer[..written]));
    }

    [Fact]
    public void TryFormat_TooSmall_ReturnsFalse()
    {
        Span<char> buffer = stackalloc char[2];
        Assert.False(Trilean.False.TryFormat(buffer, out var written, default, null));
        Assert.Equal(0, written);
    }

    [Fact]
    public void FromSignedNumber_OutOfRange_Throws()
    {
        _ = Assert.Throws<InvalidOperationException>(() => Trilean.FromSignedNumber(7));
    }

    [Fact]
    public void FromUnsignedNumber_OutOfRange_Throws()
    {
        _ = Assert.Throws<InvalidOperationException>(() => Trilean.FromUnsignedNumber<byte>(7));
    }

    [Fact]
    public void FromInt16_RoundTrips()
    {
        Assert.True(Trilean.FromInt16(1).IsTrue);
        Assert.True(Trilean.FromInt16(0).IsFalse);
        Assert.True(Trilean.FromInt16(-1).IsNa);
    }

    [Fact]
    public void FromInt32_RoundTrips()
    {
        Assert.True(Trilean.FromInt32(1).IsTrue);
        Assert.True(Trilean.FromInt32(0).IsFalse);
        Assert.True(Trilean.FromInt32(-1).IsNa);
    }

    [Fact]
    public void FromInt64_RoundTrips()
    {
        Assert.True(Trilean.FromInt64(1).IsTrue);
        Assert.True(Trilean.FromInt64(0).IsFalse);
        Assert.True(Trilean.FromInt64(-1).IsNa);
    }

    [Fact]
    public void FromInteger_SByte_RoundTrips()
    {
        Assert.True(Trilean.FromInteger(1).IsTrue);
        Assert.True(Trilean.FromInteger(0).IsFalse);
        Assert.True(Trilean.FromInteger(-1).IsNa);
    }

    [Fact]
    public void FromSignedNumber_NullableInt_RoundTrips()
    {
        int? one = 1;
        int? nul = null;
        Assert.True(Trilean.FromSignedNumber(one).IsTrue);
        Assert.True(Trilean.FromSignedNumber(nul).IsNa);
    }

    [Fact]
    public void FromUnsignedNumber_NullableByte_RoundTrips()
    {
        byte? two = 2;
        byte? nul = null;
        Assert.True(Trilean.FromUnsignedNumber(two).IsNa);
        Assert.True(Trilean.FromUnsignedNumber(nul).IsNa);
    }

    [Fact]
    public void Equals_TrileanAndBool_TrueWhenSame()
    {
        Assert.True(Trilean.Equals(Trilean.True, true));
        Assert.True(Trilean.Equals(Trilean.False, false));
        Assert.False(Trilean.Equals(Trilean.True, false));
        Assert.False(Trilean.Equals(Trilean.Na, false));
    }

    [Fact]
    public void Equals_TrileanBool_Operators()
    {
        Assert.True(Trilean.True == true);
        Assert.False(Trilean.True != true);
        Assert.True(true == Trilean.True);
        Assert.False(true != Trilean.True);
        Assert.True(Trilean.Na != true);
        Assert.True(false != Trilean.True);
    }

    [Fact]
    public void Equals_BoxedTrilean_True()
    {
        object boxed = Trilean.True;
        Assert.True(Trilean.True.Equals(boxed));
    }

    [Fact]
    public void Equals_BoxedNonTrilean_False()
    {
        Assert.False(Trilean.True.Equals("True"));
    }

    [Fact]
    public void OperatorNot_NegatesValue()
    {
        Assert.True((!Trilean.True).IsFalse);
        Assert.True((!Trilean.False).IsTrue);
        Assert.True((!Trilean.Na).IsNa);
    }

    [Fact]
    public void TryParse_FalseString_ReturnsFalse()
    {
        Assert.True(Trilean.TryParse("False".AsSpan(), null, out var result));
        Assert.True(result.IsFalse);
    }

    [Fact]
    public void INaValue_HasValue_ReturnsExpected()
    {
        Assert.True(((INaValue)Trilean.True).HasValue);
        Assert.True(((INaValue)Trilean.False).HasValue);
        Assert.False(((INaValue)Trilean.Na).HasValue);
    }
}
