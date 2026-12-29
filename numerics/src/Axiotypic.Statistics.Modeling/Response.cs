// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Observed outcomes in design row order, copied from the supplied data.</summary>
/// <remarks>
/// <para>
/// Align the observations with the design before constructing the response. Each row represents
/// one observation, including a grouped count with many trials. Missing values keep their positions.
/// The separate <see cref="MultinomialResponse"/> stores several counts per observation.
/// </para>
/// Every response is a <see cref="GaussianResponse"/>, a <see cref="BinomialResponse"/> or a
/// <see cref="PoissonResponse"/>. A C# <c>switch</c> over these types needs no other arm.
/// </remarks>
public closed partial class Response
{
    // F# ignores closed, so only the constructor keeps other assemblies from deriving there.
    private protected Response(Family family, int count, string name)
    {
        Family = family;
        Count = count;
        Name = name;
    }

    /// <summary>Gets the sampling family.</summary>
    public Family Family { get; }
    /// <summary>Gets the number of observations, including missing ones.</summary>
    public int Count { get; }
    /// <summary>Gets the input name used in diagnostics.</summary>
    public string Name { get; }

    /// <summary>Copies real observations, preserving missing values as NaN.</summary>
    public static GaussianResponse Gaussian(ReadOnlySpan<double> values) => Gaussian<double>(values);

    /// <summary>Converts observations to doubles after identifying missing values in the source type.</summary>
    public static GaussianResponse Gaussian<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        new("response", NumericInput.Copy("response", values), nameof(values));

    /// <summary>Snapshots a numeric series and its name.</summary>
    public static GaussianResponse Gaussian<T>(IReadOnlySeries<T> series) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var name = series.Name ?? "response";
        return new GaussianResponse(name, NumericInput.Copy(name, series), nameof(series));
    }
}
