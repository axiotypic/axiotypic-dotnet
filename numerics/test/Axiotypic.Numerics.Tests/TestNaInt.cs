// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

internal readonly struct TestNaInt : INaValue<TestNaInt, int>, IEquatable<TestNaInt>
{
    private readonly int _value;

    public static TestNaInt Na { get; }

    public TestNaInt(int value)
    {
        _value = value;
        HasValue = true;
    }

    public bool HasValue { get; }

    public bool IsNa => !HasValue;

    public int Value => HasValue ? _value : throw new InvalidOperationException();

    public bool Equals(TestNaInt other)
    {
        return HasValue && other.HasValue && Value.Equals(other.Value);
    }

    public override bool Equals(object? obj)
    {
        return obj is TestNaInt && Equals((TestNaInt)obj);
    }

    public override int GetHashCode()
    {
        return HasValue ? HashCode.Combine(Value, HasValue) : 0;
    }

    public override string ToString()
    {
        return HasValue ? Value.ToString(CultureInfo.InvariantCulture) : "Na";
    }

    public Trilean TernaryEquals(TestNaInt other)
    {
        return Ternary.Equals(this, other);
    }

    public bool EqualOrBothNa(TestNaInt other)
    {
        return Ternary.EqualOrBothNa(this, other);
    }

    public bool EqualOrEitherNa(TestNaInt other)
    {
        return Ternary.EqualOrEitherNa(this, other);
    }

    public static bool operator ==(TestNaInt left, TestNaInt right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(TestNaInt left, TestNaInt right)
    {
        return !left.Equals(right);
    }

    public static implicit operator TestNaInt(int value)
    {
        return new TestNaInt(value);
    }

    public static explicit operator int(TestNaInt naValue)
    {
        if (naValue.IsNa)
        {
            throw new NaValueException("Value is Na");
        }

        return naValue.Value;
    }
}
