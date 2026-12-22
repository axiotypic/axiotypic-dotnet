// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Estimated Gaussian deviations for one varying block.</summary>
public sealed class FittedGroupEffects
{
    private readonly double[] _covariance;
    private readonly double[] _modes;

    internal FittedGroupEffects(VaryingBlock block, double[] covariance, double[] modes, bool singular)
        => (Block, _covariance, _modes, IsSingular) = (block, covariance, modes, singular);

    /// <summary>Gets the training design, group lookup and covariance structure.</summary>
    public VaryingBlock Block { get; }
    /// <summary>Gets the estimated group covariance in local column order on the linear predictor scale.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [Block.Design.ColumnCount, Block.Design.ColumnCount]);
    /// <summary>Gets deviations indexed by fitted group and local column. Unobserved levels have zero mode.</summary>
    public ReadOnlyTensorSpan<double> Modes => new(_modes, [Block.Groups.Count, Block.Design.ColumnCount]);
    /// <summary>Whether a fitted factor diagonal is near zero after scaling by the local column magnitude.</summary>
    public bool IsSingular { get; }

    /// <summary>Maps the fitted group modes to a new local design using the original key lookup.</summary>
    public GroupPredictionRows ForRows(DesignMatrix design, GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(groups);
        if (design.Schema != Block.Design.Schema || groups.RowCount != design.RowCount || !Block.Groups.SharesLevels(groups))
        {
            throw new ArgumentException("Use the fitted local schema and one mapped group per prediction row.");
        }

        groups.ValidateRows(design);
        return new(this, design, groups);
    }
}

/// <summary>A local design and group map for conditional predictions.</summary>
public sealed class GroupPredictionRows
{
    internal GroupPredictionRows(FittedGroupEffects effects, DesignMatrix design, GroupIndex groups)
        => (Effects, Design, Groups) = (effects, design, groups);

    /// <summary>Gets the source of the conditional modes.</summary>
    public FittedGroupEffects Effects { get; }
    /// <summary>Gets the transformed local rows.</summary>
    public DesignMatrix Design { get; }
    /// <summary>Gets the mapped group for each row.</summary>
    public GroupIndex Groups { get; }

    internal void CheckSharedInputs(DesignMatrix other)
    {
        Groups.ValidateRows(other);
        foreach (var input in Design.Schema.Inputs)
        {
            if (!other.Schema.Inputs.Any(x => x.Name == input.Name))
            {
                continue;
            }

            var local = Design.Schema.Term(input.Name).ColumnIndices[0];
            var shared = other.Schema.Term(input.Name).ColumnIndices[0];
            for (var i = 0; i < Design.RowCount; i++)
            {
                if (!Design[i, local].Equals(other[i, shared]))
                {
                    throw new ArgumentException($"Inconsistent prediction rows for '{input.Name}' at row {i}.");
                }
            }
        }
    }
}

internal sealed record MixedEstimates(CoefficientVector Beta, double[] Covariance, double Dispersion,
    double LogLikelihood, IReadOnlyList<FittedGroupEffects> Varying, double[] Factors, MixedModelFactorization Factorization);

/// <summary>Population estimates and conditional modes from a mixed-effects fit.</summary>
public sealed partial class MixedModelFit
{
    private readonly MixedEstimates? _estimates;
    private readonly double[]? _fitted;
    private readonly double[]? _residuals;

    internal MixedModelFit(RegressionSpec spec, MixedModelMethod method, FitStatus status,
        int iterations = 0, double gradient = double.NaN, MixedEstimates? estimates = null)
    {
        Specification = spec;
        Method = method;
        Status = status;
        Iterations = iterations;
        ProjectedGradientNorm = gradient;
        _estimates = estimates;
        if (estimates is null)
        {
            return;
        }

        if (method != MixedModelMethod.Laplace)
        {
            _inference = new(() => new SatterthwaiteInference(this, estimates.Factors));
        }

        if (method == MixedModelMethod.RestrictedMaximumLikelihood)
        {
            _kenwardRoger = new(() => new KenwardRogerInference(this));
        }

        var training = Varying.Select(e => e.ForRows(e.Block.Design, e.Block.Groups)).ToArray();
        _fitted = Predict(spec.Design, training, spec.Offset);
        _residuals = new double[ObservationCount];
        for (var i = 0; i < ObservationCount; i++)
        {
            var observed = spec.Response switch
            {
                GaussianResponse g => g.Values[i],
                BinomialResponse b => (double)b.Successes[i] / b.Trials[i],
                _ => ((PoissonResponse)spec.Response).Counts[i],
            };
            _residuals[i] = observed - _fitted[i];
        }
    }

    private InvalidOperationException Unavailable() => new($"Estimates are unavailable because the fit returned {Status}.");
    internal ReadOnlySpan<double> Factors => Estimates.Factors;
    private MixedEstimates Estimates => _estimates ?? throw Unavailable();

    /// <summary>Gets the fitted specification, including the original group lookups.</summary>
    public RegressionSpec Specification { get; }
    /// <summary>Gets the fitted population encoding.</summary>
    public DesignSchema Schema => Specification.Design.Schema;
    /// <summary>Gets the estimation method after resolving the family default.</summary>
    public MixedModelMethod Method { get; }
    /// <summary>Gets the factorization used for a successful fit after resolving automatic selection.</summary>
    public MixedModelFactorization Factorization => Estimates.Factorization;
    /// <summary>Gets the fitting outcome.</summary>
    public FitStatus Status { get; }
    /// <summary>Gets the number of training rows.</summary>
    public int ObservationCount => Specification.Design.RowCount;
    /// <summary>Gets the number of accepted outer optimization steps.</summary>
    public int Iterations { get; }
    /// <summary>Gets the projected gradient infinity norm in predictor-scaled coordinates, or NaN if optimization could not start.</summary>
    public double ProjectedGradientNorm { get; }
    /// <summary>Gets the fitted population coefficients in schema order.</summary>
    public CoefficientVector Coefficients => Estimates.Beta;
    /// <summary>Gets the population design rank for a successful fit.</summary>
    public int Rank => Coefficients.Length;
    /// <summary>Gets the population coefficient covariance at the fitted variance parameters, using working weights for counts.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(Estimates.Covariance, [Rank, Rank]);
    /// <summary>Gets the estimated Gaussian residual variance, or one for counts.</summary>
    public double Dispersion => Estimates.Dispersion;
    /// <summary>Gets the normalized marginal log likelihood, restricted for REML and approximate for Laplace.</summary>
    public double LogLikelihood => Estimates.LogLikelihood;
    /// <summary>Gets fitted effects in specification order.</summary>
    public IReadOnlyList<FittedGroupEffects> Varying => Estimates.Varying;
    /// <summary>Whether any estimated group covariance is near a rank boundary.</summary>
    public bool IsSingular => Varying.Any(x => x.IsSingular);
    /// <summary>Gets conditional fitted means, probabilities per trial for binomial data.</summary>
    public ReadOnlySpan<double> FittedValues => _fitted ?? throw Unavailable();
    /// <summary>Gets observed means less conditional fitted means.</summary>
    public ReadOnlySpan<double> Residuals => _residuals ?? throw Unavailable();

    /// <summary>Predicts with group deviations set to zero. Nonlinear links give a different result from integrating over groups.</summary>
    public double[] PredictPopulationMean(DesignMatrix rows, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Specification.ValidatePopulationRows(rows, offset);
        return Predict(rows, [], offset);
    }

    /// <summary>Predicts conditional means given a mapped local design for every fitted block in order.</summary>
    public double[] PredictMean(DesignMatrix rows, ReadOnlySpan<GroupPredictionRows> varying, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Specification.ValidatePopulationRows(rows, offset);
        if (varying.Length != Varying.Count)
        {
            throw new ArgumentException("Supply one group mapping per fitted block.", nameof(varying));
        }

        for (var j = 0; j < varying.Length; j++)
        {
            var current = varying[j];
            if (current is null || current.Effects != Varying[j] || current.Design.RowCount != rows.RowCount)
            {
                throw new ArgumentException($"Mismatched block or rows at position {j}.", nameof(varying));
            }

            current.CheckSharedInputs(rows);
            foreach (var previous in varying[..j])
            {
                if (current.Groups.Name == previous.Groups.Name && !current.Groups.Codes.SequenceEqual(previous.Groups.Codes))
                {
                    throw new ArgumentException("Conflicting group memberships.", nameof(varying));
                }

                previous.Groups.ValidateRows(current.Design);
                current.CheckSharedInputs(previous.Design);
            }
        }

        return Predict(rows, varying, offset);
    }

    private double[] Predict(DesignMatrix rows, ReadOnlySpan<GroupPredictionRows> varying, Offset? offset)
    {
        var beta = Coefficients.AsReadOnlySpan();
        var result = new double[rows.RowCount];
        for (var i = 0; i < result.Length; i++)
        {
            var eta = TensorPrimitives.Dot(rows.RowSpan(i), beta);
            if (offset is not null)
            {
                eta += offset.Values[i];
            }

            foreach (var block in varying)
            {
                var modes = block.Effects.Modes;
                var group = block.Groups.Codes[i];
                for (var j = 0; j < block.Design.ColumnCount; j++)
                {
                    eta += block.Design[i, j] * modes[group, j];
                }
            }

            if (!double.IsFinite(eta))
            {
                if (!HasMissingInput(i, rows, varying, offset))
                {
                    throw new OverflowException($"The predictor overflowed at row {i}.");
                }

                result[i] = double.NaN;
                continue;
            }

            result[i] = Specification.Link switch
            {
                Link.Log => Math.Exp(eta),
                Link.Logit when eta < 0 => Math.Exp(eta) / (1 + Math.Exp(eta)),
                Link.Logit => 1 / (1 + Math.Exp(-eta)),
                _ => eta,
            };
            if (!double.IsFinite(result[i]))
            {
                throw new OverflowException($"The prediction overflowed at row {i}.");
            }
        }

        return result;
    }

    private static bool HasMissingInput(int i, DesignMatrix rows, ReadOnlySpan<GroupPredictionRows> varying, Offset? offset)
    {
        if (rows.RowSpan(i).Contains(double.NaN) || (offset is not null && double.IsNaN(offset.Values[i])))
        {
            return true;
        }

        foreach (var block in varying)
        {
            if (block.Design.RowSpan(i).Contains(double.NaN))
            {
                return true;
            }
        }

        return false;
    }
}
