// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Adds the likelihood of a regression, with its optional inputs in one object.</summary>
    /// <param name="name">The name of the observations.</param>
    /// <param name="spec">The design, response, link and offset.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="options">The standard deviation, your own deviations and the group effects, where the model has them.</param>
    /// <remarks>
    /// This adds the same likelihood as
    /// <see cref="Observe(string, RegressionSpec, CoefficientExpr, Expr?, Expr?, IReadOnlyList{GroupEffect}?)"/> with the same
    /// values. Prefer <c>Observe</c> when you write the values in the call. Use this one to build them elsewhere, pass them
    /// through a method or use them again. It has its own name so that a null argument of <c>Observe</c> keeps its meaning.
    /// <para>A call that fails leaves the model unchanged.</para>
    /// </remarks>
    /// <example>
    /// The same settings serve two batches of readings from one instrument.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var design = new DesignMatrixBuilder(3).Intercept().Build();
    /// var model = new Model();
    /// var beta = model.Coefficients("beta", design.Schema, new Normal(0, 10));
    /// var options = new RegressionObservationOptions { StandardDeviation = model.Parameter("noise", new HalfNormal(1)) };
    /// model.ObserveWithOptions("first", new RegressionSpec(design, Response.Gaussian([4.1, 3.8, 4.4]), Link.Identity), beta, options);
    /// model.ObserveWithOptions("second", new RegressionSpec(design, Response.Gaussian([4.0, 4.3, 3.9]), Link.Identity), beta, options);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let design = DesignMatrixBuilder(3).Intercept().Build()
    /// let readings (values: float array) = RegressionSpec(design, Response.Gaussian(ReadOnlySpan values), Link.Identity)
    /// let model = Model()
    /// let beta = model.Coefficients("beta", design.Schema, Normal(0., 10.))
    /// let options = RegressionObservationOptions(StandardDeviation = model.Parameter("noise", HalfNormal 1.))
    /// model.ObserveWithOptions("first", readings [| 4.1; 3.8; 4.4 |], beta, options)
    /// model.ObserveWithOptions("second", readings [| 4.0; 4.3; 3.9 |], beta, options)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">An argument is null, or Gaussian observations have no standard deviation.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a value is missing, or an input does not fit the specification or this model. For a
    /// setting, the error names it after the argument, such as <c>options.Varying</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public void ObserveWithOptions(string name, RegressionSpec spec, CoefficientExpr coefficients,
        RegressionObservationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ObserveRegression(name, spec, coefficients, options.StandardDeviation, options.AdditionalPredictor,
            [.. options.Varying], RegressionNames.Options);
    }

    /// <summary>Declares regression predictions for new rows, with their optional inputs in one object.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="spec">The training specification, which gives the kind of response and the link.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="options">The inputs that the new rows need, such as trials for binomial data.</param>
    /// <remarks>
    /// This declares the same outcome as
    /// <see cref="Outcome(string, RegressionSpec, DesignMatrix, CoefficientExpr, Offset?, ReadOnlySpan{int}, Expr?, Expr?, IReadOnlyList{GroupEffect}?)"/>
    /// with the same values, and adds no evidence. Prefer <c>Outcome</c> when you write the values in the call. It has its own
    /// name so that a null argument of <c>Outcome</c> keeps its meaning. For groups that the fit has not seen, use
    /// <see cref="OutcomeWithNewGroups"/>.
    /// <para>A call that fails leaves the model unchanged.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is null, or a Gaussian outcome has no standard deviation.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, or an input does not fit the specification, the rows or this model. For a setting, the
    /// error names it after the argument, such as <c>options.Trials</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public void OutcomeWithOptions(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        RegressionOutcomeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        RegressionOutcome(name, spec, rows, coefficients, options.Offset, [.. options.Trials], options.StandardDeviation,
            options.AdditionalPredictor, [.. options.Varying], RegressionNames.Options);
    }
}
