// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// A value times a power of two. Restore units only after all factors are accounted for, because an intermediate
/// coefficient, norm or quotient may not fit in a double.
/// </summary>
internal readonly record struct Scaled(double Value, int Exponent)
{
    // Splitting at magnitude one and shifting by half the normal exponent range
    // leaves headroom for both QR projections and the subsequent triangular solves.
    public const int SplitExponent = 512;

    public double Restore(int adjustment = 0) => Math.ScaleB(Value, Exponent + adjustment);

    public Scaled Normalize()
    {
        if (Value == 0)
        {
            return default;
        }

        var shift = Math.ILogB(Value);
        return new Scaled(Math.ScaleB(Value, -shift), Exponent + shift);
    }

    public double Ratio(Scaled divisor)
    {
        var a = Normalize();
        var b = divisor.Normalize();
        return Math.ScaleB(a.Value / b.Value, a.Exponent - b.Exponent);
    }

    /// <summary>Subtracts a value of any size, with one rounding.</summary>
    public Scaled Subtract(Scaled other)
    {
        var a = Normalize();
        var b = other.Normalize();
        if (a.Value == 0 || b.Value == 0)
        {
            return b.Value == 0 ? a : new Scaled(-b.Value, b.Exponent);
        }

        var exponent = Math.Max(a.Exponent, b.Exponent);
        return new Scaled(a.Restore(-exponent) - b.Restore(-exponent), exponent);
    }

    /// <summary>Adds the magnitudes of the products of two sequences of any size.</summary>
    public static Scaled SumOfMagnitudes(ReadOnlySpan<Scaled> x, ReadOnlySpan<Scaled> y)
    {
        var sum = default(Scaled);
        for (var i = 0; i < x.Length; i++)
        {
            Scaled a = x[i].Normalize(), b = y[i].Normalize();
            var product = new Scaled(Math.Abs(a.Value * b.Value), a.Exponent + b.Exponent);
            if (sum.Value == 0)
            {
                sum = product;
            }
            else if (product.Value != 0)
            {
                var exponent = Math.Max(sum.Exponent, product.Exponent);
                sum = new Scaled(sum.Restore(-exponent) + product.Restore(-exponent), exponent);
            }
        }

        return sum;
    }

    /// <summary>Adds a value that has been multiplied by two to the power of <see cref="SplitExponent"/>.</summary>
    public Scaled AddSmall(double small)
    {
        if (small == 0)
        {
            return this;
        }

        var other = new Scaled(small, -SplitExponent);
        if (Value == 0)
        {
            return other;
        }

        // Align the two parts only after any cancellation within each part.
        var exponent = Math.Max(Exponent + Math.ILogB(Value), other.Exponent + Math.ILogB(small));
        return new Scaled(Restore(-exponent) + other.Restore(-exponent), exponent);
    }
}

/// <summary>The Euclidean length of terms of any size.</summary>
internal struct ScaledNorm
{
    public Scaled Length { get; private set; }

    public static Scaled Measure(ReadOnlySpan<double> values)
    {
        var norm = new ScaledNorm();
        foreach (var value in values)
        {
            norm.Add(new Scaled(value, 0).Normalize());
        }

        return norm.Length;
    }

    public void Add(Scaled term)
    {
        if (term.Value == 0)
        {
            return;
        }

        if (Length.Value == 0)
        {
            Length = new Scaled(Math.Abs(term.Value), term.Exponent);
            return;
        }

        if (Length.Exponent == term.Exponent)
        {
            Length = new Scaled(double.Hypot(Length.Value, term.Value), term.Exponent);
            return;
        }

        var exponent = Math.Max(Length.Exponent + Math.ILogB(Length.Value), term.Exponent + Math.ILogB(term.Value));
        Length = new Scaled(double.Hypot(Length.Restore(-exponent), term.Restore(-exponent)), exponent);
    }
}
