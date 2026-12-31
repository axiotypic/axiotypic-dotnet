// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A numeric column that is not a predictor, with a type that a file can name.</summary>
internal sealed record PredictorColumn(string Name, SavedNumberType Type);

/// <summary>What intervals need besides the numbers of a prediction.</summary>
/// <param name="Factor">
/// For counts, a matrix whose product with its transpose is the covariance. For a Gaussian fit, the factor in the units of the
/// solver, or null for an intercept alone.
/// </param>
/// <param name="DegreesOfFreedom">The residual degrees of freedom of a Gaussian fit, which are positive. Zero for counts.</param>
/// <param name="ResidualNorm">The length of the Gaussian residuals.</param>
internal sealed record PredictorCovariance(ReadOnlyMemory<double>? Factor, int DegreesOfFreedom = 0, Scaled ResidualNorm = default);

/// <summary>What a <see cref="RegressionPredictor"/> and its file hold. Nothing changes the arrays.</summary>
internal sealed record PredictorState
{
    public required ModelSchema Schema { get; init; }

    public required Link Link { get; init; }

    /// <summary>Gets the draws of a posterior, or null for an estimate. The other numbers here belong to an estimate alone.</summary>
    public PredictorPosterior? Posterior { get; init; }

    public ReadOnlyMemory<double> Coefficients { get; init; }

    /// <summary>Gets what a Gaussian fit with predictors predicts from. The coefficients are only a rounded form of it.</summary>
    public MultipleLinearRegressionPredictor? Solver { get; init; }

    /// <summary>Gets the group effects of each varying block, by group and then by column.</summary>
    public IReadOnlyList<ReadOnlyMemory<double>> Effects { get; init; } = [];

    public bool IsSingular { get; init; }

    /// <summary>Gets the residual standard deviation of a Gaussian estimate, or null if it has none.</summary>
    public double? ResidualScale { get; init; }

    public PredictorCovariance? Covariance { get; init; }

    public string? ResponseName { get; init; }

    public PredictorColumn? Offset { get; init; }

    public bool IsLogExposure { get; init; }

    public PredictorColumn? Trials { get; init; }

    public PredictorLabel? Label { get; init; }

    public required string LibraryVersion { get; init; }

    /// <summary>Lists each column once, with every use of it.</summary>
    public PredictorInput[] ListInputs()
    {
        var inputs = new OrderedDictionary<string, PredictorInput>(StringComparer.Ordinal);
        foreach (var input in Designs.SelectMany(design => design.Inputs))
        {
            Add(input.Name, input.ItemType, PredictorInputRoles.Predictor);
        }

        foreach (var block in Schema.Varying)
        {
            Add(block.Groups.Name, block.Groups.KeyType, PredictorInputRoles.Group);
        }

        if (Offset is { } offset)
        {
            Add(offset.Name, offset.Type.ItemType, IsLogExposure ? PredictorInputRoles.Exposure : PredictorInputRoles.Offset);
        }

        if (Trials is { } trials)
        {
            Add(trials.Name, trials.Type.ItemType, PredictorInputRoles.Trials);
        }

        return [.. inputs.Values];

        // A group and a predictor of one name have one type. The schema checks that.
        void Add(string name, Type type, PredictorInputRoles role) =>
            inputs[name] = new PredictorInput(name, type, role | (inputs.TryGetValue(name, out var known) ? known.Roles : 0));
    }

    /// <summary>Finds a name that two columns share, as <see cref="RegressionSpec"/> does.</summary>
    /// <remarks>Only a predictor and a group can be one column.</remarks>
    public string? FindRepeatedName()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        used.UnionWith(Designs.SelectMany(design => design.Inputs).Select(input => input.Name));
        used.UnionWith(Schema.Varying.Select(block => block.Groups.Name));
        return new[] { ResponseName, Offset?.Name, Trials?.Name }.FirstOrDefault(name => name is not null && !used.Add(name));
    }

    private IEnumerable<DesignSchema> Designs => Schema.Varying.Select(block => block.Design).Prepend(Schema.Population!);
}
