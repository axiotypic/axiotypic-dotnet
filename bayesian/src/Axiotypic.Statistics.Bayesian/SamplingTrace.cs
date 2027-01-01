// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One reported quantity or expected response paired with the transitions of its original fit.</summary>
/// <remarks>
/// <para>
/// Use a trace to ask where warnings occur. For example, if divergent transitions
/// cluster at very small values of a scale parameter, inspect how the model behaves
/// near zero. Dropping the flagged draws can distort the distribution.
/// </para>
/// Holds references to the fit and quantity. Reading rows neither copies the chains nor runs <see cref="Check"/>.</remarks>
public sealed class SamplingTrace
{
    private readonly SamplingCheckOptions _options;
    private SamplingCheck? _check;

    internal SamplingTrace(ParameterDraws source, ElementDraws quantity, SamplingCheckOptions options)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        if (source.ParticleRows)
        {
            throw new InvalidOperationException("Importance selection lost the time order. Trace the original fit before resampling.");
        }

        if (source.Importance is not null || source.UpdateCount != 0)
        {
            throw new InvalidOperationException("Trace the original fit before applying importance weights or updates.");
        }

        if (source.Sampler is null && source.Import is null)
        {
            throw new InvalidOperationException("These draws have no sampler transitions.");
        }

        var predictions = quantity.Source as Predictions;
        if (!ReferenceEquals(predictions?.Source ?? quantity.Source, source))
        {
            throw new ArgumentException("The quantity must come from this exact fit or its predictions.", nameof(quantity));
        }

        if (predictions is not null && !quantity.Variable.IsDeterministic)
        {
            throw new ArgumentException("Use an expected response in place of a simulated observation.", nameof(quantity));
        }

        if (quantity.Variable.Chains != source.Chains || quantity.Variable.DrawsPerChain != source.Draws)
        {
            throw new ArgumentException("The quantity must match every chain and draw of the fit.", nameof(quantity));
        }

        if (source.Chains != (source.Sampler?.Options.Chains ?? source.Import!.Chains) ||
            source.Draws != (source.Sampler?.Options.Draws ?? source.Import!.Draws))
        {
            throw new InvalidOperationException("The retained chains and draws do not match the original sampler records.");
        }

        Source = source;
        Quantity = quantity;
        _options = options;
    }

    /// <summary>Gets the fit whose retained transitions supply the rows.</summary>
    public ParameterDraws Source { get; }

    /// <summary>Gets the selected scalar, including its variable and element index.</summary>
    public ElementDraws Quantity { get; }

    /// <summary>Gets the check of the whole fit and, for a prediction, the selected prediction too.</summary>
    /// <remarks>
    /// Chain and quantity findings describe sets of draws. A row's divergence flag describes just one transition.
    /// The first read runs the check, and every read returns the same object. The fit keeps the rank diagnostics of its
    /// own quantities, so the checks of its other traces reuse them whatever their limits.
    /// </remarks>
    // Read the field first, because passing RunCheck allocates a delegate even if the check has already run.
    public SamplingCheck Check => Volatile.Read(ref _check) ?? LazyInitializer.EnsureInitialized(ref _check, RunCheck);

    private SamplingCheck RunCheck() => new(Source, _options, Quantity.Source is Predictions ? Quantity : null);

    /// <summary>Gets the retained transitions in chain order, then draw order within each chain.</summary>
    public IEnumerable<SamplingTraceRow> Rows
    {
        get
        {
            for (var chain = 0; chain < Source.Chains; chain++)
            {
                for (var draw = 0; draw < Source.Draws; draw++)
                {
                    yield return this[chain, draw];
                }
            }
        }
    }

    /// <summary>Gets a value and transition at zero-based indices, excluding initialization and warm-up.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The chain or draw index is out of range.</exception>
    public SamplingTraceRow this[int chain, int draw]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(chain);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Source.Chains);
            ArgumentOutOfRangeException.ThrowIfNegative(draw);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(draw, Source.Draws);
            var value = Quantity.Variable.Row(chain, draw)[Quantity.Element];
            return Source.Sampler is { } sampler
                ? new SamplingTraceRow(chain, draw, value, sampler.Statistics(chain)[draw])
                : new SamplingTraceRow(chain, draw, value, Source.Import!.Statistics(chain)[draw]);
        }
    }
}
