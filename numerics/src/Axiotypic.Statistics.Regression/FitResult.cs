// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

/// <summary>A fitted model, or the reason why the data gave no estimates.</summary>
/// <remarks>
/// Match the cases to handle each reason, or call <see cref="GetFitOrThrow"/> when a failure is unexpected.
/// In F#, match <c>result.Value</c> with type tests such as <c>:? RankDeficient</c>. A successful
/// case has type <typeparamref name="TFit"/>. Include a fallback for other failures and the empty
/// case of a default value.
/// </remarks>
/// <typeparam name="TFit">The type of the fitted model.</typeparam>
/// <example>
/// A constant predictor adds no information when the design already has an intercept.
/// <code language="csharp">
/// using Axiotypic.DataFrames;
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
/// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
///
/// var x = Series.Create([2d, 2, 2], name: "x");
/// var y = Series.Create([1d, 3, 5], name: "y");
/// var result = GeneralizedLinearModel.FitGaussian(Gaussian(y).On(Intercept + x));
/// bool redundant = result is RankDeficient; // true, x is twice the intercept column
/// </code>
/// </example>
public union FitResult<TFit>(TFit, MissingData, RankDeficient, Separated, NotConverged)
    : IEquatable<FitResult<TFit>>, IContentSource where TFit : class
{
    /// <summary>Returns the fitted model, or throws an exception that gives the reason for the failure.</summary>
    /// <exception cref="InvalidOperationException">There is no fitted model.</exception>
    public TFit GetFitOrThrow() => Value as TFit ?? throw new InvalidOperationException(FailureReason);

    /// <summary>Returns the content of the fit, or one warning for a failure or an empty result.</summary>
    /// <param name="options">The formatters, culture and limits to use for the fit.</param>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Value is TFit fit ? options.GetContent(fit)
            : RichContent.Create(new CalloutBlock(CalloutKind.Warning, Explain(options.FormatProvider, forMessage: false)!));
    }

    /// <summary>Writes the fit or warning in the invariant culture. If a caller's value cannot be printed, says so.</summary>
    public override string ToString()
    {
        try
        {
            return TextContentWriter.Render(this);
        }
#pragma warning disable CA1031 // TFit can be any caller-defined class, including one whose formatter throws.
        catch (Exception)
#pragma warning restore CA1031
        {
            return "The result could not be displayed.\n";
        }
    }

    /// <summary>Whether both results hold equal cases. Two fitted models are equal only if they are the same object.</summary>
    public bool Equals(FitResult<TFit> other) => Equals(Value, other.Value);
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FitResult<TFit> other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => Value?.GetHashCode() ?? 0;
    /// <summary>Whether both results hold equal cases.</summary>
    public static bool operator ==(FitResult<TFit> left, FitResult<TFit> right) => left.Equals(right);
    /// <summary>Whether the results hold different cases.</summary>
    public static bool operator !=(FitResult<TFit> left, FitResult<TFit> right) => !left.Equals(right);

    /// <summary>Gets why there is no fit, or null if there is one.</summary>
    internal string? FailureReason => Explain(CultureInfo.InvariantCulture, forMessage: true);

    private string? Explain(IFormatProvider provider, bool forMessage) => Value switch
    {
        TFit => null,
        MissingData missing => string.Create(provider,
            $"The model was not fitted. Missing input values: {missing.Observations.Count}."),
        RankDeficient { AliasedColumn: { } column } => $"The model was not fitted. Apart from rounding, the column " +
            $"'{(forMessage ? MessageText.Describe(column.DisplayName) : column.DisplayName)}' is zero, constant or a combination of the columns before it. " +
            "If it repeats them, remove it. " +
            "If the values of this column or a column before it are close together for their size, such as time stamps, subtract " +
            "the first value from each. Beside a start time, use a duration instead of an end time.",
        RankDeficient => "The model was not fitted. The columns are linearly dependent, or too close to it for the solver, " +
            "or there are more columns than rows.",
        Separated separated => string.Create(provider,
            $"The model was not fitted. The likelihood has no finite maximum. Iterations: {separated.Iterations}."),
        NotConverged stopped => string.Create(provider,
            $"The model was not fitted. The solver did not converge. Iterations: {stopped.Iterations}."),
        _ => "The result is empty.",
    };

    internal FitStatus Status => Value switch
    {
        TFit => FitStatus.Success,
        MissingData => FitStatus.MissingData,
        RankDeficient => FitStatus.RankDeficient,
        Separated => FitStatus.Separated,
        _ => FitStatus.NotConverged,
    };

    // Passes a fit to the next step and returns any failure unchanged.
    internal FitResult<TNext> Then<TNext>(Func<TFit, FitResult<TNext>> next) where TNext : class => Value switch
    {
        TFit fit => next(fit),
        MissingData missing => missing,
        RankDeficient deficient => deficient,
        Separated separated => separated,
        NotConverged stopped => stopped,
        _ => default,
    };
}
