// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A numeric input with the center and divisor fixed at training time.</summary>
/// <remarks>
/// The encoded value is (value − <see cref="Center"/>) / <see cref="Divisor"/>. The same numbers
/// apply to every prediction row, even when the new observations have a different mean or spread.
/// </remarks>
public sealed class ContinuousInput<T> : DesignInput where T : struct, INumberBase<T>
{
    internal ContinuousInput(string name, double[] values, Center center, Scale scale)
        : base(name, typeof(T), 1)
    {
        Center = center.Learn ? Stats.Mean<double>(values) : center.Value;
        if (!double.IsFinite(Center))
        {
            throw new ArgumentException($"The center for '{MessageText.Describe(name)}' must be finite.",
                nameof(center));
        }

        if (scale.Learn && values.Length < 2)
        {
            throw new ArgumentException("Sample scaling needs at least two observations.", nameof(scale));
        }

        Divisor = scale.Learn ? Stats.StandardDeviation<double>(values)
            : scale.Divisor;
        if (!double.IsFinite(Divisor) || Divisor <= 0)
        {
            throw new ArgumentException($"The divisor for '{MessageText.Describe(name)}' must be finite and positive.",
                nameof(scale));
        }
    }

    /// <summary>Gets the subtracted training value.</summary>
    public double Center { get; }
    /// <summary>Gets the positive divisor.</summary>
    public double Divisor { get; }

    internal override TermKind TermKind => TermKind.Continuous;
    internal override double ReadGroupKey(GroupIndex groups, int row, string parameter) =>
        double.CreateChecked(groups.KeyAt<T>(row, parameter));
    internal override bool SameTransform(DesignInput other) =>
        other is ContinuousInput<T> numeric && Center == numeric.Center && Divisor == numeric.Divisor;
    internal override double[] Read(IReadOnlySeries data) =>
        NumericInput.Copy(Name, data.RequireType<T>(Name, nameof(data)), nameof(data));
    internal override void CheckSaved() => _ = SavedNumberType.Of<T>(Name);
    internal override void Write(Utf8JsonWriter writer) => SavedNumberType.Of<T>(Name).Write(writer, this);

    internal override bool TryEncode(double value, Span<double> columns)
    {
        var difference = value - Center;
        var result = double.IsInfinity(difference) ? (value / Divisor) - (Center / Divisor) : difference / Divisor;
        columns[0] = result;
        return !double.IsInfinity(result);
    }
}
