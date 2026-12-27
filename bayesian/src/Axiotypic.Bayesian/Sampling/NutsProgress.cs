// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;

namespace Axiotypic.Bayesian.Sampling;

internal enum ProgressStatus { Waiting, Running, Completed, Canceled, Failed }
internal enum ChainPhase { Waiting, Warmup, Sampling, Completed }
internal enum EstimateStatus { Available, SingleChain, TooShort, ConstantChain, NoWithinVariation, Nonfinite }

internal sealed record ChainProgress(long Sequence, ChainPhase Phase, int Warmup, int Retained, double? StepSize,
    int MassUpdates, int WarmupDivergences, int RetainedDivergences);

internal readonly record struct ProvisionalAgreement(int Coordinate, int Prefix, EstimateStatus Status,
    double? SplitRHat = null, double? ScaleRatio = null);

internal sealed record ProgressSnapshot(ProgressStatus Status, ImmutableArray<ChainProgress> Chains,
    ProvisionalAgreement Provisional);

// A single fit owns this monitor. Each chain has one writer, no callbacks and no queue for slow readers.
internal sealed class NutsProgress
{
    private readonly Writer[] _writers;
    private int _status;

    internal NutsProgress(int chains, int coordinate = 0, int interval = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chains);
        ArgumentOutOfRangeException.ThrowIfNegative(coordinate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(interval);
        Coordinate = coordinate;
        _writers = new Writer[chains];
        for (var i = 0; i < chains; i++)
        {
            _writers[i] = new Writer(interval, coordinate);
        }
    }

    internal int Coordinate { get; }
    internal Writer this[int chain] => _writers[chain];

    internal void Begin(int chains, int dimensions)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(chains, _writers.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(Coordinate, dimensions);
        if (Interlocked.CompareExchange(ref _status, (int)ProgressStatus.Running, (int)ProgressStatus.Waiting) != 0)
        {
            throw new InvalidOperationException("A progress monitor belongs to a single run.");
        }
    }

    internal void Finish(ProgressStatus status) => Volatile.Write(ref _status, (int)status);

    internal ProgressSnapshot Read()
    {
        // Read status first so a terminal observation includes the last publication from every joined worker.
        var status = (ProgressStatus)Volatile.Read(ref _status);
        var chains = ImmutableArray.CreateBuilder<ChainProgress>(_writers.Length);
        var shortest = int.MaxValue;
        foreach (var writer in _writers)
        {
            var latest = writer.Latest;
            shortest = Math.Min(shortest, latest.Retained);
            chains.Add(latest);
        }

        return new(status, chains.MoveToImmutable(), Agreement(shortest));
    }

    private ProvisionalAgreement Agreement(int shortest)
    {
        if (_writers.Length < 2)
        {
            return new(Coordinate, 0, EstimateStatus.SingleChain);
        }

        if (shortest < 4)
        {
            return new(Coordinate, 0, EstimateStatus.TooShort);
        }

        var level = BitOperations.Log2((uint)shortest);
        var prefix = 1 << level;
        var half = prefix / 2;
        var means = new Moments();
        var within = 0.0;
        var min = double.PositiveInfinity;
        var max = 0.0;
        foreach (var writer in _writers)
        {
            var split = writer.At(level);
            means.Add(split.First.Mean);
            means.Add(split.Second.Mean);
            within += split.First.Squares + split.Second.Squares;
            min = Math.Min(min, split.TotalSquares);
            max = Math.Max(max, split.TotalSquares);
        }

        if (min == 0)
        {
            return new(Coordinate, prefix, EstimateStatus.ConstantChain);
        }

        if (within == 0)
        {
            return new(Coordinate, prefix, EstimateStatus.NoWithinVariation);
        }

        // Classical split R-hat on raw values. A separate SD ratio exposes a pure scale difference.
        var variance = within / means.Count / (half - 1);
        var between = means.Squares / (means.Count - 1);
        var rHat = Math.Sqrt((half - 1.0) / half + between / variance);
        var ratio = Math.Sqrt(max) / Math.Sqrt(min);
        return double.IsFinite(rHat) && double.IsFinite(ratio) && double.IsFinite(within)
            ? new(Coordinate, prefix, EstimateStatus.Available, rHat, ratio)
            : new(Coordinate, prefix, EstimateStatus.Nonfinite);
    }

    internal struct Moments
    {
        internal int Count { get; private set; }
        internal double Mean { get; private set; }
        internal double Squares { get; private set; }

        internal void Add(double value)
        {
            var delta = value - Mean;
            Count++;
            Mean += delta / Count;
            Squares = Math.FusedMultiplyAdd(delta, value - Mean, Squares);
        }
    }

    internal readonly record struct Split(Moments First, Moments Second, double TotalSquares);

    internal sealed class Writer(int interval, int coordinate)
    {
        // Every power of two from 4 through 2^30 fits in an Int32 draw count. Each slot is written once,
        // before releasing the corresponding count. Subsequent writes cannot change a reader's prefix.
        private readonly Split[] _prefixes = new Split[29];
        private Moments _all;
        private Moments _first;
        private Moments _block;
        private int _divergences;
        private ChainProgress _latest = new(0, ChainPhase.Waiting, 0, 0, null, 0, 0, 0);

        internal ChainProgress Latest => Volatile.Read(ref _latest);
        internal Split At(int level) => _prefixes[level - 2];

        internal void Starting() =>
            Volatile.Write(ref _latest, _latest with { Sequence = 1, Phase = ChainPhase.Warmup });

        internal void Warmup(int iteration, double step, int updates, int divergences)
        {
            if (iteration % interval == 0 || updates != _latest.MassUpdates)
            {
                Volatile.Write(ref _latest, new(_latest.Sequence + 1, ChainPhase.Warmup, iteration, 0,
                    step, updates, divergences, 0));
            }
        }

        internal void Sampling(NutsWarmupResult warm) =>
            Volatile.Write(ref _latest, new(_latest.Sequence + 1, ChainPhase.Sampling, warm.Iterations, 0,
                warm.Trajectory.StepSize, warm.MassUpdates, warm.Divergences, 0));

        internal void Retain(ReadOnlySpan<double> position, NutsTermination termination, bool last)
        {
            var value = position[coordinate];
            _all.Add(value);
            _block.Add(value);
            if (termination == NutsTermination.Divergence)
            {
                _divergences++;
            }

            var n = _all.Count;
            var checkpoint = n >= 2 && BitOperations.IsPow2(n);
            if (checkpoint)
            {
                if (n >= 4)
                {
                    _prefixes[BitOperations.Log2((uint)n) - 2] = new(_first, _block, _all.Squares);
                }

                _first = _all;
                _block = default;
            }

            if (last || checkpoint || n % interval == 0)
            {
                Volatile.Write(ref _latest, _latest with
                {
                    Sequence = _latest.Sequence + 1,
                    Phase = last ? ChainPhase.Completed : ChainPhase.Sampling,
                    Retained = n,
                    RetainedDivergences = _divergences,
                });
            }
        }
    }
}
