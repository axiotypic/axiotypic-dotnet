// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// A single interval usually suffices. When a sum spans more bits than the current
// precision, keep terms at distant powers of two separate until the sum ends.
// This lets p + (-p + 1) cancel p even if the exponent gap exceeds int.MaxValue.
internal readonly struct KernelSum(KernelInterval value)
{
    private readonly KernelInterval _value = value;
    private readonly ImmutableSortedDictionary<BigInteger, KernelInterval>? _terms;

    private KernelSum(ImmutableSortedDictionary<BigInteger, KernelInterval> terms) : this(default(KernelInterval))
    {
        _terms = terms;
    }

    internal KernelSum Add(in KernelSum other, int bits)
    {
        if (_terms is null && other._terms is null &&
            (_value.IsZero || other._value.IsZero || BigInteger.Abs(_value.Exponent - other._value.Exponent) < bits))
        {
            return new KernelSum(_value.Add(other._value, bits).Enclose(bits));
        }

        // A shared sum can have several consumers. Reuse the larger map without
        // modifying it, and combine terms with the same exponent exactly.
        var left = Terms();
        var right = other.Terms();
        if (left.Count < right.Count)
        {
            (left, right) = (right, left);
        }

        foreach (var (power, term) in right)
        {
            var sum = left.TryGetValue(power, out var prior) ? prior.Add(term, bits) : term;
            left = sum.IsZero ? left.Remove(power) : left.SetItem(power, sum);
        }

        return new KernelSum(left);
    }

    private ImmutableSortedDictionary<BigInteger, KernelInterval> Terms() =>
        _terms ?? ImmutableSortedDictionary<BigInteger, KernelInterval>.Empty.Add(_value.Exponent, _value);

    internal KernelInterval Total(int bits)
    {
        if (_terms is null)
        {
            return _value;
        }

        // Cancel larger terms before aligning any smaller ones.
        var result = default(KernelInterval);
        foreach (var pair in _terms.Reverse())
        {
            result = result.Add(pair.Value, bits).Enclose(bits);
        }

        return result;
    }
}
