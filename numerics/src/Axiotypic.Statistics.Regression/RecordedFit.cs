// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Regression;

/// <summary>A fit or rejection and the controls that produced it.</summary>
/// <typeparam name="TFit">Type of model returned on success.</typeparam>
/// <remarks>
/// Inspect <see cref="Record"/> to diagnose a rejected fit. Use <see cref="Result"/> to handle each
/// failure separately or <see cref="GetFitOrThrow"/> when a failure is unexpected.
/// </remarks>
/// <example>
/// In F#, passing an options object gives a record even if fitting fails. Match the inner result
/// to use the estimate on success. Here the model fits one probability to 9 successes in 15 trials.
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let hits = Series.Create([| 2; 3; 4 |], name = "hits")
/// let spec = Binomial(hits, 5).On(Intercept)
/// let options = CountFitOptions(MaxIterations = 80, Tolerance = 1e-10)
/// let run = GeneralizedLinearModel.FitBinomial(spec, options)
/// let status = run.Record.Status
/// let probability =
///     match run.Result.Value with
///     | :? BinomialFit as fit -&gt; Some fit.FittedValues[0]
///     | _ -&gt; None
/// </code>
/// </example>
public sealed class RecordedFit<TFit> : IContentSource where TFit : class
{
    internal RecordedFit(FitResult<TFit> result, FitRecord record)
    {
        Result = result;
        Record = record;
        record.Complete(result);
    }

    /// <summary>Gets the original result, including the detailed reason for a rejection.</summary>
    public FitResult<TFit> Result { get; }
    /// <summary>Gets the record even when there are no estimates.</summary>
    public FitRecord Record { get; }
    /// <inheritdoc cref="FitResult{TFit}.GetFitOrThrow"/>
    public TFit GetFitOrThrow() => Result.GetFitOrThrow();

    /// <summary>Returns the content of <see cref="Result"/>, which is the fit or one warning for a failure.</summary>
    /// <remarks>It leaves out <see cref="Record"/>, so read the controls and the decisions of the solver there.</remarks>
    /// <param name="options">The formatters, culture and limits to use for the result and for the fit inside it.</param>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.GetContent(Result);
    }

    /// <summary>Writes the fit or the warning in the invariant culture. The text leaves out <see cref="Record"/>.</summary>
    public override string ToString() => Result.ToString();
}
