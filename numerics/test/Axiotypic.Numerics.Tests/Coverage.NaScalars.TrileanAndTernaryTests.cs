// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class NaScalarsTrileanAndTernaryTests
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData("True", true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("1", true)]
    [InlineData("False", false)]
    [InlineData("fALSE", false)]
    [InlineData("2", false)]
    [InlineData("Unknown", null)]
    [InlineData("unknown", null)]
    [InlineData("Null", null)]
    [InlineData("NULL", null)]
    [InlineData("0", null)]
    [InlineData("", null)]
    public void ParseAndTryParse_AcceptedText_ReturnTheValueFromEveryOverload(string text, bool? expected)
    {
        Assert.Equal(expected, Trilean.Parse(text, s_invariant).ToNullableBoolean());
        Assert.Equal(expected, Trilean.Parse(text.AsSpan(), s_invariant).ToNullableBoolean());

        Assert.True(Trilean.TryParse(text, s_invariant, out var fromString));
        Assert.Equal(expected, fromString.ToNullableBoolean());
        Assert.True(Trilean.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.Equal(expected, fromSpan.ToNullableBoolean());
    }

    [Theory]
    [InlineData("x")]
    [InlineData("3")]
    [InlineData("-")]
    [InlineData("10")]
    [InlineData("maybe")]
    [InlineData("yes")]
    public void ParseAndTryParse_UnrecognisedText_ThrowFormatExceptionOrReturnFalse(string text)
    {
        var exception = Assert.Throws<FormatException>(() => Trilean.Parse(text, s_invariant));
        Assert.Equal($"Invalid Trilean: {text}", exception.Message);
        exception = Assert.Throws<FormatException>(() => Trilean.Parse(text.AsSpan(), s_invariant));
        Assert.Equal($"Invalid Trilean: {text}", exception.Message);

        Assert.False(Trilean.TryParse(text, s_invariant, out var fromString));
        Assert.True(fromString.IsNa);
        Assert.False(Trilean.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.True(fromSpan.IsNa);
    }

    [Theory]
    [InlineData(true, "True")]
    [InlineData(false, "False")]
    [InlineData(null, "Unknown")]
    public void TryFormatAndToString_WriteTheNameWhateverTheFormatAndCulture(bool? value, string expected)
    {
        Trilean trilean = value;
        var german = CultureInfo.GetCultureInfo("de-DE");
        ArgumentNullException.ThrowIfNull(expected);
        Span<char> exact = stackalloc char[expected.Length];
        Span<char> roomy = stackalloc char[16];
        Span<char> tooSmall = stackalloc char[expected.Length - 1];

        Assert.Equal(expected, trilean.ToString());
        Assert.Equal(expected, trilean.ToString("G", german));
        Assert.Equal(expected, string.Create(german, $"{trilean}"));

        Assert.True(trilean.TryFormat(exact, out var written));
        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, exact.ToString());

        Assert.True(trilean.TryFormat(roomy, out written, "G", german));
        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, roomy[..written].ToString());

        Assert.False(trilean.TryFormat(tooSmall, out written));
        Assert.Equal(0, written);
        Assert.False(trilean.TryFormat(tooSmall, out written, "G", german));
        Assert.Equal(0, written);

        Assert.Equal(trilean, Trilean.Parse(trilean.ToString(), s_invariant));
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(1, null, null)]
    [InlineData(null, 1, null)]
    [InlineData(null, null, null)]
    public void TernaryEquals_NaWrapperOverload_IsNaWhenEitherSideIsNa(int? left, int? right, bool? expected)
    {
        NaInt<int> x = left;
        NaInt<int> y = right;

        Assert.Equal(expected, Ternary.Equals<NaInt<int>, int>(x, y).ToNullableBoolean());
        Assert.Equal(expected, Ternary.Equals(x, y).ToNullableBoolean());
        Assert.Equal(expected, Ternary.Equals(left, right).ToNullableBoolean());
        Assert.Equal(expected, x.TernaryEquals(y).ToNullableBoolean());
    }

    [Theory]
    [InlineData(1, 1, true, true, true)]
    [InlineData(1, 2, false, false, false)]
    [InlineData(1, null, false, false, true)]
    [InlineData(null, 1, false, false, true)]
    [InlineData(null, null, false, true, true)]
    public void EqualityHelpers_ForNullableAndNaValues_Agree(
        int? left,
        int? right,
        bool equalAndNeitherNa,
        bool equalOrBothNa,
        bool equalOrEitherNa)
    {
        NaInt<int> x = left;
        NaInt<int> y = right;
        NaFloat<double> floatX = (double?)left;
        NaFloat<double> floatY = (double?)right;

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(left, right));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(left, right));
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(left, right));

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(x, y));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(x, y));
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(x, y));

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(floatX, floatY));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(floatX, floatY));
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(floatX, floatY));
    }

    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, false, true, true, true)]
    [InlineData(true, null, false, false, true)]
    [InlineData(null, false, false, false, true)]
    [InlineData(null, null, false, true, true)]
    public void EqualityHelpers_ForTrilean_Agree(
        bool? left,
        bool? right,
        bool equalAndNeitherNa,
        bool equalOrBothNa,
        bool equalOrEitherNa)
    {
        Trilean x = left;
        Trilean y = right;

        Assert.Equal(equalAndNeitherNa, Ternary.EqualAndNeitherNa(x, y));
        Assert.Equal(equalAndNeitherNa, x.EqualAndNotNa(y));
        Assert.Equal(equalOrBothNa, Ternary.EqualOrBothNa(x, y));
        Assert.Equal(equalOrBothNa, x.EqualOrBothNa(y));
        Assert.Equal(equalOrBothNa, ((IEquatable<Trilean>)x).Equals(y));
        Assert.Equal(equalOrBothNa, x == y);
        Assert.Equal(!equalOrBothNa, x != y);
        Assert.Equal(equalOrEitherNa, Ternary.EqualOrEitherNa(x, y));
        Assert.Equal(equalOrEitherNa, x.EqualOrEitherNa(y));
    }

    [Fact]
    public void TernaryEquatable_DefaultEqualAndNotNa_IsTrueOnlyForEqualValues()
    {
        ITernaryEquatable<TestNaInt> one = new TestNaInt(1);
        ITernaryEquatable<TestNaInt> na = TestNaInt.Na;

        Assert.True(one.EqualAndNotNa(new TestNaInt(1)));
        Assert.False(one.EqualAndNotNa(new TestNaInt(2)));
        Assert.False(one.EqualAndNotNa(TestNaInt.Na));
        Assert.False(na.EqualAndNotNa(new TestNaInt(1)));
        Assert.False(na.EqualAndNotNa(TestNaInt.Na));
    }

    [Fact]
    public void NaValueInterface_DefaultValue_BoxesTheTypedValue()
    {
        var five = Assert.IsAssignableFrom<INaValue>(new TestNaInt(5));

        Assert.Equal(5, Assert.IsType<int>(five.Value));
    }

    [Fact]
    public void TriNullable_DefaultMembers_ReflectHasValue()
    {
        ITriNullable five = new NaScalarsMissingInt(5);
        ITriNullable missing = NaScalarsMissingInt.Missing;

        Assert.True(five.HasValue);
        Assert.False(five.IsMissing);
        Assert.Equal(5, Assert.IsType<int>(five.Value));

        Assert.False(missing.HasValue);
        Assert.True(missing.IsMissing);
        _ = Assert.Throws<NaValueException>(() => missing.Value);
    }

    [Theory]
    [InlineData(1, 1, true, true)]
    [InlineData(1, 2, false, false)]
    [InlineData(1, null, false, false)]
    [InlineData(null, 1, false, false)]
    [InlineData(null, null, false, true)]
    public void MissingNullable_DefaultEquality_TreatsMissingAsUnequalExceptInEqualOrMissing(
        int? left,
        int? right,
        bool expectedEquals,
        bool expectedEqualOrMissing)
    {
        var x = NaScalarsMissingInt.From(left);
        var y = NaScalarsMissingInt.From(right);

        Assert.Equal(expectedEquals, StaticEquals<NaScalarsMissingInt, int>(x, y));
        Assert.Equal(expectedEquals, OperatorEquals<NaScalarsMissingInt, int>(x, y));
        Assert.Equal(!expectedEquals, OperatorNotEquals<NaScalarsMissingInt, int>(x, y));
        Assert.Equal(expectedEqualOrMissing, EqualOrMissing<NaScalarsMissingInt, int>(x, y));
    }

    [Fact]
    public void MissingNullable_DefaultNull_IsTheDefaultValue()
    {
        Assert.Null(Null<NaScalarsMissingInt, int>());
    }

    private static bool StaticEquals<TSelf, T>(TSelf left, TSelf right)
        where T : IEquatable<T>
        where TSelf : IMissingNullable<TSelf, T>
    {
        return TSelf.Equals(left, right);
    }

    private static bool EqualOrMissing<TSelf, T>(TSelf left, TSelf right)
        where T : IEquatable<T>
        where TSelf : IMissingNullable<TSelf, T>
    {
        return TSelf.EqualOrMissing(left, right);
    }

    private static bool OperatorEquals<TSelf, T>(TSelf left, TSelf right)
        where T : IEquatable<T>
        where TSelf : IMissingNullable<TSelf, T>
    {
        return left == right;
    }

    private static bool OperatorNotEquals<TSelf, T>(TSelf left, TSelf right)
        where T : IEquatable<T>
        where TSelf : IMissingNullable<TSelf, T>
    {
        return left != right;
    }

    private static TSelf Null<TSelf, T>()
        where T : IEquatable<T>
        where TSelf : IMissingNullable<TSelf, T>
    {
        return TSelf.Null;
    }
}

/// <summary>
/// A minimal <see cref="IMissingNullable{TSelf, T}"/> that leaves every default member in place: it
/// implements the <see cref="IEqualityOperators{TSelf, TOther, TResult}"/> operators explicitly, so the
/// interface's own operators stay the ones a generic caller reaches.
/// </summary>
internal sealed class NaScalarsMissingInt : IMissingNullable<NaScalarsMissingInt, int>
{
    private readonly int _value;

    public NaScalarsMissingInt(int value)
    {
        _value = value;
        HasValue = true;
    }

    private NaScalarsMissingInt()
    {
    }

    public static NaScalarsMissingInt Missing { get; } = new();

    public bool HasValue { get; }

    public int Value => HasValue ? _value : throw new NaValueException();

    public static NaScalarsMissingInt From(int? value)
    {
        return value is { } v ? new NaScalarsMissingInt(v) : Missing;
    }

    public bool Equals(NaScalarsMissingInt? other)
    {
        return other is not null && HasValue == other.HasValue && _value == other._value;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as NaScalarsMissingInt);
    }

    public override int GetHashCode()
    {
        return HasValue ? _value : -1;
    }

    static bool IEqualityOperators<NaScalarsMissingInt, NaScalarsMissingInt, bool>.operator ==(
        NaScalarsMissingInt? left,
        NaScalarsMissingInt? right)
    {
        return Equals(left, right);
    }

    static bool IEqualityOperators<NaScalarsMissingInt, NaScalarsMissingInt, bool>.operator !=(
        NaScalarsMissingInt? left,
        NaScalarsMissingInt? right)
    {
        return !Equals(left, right);
    }
}
