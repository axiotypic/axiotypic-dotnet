// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Makes a small predictor from the draws of one regression, which a program can save and use without this model.</summary>
    /// <remarks>
    /// <para>
    /// The predictor holds the coefficients in every draw, and not the training rows. Its file needs only the package
    /// Axiotypic.Statistics.Modeling. <see cref="RegressionPredictor.Predict(DataFrames.IReadOnlyDataFrame)"/> gives the average
    /// over the draws, and <see cref="RegressionPredictor.PredictDraws(DataFrames.IReadOnlyDataFrame)"/> gives the mean in each
    /// draw. The rest of the model can hold anything, but the predictor leaves it out.
    /// </para>
    /// <para>
    /// The keys of the groups stay in the file. If the training data had only one row for a group, the effect of the group
    /// describes that row.
    /// </para>
    /// <para>
    /// Before it returns, this method predicts up to 1,000 training rows with the model and with the predictor. In every draw,
    /// the two linear predictors can differ by at most a thousandth of the posterior standard deviation for the row. If every
    /// draw gives a row the same value, the limit is a millionth of the largest linear predictor. It then calculates the group
    /// effects from the numbers that new groups need, and compares these in the same way.
    /// </para>
    /// <para>
    /// If the draws came from a file, declare the same model again first. The library cannot tell whether its priors and data
    /// are the same, and <see cref="PosteriorChecks.IsModelProved"/> is then false.
    /// </para>
    /// </remarks>
    /// <param name="draws">Draws from a fit of this model, or from an update or a resample of one. The predictor leaves out draws
    /// with a weight of zero.</param>
    /// <param name="response">The name of a response that <c>Observe</c> declared from a <see cref="RegressionSpec"/>.</param>
    /// <param name="options">The names of columns, a label and the size of the numbers. Null selects the defaults.</param>
    /// <param name="cancellationToken">Cancels the evaluation, the diagnostics or the check.</param>
    /// <example>
    /// Each school can have its own average. The predictor then gives the average score of a known school.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var school = Series.Create(["A", "A", "A", "B", "B", "B"], name: "school",
    ///     categories: new CategorySet&lt;string&gt;(["A", "B"]));
    /// var score = Series.Create([11.0, 12.0, 13.0, 17.0, 18.0, 19.0], name: "score");
    /// var spec = Gaussian(score).On(Intercept + (Intercept | school));
    /// var model = new Model();
    /// var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(15, 5));
    /// var schools = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(5)));
    /// model.Observe("score", spec, beta, model.Parameter("sigma", new HalfNormal(5)), varying: [schools]);
    /// var fit = model.Sample(new NutsOptions(42));
    ///
    /// var predictor = model.Compile().ToPredictor(fit, "score");
    /// var rows = new DataFrame([Series.Create(["B", "A"], name: "school")]);
    /// Console.WriteLine(string.Join(", ", predictor.Predict(rows)));
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let school =
    ///     Series.Create([| "A"; "A"; "A"; "B"; "B"; "B" |], name = "school", categories = CategorySet&lt;string&gt;([ "A"; "B" ]))
    /// let score = Series.Create([| 11.; 12.; 13.; 17.; 18.; 19. |], name = "score")
    /// let spec = Gaussian(score).On(Intercept + Varying(Intercept, school))
    /// let model = Model()
    /// let beta = model.Coefficients("beta", spec.Design.Schema, Normal(15., 5.))
    /// let schools = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(HalfNormal 5.))
    /// model.Observe("score", spec, beta, model.Parameter("sigma", HalfNormal 5.), varying = [| schools |])
    /// let fit = model.Sample(NutsOptions 42UL)
    ///
    /// let predictor = model.Compile().ToPredictor(fit, "score")
    /// let rows = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "B"; "A" |], name = "school"))
    /// printfn "%A" (predictor.Predict rows)
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">
    /// There is no response of this name, the draws do not match the model or omit a parameter, or an option does not fit.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The predictor cannot hold the response or the draws. The message names the part. For example, the Gaussian standard
    /// deviation differs between rows, the response has an additional predictor, or the draws come from the prior or from another
    /// program.
    /// </exception>
    /// <exception cref="ArithmeticException">
    /// A number is not finite in some draw or is too large for 4 bytes, or a standard deviation is not positive.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The predictor and the model differ by too much. If the numbers take 4 bytes, center the predictors or set
    /// <see cref="PredictorOptions.UseDoublePrecision"/>.
    /// </exception>
    public RegressionPredictor ToPredictor(ParameterDraws draws, string response, PredictorOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draws);
        ArgumentNullException.ThrowIfNull(response);
        if (!Array.Exists(_observations, observed => observed.Name == response))
        {
            throw new ArgumentException($"No observed response named '{response}'.", nameof(response));
        }

        var parts = FindObserved(response).Regression ?? throw new NotSupportedException(
            $"The response '{response}' has a distribution or log likelihoods of its own. A predictor needs a response that " +
            $"Observe declared from a {nameof(RegressionSpec)}.");
        return ToPredictor(draws, parts, options ?? new PredictorOptions(), cancellationToken);
    }

    // A test gives parts with two roles swapped, which the check must find.
    internal RegressionPredictor ToPredictor(ParameterDraws draws, RegressionParts parts, PredictorOptions options,
        CancellationToken cancellationToken)
    {
        PosteriorExport.CheckSupport(draws, parts);
        var state = PosteriorExport.Describe(parts, options);
        var inputs = Bind(draws, cancellationToken);
        if (HasDifferentFittedDensity(draws))
        {
            throw new ArgumentException("The original fit and this model have different densities. Use the original compiled model.",
                nameof(draws));
        }

        var export = new PosteriorExport(draws, parts);
        Evaluate(export.Roots, export.Store);
        var isProved = draws.GetOriginalFit()?.DensityId is { } density && density == DensityId;
        var posterior = export.Build(options.UseDoublePrecision, isProved, cancellationToken);
        var check = new PosteriorExportCheck(posterior, parts);
        Evaluate(check.Roots, check.Compare);
        check.ThrowIfDifferent(export.Kept, draws.Draws);
        return new RegressionPredictor(state with { Posterior = posterior });

        // Gives the values of every root in each draw that the predictor keeps.
        void Evaluate(PosteriorRoot[] roots, Action<int, int, ReadOnlySpan<double>> record)
        {
            var plan = CompileSteps(Array.ConvertAll(roots, root => root.Values), out var size, out _, out var offsets);
            var position = new double[CoordinateCount];
            var workspace = new double[size];
            for (var i = 0; i < export.Kept.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (chain, draw) = Math.DivRem(export.Kept[i], draws.Draws);
                RestorePosition(inputs, position, chain, draw);
                Run(plan, position, workspace);
                for (var root = 0; root < roots.Length; root++)
                {
                    var values = workspace.AsSpan(offsets[root], roots[root].Values.Length);
                    if (!Numerics.VectorKernels.AllFinite(values))
                    {
                        throw new ArithmeticException($"Invalid {roots[root].Name} at chain {chain}, draw {draw}.");
                    }

                    record(i, root, values);
                }
            }
        }
    }
}
