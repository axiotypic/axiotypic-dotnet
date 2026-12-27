// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

public sealed partial class Model
{
    /// <summary>Declares one coefficient per design column, each with its own continuous prior.</summary>
    /// <param name="name">The name shared by the coefficients.</param>
    /// <param name="schema">The design that owns the columns and determines the order of the coefficients.</param>
    /// <param name="priors">
    /// Assignments in any order. Use the column objects from <paramref name="schema"/>. The model copies the assignments.
    /// Each distribution takes scalar inputs, which can depend on earlier parameters of this model.
    /// </param>
    /// <param name="defaultPrior">
    /// A scalar prior for an independent draw at each unassigned column. Without it, assign every column once.
    /// </param>
    /// <returns>One vector on the declared scales, in schema order.</returns>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a column is foreign, repeated or missing, or a distribution is missing, has a
    /// vector input or refers to another model.
    /// </exception>
    public CoefficientExpr CoefficientsByColumn(string name, DesignSchema schema,
        ReadOnlySpan<(DesignColumn Column, RealDistribution Prior)> priors, RealDistribution? defaultPrior = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var dimension = new Dimension("coefficient", schema.ColumnCount);
        var ordered = new RealDistribution[schema.ColumnCount];
        defaultPrior?.Validate(_owner, 1, nameof(defaultPrior));
        foreach (var (column, prior) in priors)
        {
            if (column is null || column.Owner != schema)
            {
                throw new ArgumentException("Use columns from this design schema.", nameof(priors));
            }

            if (ordered[column.Index] is not null)
            {
                throw new ArgumentException($"Column {column.Index} has more than one prior.", nameof(priors));
            }

            ArgumentNullException.ThrowIfNull(prior, nameof(priors));
            prior.Validate(_owner, 1, nameof(priors));
            ordered[column.Index] = prior;
        }

        // Finish checking the entire block before reserving its name or adding any factors.
        var transforms = new ParameterTransform[ordered.Length];
        for (var i = 0; i < ordered.Length; i++)
        {
            ordered[i] ??= defaultPrior ?? throw new ArgumentException($"Column {i} has no prior.", nameof(priors));
            transforms[i] = TransformOf(ordered[i].Support);
        }

        var mixed = transforms.AsSpan().ContainsAnyExcept(transforms[0]);
        var transform = mixed ? ParameterTransform.Mixed : transforms[0];
        var coordinates = Declare(name, dimension, transform, new ParameterPrior(Columns: ordered), schema,
            mixed ? transforms : null);
        var values = new Expr[ordered.Length];
        for (var i = 0; i < ordered.Length; i++)
        {
            var coordinate = Functions.Gather(coordinates, [i]);
            values[i] = FromCoordinates(coordinate, transforms[i]);
            AddFactor(ordered[i].LogDensity(coordinate, values[i]));
        }

        return new CoefficientExpr(schema, mixed ? Functions.Concat(values) : FromCoordinates(coordinates, transform));
    }

    internal static Expr FittedColumns(Expr coordinates, ParameterTransform[] transforms)
    {
        var values = new Expr[transforms.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = FromCoordinates(Functions.Gather(coordinates, [i]), transforms[i]);
        }

        return Functions.Concat(values);
    }
}
