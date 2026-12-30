// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The name, type and use of a column that an <see cref="IFramePredictor"/> reads. It never changes.</summary>
public sealed class PredictorInput : IFrameField
{
    private const PredictorInputRoles All = PredictorInputRoles.Predictor | PredictorInputRoles.Group |
        PredictorInputRoles.Offset | PredictorInputRoles.Exposure | PredictorInputRoles.Trials;

    /// <summary>Describes one column.</summary>
    /// <param name="name">The exact name of the column.</param>
    /// <param name="itemType">The exact type of its elements.</param>
    /// <param name="roles">At least one use.</param>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    /// <exception cref="ArgumentNullException">The name or the type is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no role, or an unknown one.</exception>
    public PredictorInput(string name, Type itemType, PredictorInputRoles roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(itemType);
        if (roles == PredictorInputRoles.None || (roles & ~All) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(roles), roles, "Give the input at least one known role.");
        }

        (Name, ItemType, Roles) = (name, itemType, roles);
    }

    /// <summary>Gets the name of the column. Upper and lower case differ.</summary>
    public string Name { get; }

    /// <summary>Gets the type that the elements of the column must have. No other type is converted to it.</summary>
    public Type ItemType { get; }

    /// <summary>Gets what the model uses the column for.</summary>
    public PredictorInputRoles Roles { get; }
}
