// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.GaussianProcesses;

// Compare an exact binary margin and signed kernel tails without rounding
// either to double. A constant is a term with argument zero.
internal sealed class ExponentialSum
{
    private readonly record struct Term(ExponentialArgument Argument, ExactProductSum Coefficient);

    private readonly List<Term> _terms = [];
    private ExactProductSum _constant;

    internal void Add(in ExactProductSum constant) => _constant.Add(constant);

    internal void Add(in ExponentialArgument argument, in ExactProductSum coefficient)
    {
        if (argument.Numerator.Sign == 0)
        {
            Add(coefficient);
        }
        else if (coefficient.Sign != 0)
        {
            _terms.Add(new(argument, coefficient));
        }
    }

    internal void Multiply(in ExactProductSum factor)
    {
        _constant.Multiply(factor);
        for (var i = 0; i < _terms.Count; i++)
        {
            var (argument, coefficient) = _terms[i];
            coefficient.Multiply(factor);
            _terms[i] = new(argument, coefficient);
        }
    }

    // Return zero if the remaining error could change the sign.
    internal int SignOutside(in ExponentialArgument argument, ExactProductSum bound)
    {
        var sign = Sign();
        if (sign == 0)
        {
            return 0;
        }

        bound.Multiply(-sign);
        Add(argument, bound);
        var adjusted = Sign();
        bound.Multiply(-1);
        Add(argument, bound);
        return adjusted == sign ? sign : 0;
    }

    internal int Sign()
    {
        CombineTerms();
        if (_terms.Count == 0)
        {
            return _constant.Sign;
        }

        // Factor out exp(−min t). Subtract the rational arguments before
        // exponentiation, even when neither original argument fits in a double.
        var (minimum, leading) = _constant.Sign == 0 ? _terms[0]
            : new Term(new ExponentialArgument(default, ExactProductSum.FromFixedPoint(1, 0)), _constant);
        for (var precision = 128; precision <= 16384; precision *= 2)
        {
            var sum = leading;
            var magnitude = new ExactProductSum();
            magnitude.AddMagnitude(leading);
            for (var i = _constant.Sign == 0 ? 1 : 0; i < _terms.Count; i++)
            {
                var (argument, coefficient) = _terms[i];
                var difference = argument.Subtract(minimum);
                // A retained margin can be much smaller than a tail's
                // coefficient. Discard a term only relative to that margin.
                // exp(−x) < 2^−x, and x > 2^(Power − 1).
                var limit = (long)coefficient.MagnitudeExponent - leading.MagnitudeExponent + precision + 64;
                if (limit <= 0 || difference.Power > Math.ILogB(limit) + 1)
                {
                    continue;
                }

                var term = difference.ExpNegative(precision);
                term.Multiply(coefficient);
                sum.Add(term);
                magnitude.AddMagnitude(term);
            }

            // Allow guard bits for the series, squarings and all skipped terms.
            if (sum.MagnitudeExponent > magnitude.MagnitudeExponent - precision + 48)
            {
                return sum.Sign;
            }
        }

        throw new InvalidOperationException("Cannot resolve the exponential sum at the overflow midpoint.");
    }

    // Cancel equal arguments exactly before selecting the leading term.
    private void CombineTerms()
    {
        _terms.Sort(static (left, right) => left.Argument.Subtract(right.Argument).Numerator.Sign);
        var count = 0;
        for (var i = 0; i < _terms.Count;)
        {
            var (argument, coefficient) = _terms[i++];
            while (i < _terms.Count && _terms[i].Argument.Subtract(argument).Numerator.Sign == 0)
            {
                coefficient.Add(_terms[i++].Coefficient);
            }

            if (coefficient.Sign != 0)
            {
                _terms[count++] = new(argument, coefficient);
            }
        }

        _terms.RemoveRange(count, _terms.Count - count);
    }
}
