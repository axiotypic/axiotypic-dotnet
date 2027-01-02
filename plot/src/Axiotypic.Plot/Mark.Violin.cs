// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Plot;

public static partial class Mark
{
    // The types of the values and the presence of categories separate the overloads, so a later optional parameter cannot make a
    // call match two of them.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Copies a numeric sample for one vertical violin plot. Missing values fail preparation.</summary>
    /// <inheritdoc cref="Violin{TKey, T}(Column{TKey}, Column{T}, MissingObservationHandling, ViolinOptions?)" path="/remarks"/>
    /// <param name="values">The sample.</param>
    /// <param name="options">The scale and the density options, or null for equal areas and the default density.</param>
    /// <exception cref="ArgumentNullException">The array or the density options are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale or a density option is invalid.</exception>
    public static Layer Violin<T>(T[] values, ViolinOptions? options = null)
        where T : notnull
    {
        return Violin(Column.Copy(values), MissingObservationHandling.Reject, options);
    }

    /// <summary>Draws one violin for a numeric sample.</summary>
    /// <inheritdoc cref="Violin{TKey, T}(Column{TKey}, Column{T}, MissingObservationHandling, ViolinOptions?)" path="/remarks"/>
    /// <param name="values">The sample.</param>
    /// <param name="missing">Whether to refuse missing values or leave them out.</param>
    /// <param name="options">The scale and the density options, or null for equal areas and the default density.</param>
    /// <exception cref="ArgumentNullException">The column or the density options are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale, the missing value policy or a density option is invalid.</exception>
    public static Layer Violin<T>(Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject, ViolinOptions? options = null)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return Violin(Column.Share<string>([.. Enumerable.Repeat("Sample", values.Values.Length)]), values, missing, options);
    }

    /// <summary>Copies numeric observations for a vertical violin per category. Missing rows fail preparation.</summary>
    /// <inheritdoc cref="Violin{TKey, T}(Column{TKey}, Column{T}, MissingObservationHandling, ViolinOptions?)" path="/remarks"/>
    /// <param name="categories">The category of each observation.</param>
    /// <param name="values">The observations.</param>
    /// <param name="options">The scale and the density options, or null for equal areas and the default density.</param>
    /// <exception cref="ArgumentNullException">An array or the density options are null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale or a density option is invalid.</exception>
    public static Layer Violin<TKey, T>(TKey[] categories, T[] values, ViolinOptions? options = null)
        where TKey : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(values);
        return Violin(Column.Copy(categories), Column.Copy(values), MissingObservationHandling.Reject, options);
    }

    /// <summary>Draws the shape of the density of each observed category, with its median and middle half.</summary>
    /// <remarks>
    /// <para>
    /// The outline mirrors the curve from <see cref="KernelDensity"/>. Without limits, it goes four bandwidths beyond the values.
    /// The bar goes from the lower to the upper quartile of the values, and the dot marks their median. All three use
    /// <see cref="QuantileMethod.Linear"/>, like a box plot.
    /// </para>
    /// <para>
    /// A category with fewer than ten values, or with equal values only, shows each value as a point. Equal values stand
    /// side by side. So few values say little about a shape. The vertical axis must be linear.
    /// </para>
    /// </remarks>
    /// <param name="categories">The category of each observation.</param>
    /// <param name="values">The observations.</param>
    /// <param name="missing">Whether to refuse a row without a category or a value, or leave it out.</param>
    /// <param name="options">The scale and the density options, or null for equal areas and the default density.</param>
    /// <exception cref="ArgumentNullException">A column or the density options are null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale, the missing value policy or a density option is invalid.</exception>
    public static Layer Violin<TKey, T>(
        Column<TKey> categories, Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject, ViolinOptions? options = null)
        where TKey : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(values);
        CheckMissing(missing);
        CheckSampleLengths(categories.Values.Length, values.Values.Length);
        options ??= new();
        if (!Enum.IsDefined(options.Scale))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Scale, "Choose equal areas or equal widths.");
        }

        ArgumentNullException.ThrowIfNull(options.Density, nameof(options));

        // The estimator checks its options before it looks at the sample. A missing value then ends the call.
        _ = KernelDensity.Estimate<double>([double.NaN], options.Density);
        return new(new ViolinData<TKey, T>(categories, values, missing, options));
    }

#pragma warning restore RS0026
}

internal sealed record ViolinData<TKey, T>(
    Column<TKey> Categories, Column<T> Values, MissingObservationHandling Missing, ViolinOptions Options) : MarkData
    where TKey : notnull
    where T : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Violin(layer, this);
}
