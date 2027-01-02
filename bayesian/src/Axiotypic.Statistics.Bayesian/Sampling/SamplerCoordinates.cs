// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Lets the sampler move some values of a model in another form than the one that the model declares.</summary>
/// <remarks>
/// <para>
/// Take a vector x with location m and scale s, and its standardized form z. They are linked by x = m + s z. If the model
/// declares x, the sampler can move z, and the log density gains the sum of log s. If the model declares z, the sampler can
/// move x, and the log density loses that sum. Both are changes of variables, so the posterior stays the same.
/// </para>
/// The location and the scale can depend on other parameters, and on values that were converted before. The sampler's
/// position and the model's have the same layout.
/// </remarks>
internal sealed class SamplerCoordinates : ISharedLogDensity
{
    private readonly Change[] _changes;
    private readonly int _workspaceLength;
    private readonly long _limit;
    private long _evaluations;

    /// <param name="model">The model in its declared form.</param>
    /// <param name="changed">The declarations to move in their other form.</param>
    /// <param name="limit">The most evaluations to allow. One more throws <see cref="WorkLimitException"/>.</param>
    internal SamplerCoordinates(CompiledModel model, IEnumerable<CoordinateChoice> changed, long limit = long.MaxValue)
    {
        Model = model;
        _limit = limit;
        _changes = Order([.. changed.SelectMany(choice => choice.Parts.Select(part => new Change(part, choice.IsStandardized)))]);
        var start = model.CoordinateCount;
        foreach (var change in _changes)
        {
            change.WorkspaceStart = start;
            start = checked(start + change.Plan.WorkspaceLength);
        }

        _workspaceLength = start;
    }

    internal CompiledModel Model { get; }

    /// <summary>Gets how many evaluations this target has counted. It counts none without a limit.</summary>
    internal long Evaluations => Math.Min(Interlocked.Read(ref _evaluations), _limit);

    public int CoordinateCount => Model.CoordinateCount;
    public bool RepaysWorkers => Model.RepaysWorkers;

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient) => Evaluate(position, gradient, 1, out _);

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, out Rejection rejection) =>
        Evaluate(position, gradient, 1, out rejection);

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, int workers, out Rejection rejection)
    {
        // Every evaluation counts, whichever chain asks. So the same run always stays within the limit or always passes it.
        if (_limit != long.MaxValue && Interlocked.Increment(ref _evaluations) > _limit)
        {
            throw new WorkLimitException();
        }

        if (_changes.Length == 0)
        {
            return Model.Evaluate(position, gradient, workers, out rejection);
        }

        var buffer = ArrayPool<double>.Shared.Rent(_workspaceLength);
        try
        {
            var workspace = buffer.AsSpan(0, _workspaceLength);
            var converted = workspace[..position.Length];
            position.CopyTo(converted);
            var logVolume = Convert(converted, workspace, []);
            if (!double.IsFinite(logVolume) || !Numerics.VectorKernels.AllFinite(converted))
            {
                rejection = new Rejection(FiniteDensity: false, Process: null);
                gradient.Fill(double.NaN);
                return double.NegativeInfinity;
            }

            var density = Model.Evaluate(converted, gradient, workers, out rejection);
            if (!double.IsFinite(density))
            {
                return density;
            }

            for (var i = _changes.Length - 1; i >= 0; i--)
            {
                _changes[i].Reverse(position, converted, workspace, gradient);
            }

            if (Numerics.VectorKernels.AllFinite(gradient))
            {
                return density + logVolume;
            }

            rejection = new Rejection(FiniteDensity: true, Process: null);
            gradient.Fill(double.NaN);
            return double.NegativeInfinity;
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    /// <summary>Converts a position of the sampler into the model's form.</summary>
    /// <returns>What the log density of the sampler has over the log density of the model.</returns>
    internal double ToModel(Span<double> position)
    {
        if (_changes.Length == 0)
        {
            return 0;
        }

        var buffer = ArrayPool<double>.Shared.Rent(_workspaceLength);
        try
        {
            return Convert(position, buffer.AsSpan(0, _workspaceLength), []);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    /// <summary>Puts values that the caller gave in the model's form where the sampler needs them.</summary>
    /// <param name="position">The sampler's position. It holds the model's values for the coordinates that the caller set.</param>
    /// <param name="supplied">The values that the caller set, with NaN for the others.</param>
    internal void PlaceStart(Span<double> position, ReadOnlySpan<double> supplied)
    {
        if (_changes.Length == 0)
        {
            return;
        }

        var buffer = ArrayPool<double>.Shared.Rent(_workspaceLength);
        try
        {
            var workspace = buffer.AsSpan(0, _workspaceLength);
            var converted = workspace[..position.Length];
            position.CopyTo(converted);
            _ = Convert(converted, workspace, supplied);
            foreach (var change in _changes)
            {
                change.PlaceStart(position, supplied, workspace);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    private double Convert(Span<double> position, Span<double> workspace, ReadOnlySpan<double> supplied)
    {
        var logVolume = 0.0;
        foreach (var change in _changes)
        {
            logVolume += change.Forward(position, workspace, supplied);
        }

        return logVolume;
    }

    // A location or a scale can read values that change too, so those come first.
    private static Change[] Order(Change[] changes)
    {
        var ordered = new List<Change>(changes.Length);
        List<Change> waiting = [.. changes];
        while (waiting.Count > 0)
        {
            var next = waiting.Find(change => !waiting.Exists(other => change.Reads.Contains(other.Offset)))
                ?? throw new InvalidOperationException("The locations and scales of these values depend on each other.");
            waiting.Remove(next);
            ordered.Add(next);
        }

        return [.. ordered];
    }

    private sealed class Change
    {
        private readonly int _length;
        private readonly int _locations;
        private readonly int _scales;
        private readonly bool _standardized;

        internal Change(CoordinatePart part, bool standardized)
        {
            Plan = new CompiledModel.ValuePlan(part.Location, part.Scale);
            Reads = [.. Plan.ParameterOffsets];
            (Offset, _length) = (part.Parameter.Offset, part.Parameter.Length);
            (_locations, _scales, _standardized) = (part.Location.Length, part.Scale.Length, standardized);
        }

        internal CompiledModel.ValuePlan Plan { get; }
        internal HashSet<int> Reads { get; }
        internal int Offset { get; }
        internal int WorkspaceStart { get; set; }

        // Converts the values in place, except for those that the caller supplied in the model's form.
        internal double Forward(Span<double> position, Span<double> workspace, ReadOnlySpan<double> supplied)
        {
            var own = workspace.Slice(WorkspaceStart, Plan.WorkspaceLength);
            Plan.Forward(position, own);
            ReadOnlySpan<double> locations = own.Slice(Plan.Start(0), _locations), scales = own.Slice(Plan.Start(1), _scales);
            var values = position.Slice(Offset, _length);
            var logVolume = 0.0;
            for (var i = 0; i < values.Length; i++)
            {
                var scale = scales[_scales == 1 ? 0 : i];
                if (!(scale > 0))
                {
                    return double.NaN;
                }

                if (_scales > 1 || i == 0)
                {
                    logVolume += Math.Log(scale);
                }

                if (supplied.IsEmpty || double.IsNaN(supplied[Offset + i]))
                {
                    var location = locations[_locations == 1 ? 0 : i];
                    values[i] = _standardized ? (values[i] - location) / scale : location + (scale * values[i]);
                }
            }

            logVolume *= _scales == 1 ? values.Length : 1;
            return _standardized ? -logVolume : logVolume;
        }

        internal void PlaceStart(Span<double> position, ReadOnlySpan<double> supplied, Span<double> workspace)
        {
            var own = workspace.Slice(WorkspaceStart, Plan.WorkspaceLength);
            ReadOnlySpan<double> locations = own.Slice(Plan.Start(0), _locations), scales = own.Slice(Plan.Start(1), _scales);
            for (var i = 0; i < _length; i++)
            {
                if (!double.IsNaN(supplied[Offset + i]))
                {
                    var (location, scale) = (locations[_locations == 1 ? 0 : i], scales[_scales == 1 ? 0 : i]);
                    ref var value = ref position[Offset + i];
                    value = _standardized ? location + (scale * value) : (value - location) / scale;
                }
            }
        }

        // Turns the derivatives with respect to the model's values into those for the sampler's. The location and the scale
        // also move the values, so their parameters gain a term.
        internal void Reverse(ReadOnlySpan<double> sampled, ReadOnlySpan<double> model, Span<double> workspace, Span<double> gradient)
        {
            var own = workspace.Slice(WorkspaceStart, Plan.WorkspaceLength);
            Plan.ClearDerivatives(own);
            ReadOnlySpan<double> scales = own.Slice(Plan.Start(1), _scales);
            var locationSlopes = own.Slice(Plan.DerivativeStart(0), _locations);
            var scaleSlopes = own.Slice(Plan.DerivativeStart(1), _scales);
            var slopes = gradient.Slice(Offset, _length);
            var standard = (_standardized ? model : sampled).Slice(Offset, _length);
            for (var i = 0; i < slopes.Length; i++)
            {
                var j = _scales == 1 ? 0 : i;
                var scale = scales[j];
                // The slope for a value, and the same slope for its standardized form.
                var slope = _standardized ? slopes[i] / scale : slopes[i];
                var sign = _standardized ? -1 : 1;
                locationSlopes[_locations == 1 ? 0 : i] += sign * slope;
                scaleSlopes[j] += sign * ((slope * standard[i]) + (1 / scale));
                slopes[i] = _standardized ? slope : slope * scale;
            }

            Plan.Reverse(own, gradient);
        }
    }
}

/// <summary>Stops a run that would do more work than its limit.</summary>
#pragma warning disable CA1032, CA1064 // Only the sampler's caller catches this, and it never leaves the library.
internal sealed class WorkLimitException() : InvalidOperationException("The fit reached the limit on its work.");
#pragma warning restore CA1032, CA1064
