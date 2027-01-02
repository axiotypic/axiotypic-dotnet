// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Builds regression predictions and comparisons from model expressions.</summary>
/// <remarks>
/// A row of the design matrix X holds the predictors for one observation. Its product with the coefficient
/// vector β is a weighted sum. For example, the row [1, x] and coefficients [a, b] give a + b x.
/// <c>LinearPredictor</c> adds the offset, group effects and any additional predictor to Xβ. <c>PredictMean</c>
/// applies <see cref="InverseLink"/> to the result. It gives a Gaussian mean, an expected Poisson count including
/// exposure, or a binomial probability per trial. For a binomial response, <see cref="Model.PredictExpectedResponse"/>
/// gives the expected number of successes at each draw and <see cref="Model.Simulate"/> draws a count.
/// </remarks>
/// <example>
/// A Gaussian model with an intercept and slope predicts a change of twice the slope
/// from x = 1 to x = 3. Record the change on each draw to keep its uncertainty.
/// <code language="csharp">
/// using System;
/// using Axiotypic.Statistics.Bayesian;
/// using Axiotypic.Statistics.Modeling;
///
/// double[] x = [1, 2, 3];
/// var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
/// var spec = new RegressionSpec(design, Response.Gaussian([2d, 3, 5]), Link.Identity);
/// var model = new Model();
/// var beta = model.Coefficients("beta", design.Schema, new Normal(0, 2));
/// model.Observe("y", spec, beta, standardDeviation: 1);
/// model.Deterministic("change", Contrast.Difference(design, 2, 0).Evaluate(beta));
/// var fit = model.Sample(new NutsOptions(42));
/// var change = fit["change"].Summary();
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
/// open Axiotypic.Statistics.Modeling
///
/// let x = [| 1.; 2.; 3. |]
/// let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan x).Build()
/// let spec = RegressionSpec(design, Response.Gaussian([| 2.; 3.; 5. |]), Link.Identity)
/// let model = Model()
/// let beta = model.Coefficients("beta", design.Schema, Normal(0., 2.))
/// model.Observe("y", spec, beta, standardDeviation = Expr.FromDouble 1.)
/// let contrast = Contrast.Difference(design, 2, 0)
/// model.Deterministic("change", contrast.Evaluate beta) |&gt; ignore
/// let fit = model.Sample(NutsOptions 42UL)
/// let change = fit["change"].Summary()
/// </code>
/// </example>
public static class RegressionExpressions
{
    /// <summary>Predicts the population quantity at each joint draw of the study coefficients.</summary>
    /// <remarks>Save this expression with <see cref="UpdateModel.Deterministic"/> and summarize the result with its draw weights.</remarks>
    /// <param name="population">The population bound to the study.</param>
    /// <param name="coefficients">The coefficients in the study's fitted coordinates.</param>
    /// <param name="newGroupEffect">One random intercept for the new group, shared across its cells.</param>
    /// <param name="freshEffects">Equally weighted fresh intercepts for integration within each draw.</param>
    /// <exception cref="ArgumentException">The schema differs or the group effects do not match the plan.</exception>
    public static Expr PopulationMean(this BoundPopulation population, CoefficientExpr coefficients,
        Expr? newGroupEffect = null, Expr? freshEffects = null)
    {
        ArgumentNullException.ThrowIfNull(population);
        return population.PopulationMeanFromLogits(Functions.Dot(population.Design, coefficients), newGroupEffect, freshEffects);
    }

    /// <summary>Predicts the population quantity from one logit per cell in plan order, at each joint draw.</summary>
    /// <remarks>
    /// Use this overload for a custom predictor. Supply any fitted effects in the logits. For cells that average over
    /// groups, draw fresh intercepts conditional on the current hyperparameters. Each contributes its own probability
    /// to the average. Two or more intercepts are required and the caller controls the accuracy of the integration.
    /// </remarks>
    /// <param name="population">The population bound to the study.</param>
    /// <param name="logits">One linear predictor per cell, before adding any fresh effects.</param>
    /// <param name="newGroupEffect">One random intercept for the new group, shared across its cells.</param>
    /// <param name="freshEffects">Equally weighted fresh intercepts for integration within each draw.</param>
    /// <exception cref="ArgumentException">The logits or group effects do not match the plan.</exception>
    public static Expr PopulationMeanFromLogits(this BoundPopulation population, Expr logits,
        Expr? newGroupEffect = null, Expr? freshEffects = null)
    {
        ArgumentNullException.ThrowIfNull(population);
        ArgumentNullException.ThrowIfNull(logits);
        var target = population.Target;
        if (logits.Length != target.Cells.Count)
        {
            throw new ArgumentException("Supply one logit for each population cell.", nameof(logits));
        }

        var hasNewGroup = target.Cells.Any(cell => cell.Group == PopulationGroup.NewGroup);
        var averagesGroups = target.Cells.Any(cell => cell.Group == PopulationGroup.AverageOverGroups);
        if (hasNewGroup ? newGroupEffect?.Length != 1 : newGroupEffect is not null)
        {
            throw new ArgumentException("Supply one fresh intercept only when the plan predicts for a new group.", nameof(newGroupEffect));
        }

        var samples = freshEffects?.Length ?? 0;
        if (averagesGroups ? samples < 2 : freshEffects is not null)
        {
            throw new ArgumentException("Supply multiple fresh intercepts only when the plan averages over groups.", nameof(freshEffects));
        }

        var weights = Expr.Constant([.. Enumerable.Range(0, target.Cells.Count).Select(target.Multiplier)]);
        if (!hasNewGroup && !averagesGroups)
        {
            return Functions.Sum(weights * Functions.Logistic(logits));
        }

        var probabilities = new Expr[target.Cells.Count];
        for (var i = 0; i < probabilities.Length; i++)
        {
            var logit = Functions.Gather(logits, [i]);
            probabilities[i] = target.Cells[i].Group switch
            {
                PopulationGroup.NewGroup => Functions.Logistic(logit + newGroupEffect!),
                PopulationGroup.AverageOverGroups => Functions.Sum(Functions.Logistic(logit + freshEffects!)) / samples,
                _ => Functions.Logistic(logit),
            };
        }

        return Functions.Sum(weights * Functions.Concat(probabilities));
    }

    /// <summary>Returns one weighted sum of coefficients per contrast row, in label order.</summary>
    /// <remarks>
    /// Each row specifies the weights in the product Lβ. For example, weights [−1, 1] give the second
    /// coefficient minus the first. For a logistic regression this difference is on the log odds scale.
    /// </remarks>
    public static Expr Evaluate(this Contrast contrast, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (contrast.Schema != coefficients.Schema)
        {
            throw new ArgumentException("The coefficients belong to a different schema.", nameof(coefficients));
        }

        return Functions.Dot(contrast.AsTensorSpan(), coefficients.Values);
    }

    /// <summary>Builds the linear predictor for each training row, including its original offset.</summary>
    /// <exception cref="ArgumentException">An argument does not match the training rows or the model.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr LinearPredictor(this RegressionSpec spec, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.BuildLinearPredictor(spec.Design, coefficients, spec.Offset, null, [], training: true).Total;
    }

    /// <summary>Builds the training linear predictor with the original offsets and additional deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <exception cref="ArgumentException">An argument does not match the training rows or the model.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr LinearPredictor(this RegressionSpec spec, CoefficientExpr coefficients, Expr additionalPredictor)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(additionalPredictor);
        return spec.BuildLinearPredictor(spec.Design, coefficients, spec.Offset, additionalPredictor, [], training: true).Total;
    }

    /// <summary>Builds the training linear predictor with the original offsets and group deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <exception cref="ArgumentException">An argument does not match the training rows or the model.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr LinearPredictor(this RegressionSpec spec, CoefficientExpr coefficients,
        IReadOnlyList<GroupEffect> varying)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(varying);
        return spec.BuildLinearPredictor(spec.Design, coefficients, spec.Offset, null, [.. varying], training: true).Total;
    }

    /// <summary>Builds the training linear predictor with offsets, group effects and additional deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <exception cref="ArgumentException">An argument does not match the training rows or the model.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr LinearPredictor(this RegressionSpec spec, CoefficientExpr coefficients, Expr additionalPredictor,
        IReadOnlyList<GroupEffect> varying)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(additionalPredictor);
        ArgumentNullException.ThrowIfNull(varying);
        return spec.BuildLinearPredictor(spec.Design, coefficients, spec.Offset, additionalPredictor, [.. varying],
            training: true).Total;
    }

    /// <summary>Builds the linear predictor for new rows using only the supplied prediction offsets.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="offset">The offsets of the new rows. Supply them only if training used the same kind of offset.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">
    /// One fitted group effect for each varying block of the specification, in the same order. Map each to the new rows
    /// with <see cref="GroupEffect.ForRows"/>. Omit it if there are no blocks.
    /// </param>
    /// <exception cref="ArgumentException">An argument does not fit the specification or the rows.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr LinearPredictor(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        spec.BuildLinearPredictor(rows, coefficients, offset, additionalPredictor, [.. varying ?? []], training: false).Total;

    /// <summary>Applies the inverse link to a complete linear predictor, element by element.</summary>
    /// <param name="spec">The specification that supplies the link.</param>
    /// <param name="linearPredictor">The predictor with any offsets and deviations already included.</param>
    /// <returns>
    /// The predictor itself for the identity link, its exponential for the log link, or the probability per trial
    /// for the logit link. The result has the same length as <paramref name="linearPredictor"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Expr InverseLink(this RegressionSpec spec, Expr linearPredictor)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(linearPredictor);
        return spec.Link switch
        {
            Link.Logit => Functions.Logistic(linearPredictor),
            Link.Log => Functions.Exp(linearPredictor),
            _ => linearPredictor,
        };
    }

    /// <summary>Builds training means with the original offsets.</summary>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients) =>
        spec.InverseLink(spec.LinearPredictor(coefficients));

    /// <summary>Builds training means with additional deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients, Expr additionalPredictor) =>
        spec.InverseLink(spec.LinearPredictor(coefficients, additionalPredictor));

    /// <summary>Builds training means conditional on the supplied group effects.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients,
        IReadOnlyList<GroupEffect> varying) =>
        spec.InverseLink(spec.LinearPredictor(coefficients, varying));

    /// <summary>Builds training means given group effects and additional deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients, Expr additionalPredictor,
        IReadOnlyList<GroupEffect> varying) =>
        spec.InverseLink(spec.LinearPredictor(coefficients, additionalPredictor, varying));

    /// <summary>Builds means for new rows using only the supplied prediction offsets.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="offset">The offsets of the new rows. Supply them only if training used the same kind of offset.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">
    /// One fitted group effect for each varying block of the specification, in the same order. Map each to the new rows
    /// with <see cref="GroupEffect.ForRows"/>. Omit it if there are no blocks.
    /// </param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    /// <exception cref="ArgumentException">An argument does not fit the specification or the rows.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr PredictMean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        spec.InverseLink(spec.LinearPredictor(rows, coefficients, offset, additionalPredictor, varying));

    internal static Expr Mean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset, Expr? additionalPredictor, ReadOnlySpan<GroupEffect> varying, RegressionNames names) =>
        spec.InverseLink(spec.BuildLinearPredictor(rows, coefficients, offset, additionalPredictor, varying, training: false,
            names).Total);

    internal static LinearPredictorExpr BuildLinearPredictor(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset, Expr? additionalPredictor, ReadOnlySpan<GroupEffect> varying, bool training, RegressionNames? names = null)
    {
        names ??= RegressionNames.Arguments;
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(coefficients);
        Expr? effects = null;
        if (varying.IsEmpty)
        {
            spec.ValidatePrediction(rows, offset, names.Offset);
        }
        else
        {
            spec.ValidatePopulationRows(rows, offset, names.Offset);
            effects = GroupEffect.Combine(spec, rows, coefficients, varying, training, names.Varying);
        }

        var population = Functions.Dot(rows, coefficients);
        var linear = population;
        if (effects is not null)
        {
            linear += effects;
        }

        if (additionalPredictor is not null)
        {
            // A constant has no owner. The caller checks the owner of the coefficients.
            if (additionalPredictor.Owner is not null && additionalPredictor.Owner != coefficients.Values.Owner)
            {
                throw new ArgumentException("Use deviations from the model of the coefficients.", names.AdditionalPredictor);
            }

            if (additionalPredictor.Length != 1 && additionalPredictor.Length != rows.RowCount)
            {
                throw new ArgumentException("Supply a common deviation or one per row.", names.AdditionalPredictor);
            }

            linear += additionalPredictor;
        }

        if (offset is null)
        {
            return new LinearPredictorExpr(linear, population);
        }

        var index = offset.Values.IndexOf(double.NaN);
        if (index >= 0)
        {
            throw new ArgumentException($"Missing '{offset.Name}' at row {index}.", names.Offset);
        }

        return new LinearPredictorExpr(linear + Expr.Constant(offset.Values), population);
    }
}
