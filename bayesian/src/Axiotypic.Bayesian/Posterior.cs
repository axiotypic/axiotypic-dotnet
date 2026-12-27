// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Bayesian.Sampling;

namespace Axiotypic.Bayesian;

/// <summary>Joint NUTS draws on the declared scales, including named deterministic outputs.</summary>
public sealed partial class Posterior : ParameterDraws
{
    private Posterior(SamplerDiagnostics sampler, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
        object? densityId) : base(sampler.Options.Seed, variables, parameters)
    {
        DensityId = densityId;
        Sampler = sampler;
    }

    private Posterior(Posterior source, PointwiseLogLikelihood[] logLikelihoods)
        : this(source.Sampler!, [.. source.Variables], source.Parameters, source.DensityId)
    {
        IsReloaded = source.IsReloaded;
        KnownParameterCount = source.KnownParameterCount;
        _logLikelihoods = Array.ConvertAll(logLikelihoods, item => item.For(this));
    }

    internal static Posterior From(NutsSample sample, CompiledModel model, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = sample.Options;
        var variables = new VariableDraws[model.Parameters.Count + model.Outputs.Count];
        var i = 0;
        foreach (var block in model.Parameters)
        {
            variables[i++] = new VariableDraws(options.Chains, options.Draws, block);
        }

        CompiledModel.AllocateOutputs(model.Outputs, variables, i, options.Chains, options.Draws);
        var scratch = new double[model.OutputWorkspaceLength];
        foreach (var chain in sample.Chains)
        {
            for (var draw = 0; draw < options.Draws; draw++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var position = chain.Position(draw);
                for (var j = 0; j < model.Parameters.Count; j++)
                {
                    var block = model.Parameters[j];
                    variables[j].Store(chain.Index, draw, position.Slice(block.Offset, block.Length), block.Transform, block.Bounds);
                }

                model.EvaluateOutputs(position, scratch, variables, chain.Index, draw, model.Parameters.Count);
            }
        }

        var sampler = new SamplerDiagnostics(options, sample.Chains.Select(c => c.RetainedDiagnostics).ToArray())
        {
            Record = sample.Record,
        };
        return new Posterior(sampler, variables, model.Parameters, model.DensityId);
    }

    // Null after a reload. A file cannot show that a new model has the same priors and data.
    internal object? DensityId { get; }

    /// <summary>Gets the sampling settings.</summary>
    public NutsOptions Options => Sampler!.Options;
    /// <summary>Gets the requested private record. Ordinary and reloaded posteriors have none.</summary>
    public SamplingRecord? Record => Sampler!.Record;
    /// <summary>Gets the diagnostics of retained transitions in one chain.</summary>
    public ReadOnlySpan<NutsDrawDiagnostics> Statistics(int chain) => Sampler!.Statistics(chain);
    /// <summary>Gets the number of divergent retained transitions, excluding warm-up.</summary>
    public int Divergences => Sampler!.Divergences;
    /// <summary>Gets the number of retained transitions stopped by the depth limit.</summary>
    public int MaximumDepthHits => Sampler!.MaximumDepthHits;
    /// <inheritdoc cref="SamplerDiagnostics.Ebfmi"/>
    public double Ebfmi(int chain) => Sampler!.Ebfmi(chain);

    /// <summary>Selects variables in the supplied order without changing the joint draw indices.</summary>
    public Posterior Keep(params string[] names)
        => new(Sampler!, Select(names), Parameters, DensityId) { IsReloaded = IsReloaded, KnownParameterCount = KnownParameterCount };
}

/// <summary>Marginal sample statistics, a central interval and diagnostics for one element.</summary>
/// <remarks>
/// <see cref="RHat"/> is the classic split R-hat on the original scale. Start with <see cref="RankNormalizedRHat"/>,
/// which can detect differences in spread even when chain means agree.
/// </remarks>
public sealed record ElementSummary(string Name, double Mean, double StandardDeviation, double Lower,
    double Upper, double EffectiveSampleSize, double RHat)
{
    private readonly Label _label = new(Name, null);

    /// <summary>Gets the name of the variable. A vector also has the name or position of the element in brackets.</summary>
    /// <remarks>
    /// Each call joins the two parts again. Many elements can share one long name, so a summary that kept the text of each
    /// would need far more memory than the draws.
    /// </remarks>
    public string Name
    {
        get => _label.ToString();
        init => _label = new(value, null);
    }

    // The text in the brackets.
    internal string? Element { init => _label = new(_label.Variable, value); }

    /// <summary>Gets the larger available ranked or folded split R-hat for unweighted chains.</summary>
    public double RankNormalizedRHat { get; init; } = double.NaN;

    /// <summary>Gets the effective sample size of the rank-normalized draws.</summary>
    public double BulkEffectiveSampleSize { get; init; } = double.NaN;

    /// <summary>Gets the smaller effective sample size of the two tail indicators.</summary>
    public double TailEffectiveSampleSize { get; init; } = double.NaN;

    /// <summary>Gets the estimated Monte Carlo standard error of the mean.</summary>
    public double MonteCarloStandardError => StandardDeviation / Math.Sqrt(EffectiveSampleSize);

    // The generated text would put the name after the other values, because the property is declared here.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(CultureInfo.CurrentCulture, $"Name = {Name}, Mean = {Mean}, StandardDeviation = {StandardDeviation}, ")
            .Append(CultureInfo.CurrentCulture, $"Lower = {Lower}, Upper = {Upper}, ")
            .Append(CultureInfo.CurrentCulture, $"EffectiveSampleSize = {EffectiveSampleSize}, RHat = {RHat}, ")
            .Append(CultureInfo.CurrentCulture, $"RankNormalizedRHat = {RankNormalizedRHat}, ")
            .Append(CultureInfo.CurrentCulture, $"BulkEffectiveSampleSize = {BulkEffectiveSampleSize}, ")
            .Append(CultureInfo.CurrentCulture, $"TailEffectiveSampleSize = {TailEffectiveSampleSize}, ")
            .Append(CultureInfo.CurrentCulture, $"MonteCarloStandardError = {MonteCarloStandardError}");
        return true;
    }

    // Two labels with the same text are equal, however they divide it.
    private readonly struct Label(string variable, string? element) : IEquatable<Label>
    {
        public string Variable => variable;

        public override string ToString() => element is null ? variable : $"{variable}[{element}]";

        public bool Equals(Label other) => ToString() == other.ToString();

        public override bool Equals(object? obj) => obj is Label other && Equals(other);

        public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
    }
}

/// <summary>A joint draw across all retained variables in a draw set.</summary>
/// <remarks>Use <see cref="DrawSet.GetDraw"/> to obtain a draw. The default value has no draw set.</remarks>
public readonly record struct JointDraw
{
    private readonly DrawSet? _posterior;

    internal JointDraw(DrawSet posterior, int chain, int draw) =>
        (_posterior, Chain, Draw) = (posterior, chain, draw);

    /// <summary>Gets the zero-based chain index.</summary>
    public int Chain { get; }
    /// <summary>Gets the zero-based draw index within the chain.</summary>
    public int Draw { get; }
    /// <summary>Gets the selected scalar or vector element at this draw.</summary>
    /// <exception cref="InvalidOperationException">The draw is uninitialized.</exception>
    /// <exception cref="KeyNotFoundException">The draw set has no variable with this name.</exception>
    /// <exception cref="IndexOutOfRangeException">The element index is outside the variable.</exception>
    public double this[string name, int element] => Row(name)[element];
    /// <summary>Gets a scalar value. For a vector supply an explicit element index.</summary>
    /// <exception cref="InvalidOperationException">The draw is uninitialized.</exception>
    /// <exception cref="KeyNotFoundException">The draw set has no variable with this name.</exception>
    /// <exception cref="ArgumentException">The variable has more than one element.</exception>
    public double this[string name]
    {
        get
        {
            var row = Row(name);
            return row.Length == 1 ? row[0]
                : throw new ArgumentException("Supply an element index for a vector variable.", nameof(name));
        }
    }

    private ReadOnlySpan<double> Row(string name)
    {
        if (_posterior is null)
        {
            throw new InvalidOperationException("The draw is uninitialized. Use GetDraw(chain, draw) on a draw set.");
        }

        return _posterior[name].Row(Chain, Draw);
    }
}
