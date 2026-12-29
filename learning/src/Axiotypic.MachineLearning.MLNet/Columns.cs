// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Finds and reads columns with one value per row.</summary>
internal static class Columns
{
    /// <summary>Finds a column by name. If several share the name, ML.NET hides all but the last.</summary>
    public static DataViewSchema.Column Find(DataViewSchema schema, string name,
        [CallerArgumentExpression(nameof(name))] string? parameterName = null)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        return schema.GetColumnOrNull(name) ?? throw new ArgumentException($"The view has no column '{name}'.", parameterName);
    }

    public static void CheckNumber(DataViewSchema.Column column, string parameterName)
    {
        if (column.Type is KeyDataViewType)
        {
            throw new ArgumentException($"Column '{column.Name}' holds keys, which are categories and not quantities.",
                parameterName);
        }

        if (column.Type != NumberDataViewType.Single && column.Type != NumberDataViewType.Double)
        {
            throw new ArgumentException($"Column '{column.Name}' has type {column.Type}. Expected Single or Double.",
                parameterName);
        }
    }

    public static Func<double> Number(DataViewRow row, DataViewSchema.Column column)
    {
        return column.Type.RawType == typeof(float) ? Read<float>(value => value) : Read<double>(value => value);

        Func<double> Read<T>(Func<T, double> widen)
        {
            var getter = row.GetGetter<T>(column);
            return () =>
            {
                T value = default!;
                getter(ref value);
                var number = widen(value);
                return double.IsFinite(number)
                    ? number
                    : throw new InvalidDataException($"Column '{column.Name}' at row {row.Position} must be finite.");
            };
        }
    }

    /// <summary>Gives a getter its public type, or says which type the column has.</summary>
    public static ValueGetter<TValue> Cast<TValue>(Delegate getter, DataViewSchema.Column column) =>
        getter as ValueGetter<TValue> ?? throw new InvalidOperationException(
            $"Column '{column.Name}' has type {column.Type}, so it has no values of type {typeof(TValue)}.");
}
