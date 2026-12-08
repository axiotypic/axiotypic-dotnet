// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Common base for <see cref="Series"/> and <see cref="ReadOnlySeries"/>: carries the
/// type-erased storage metadata (<see cref="DataType"/>, <see cref="ItemType"/>,
/// <see cref="Length"/>) plus the categorical flag.
/// </summary>
public abstract class SeriesBase
{
    /// <summary>
    /// Initializes the series base with the metadata of its storage.
    /// </summary>
    /// <param name="dataType">The data type tag of the elements.</param>
    /// <param name="itemType">The CLR type of the elements.</param>
    /// <param name="length">The number of elements.</param>
    /// <exception cref="ArgumentNullException"><paramref name="itemType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    protected internal SeriesBase(SeriesDataType dataType, Type itemType, int length)
    {
        ArgumentNullException.ThrowIfNull(itemType);
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        DataType = dataType;
        ItemType = itemType;
        Length = length;
        IsNumeric = NumericsNumberHelper.IsKnownNumberType(itemType);
        IsNullable = Series.IsNullableType(dataType);
    }

    /// <summary>
    /// Gets the number of items in the series.
    /// </summary>
    public int Length { get; }

    /// <summary>
    /// Gets <see langword="true"/> when the series contains no elements.
    /// </summary>
    public bool IsEmpty => Length == 0;

    /// <summary>
    /// Indicates if the item type is a known numeric type.
    /// </summary>
    public bool IsNumeric { get; }

    /// <summary>
    /// Indicates if the item type can represent a missing (NA) value.
    /// </summary>
    public bool IsNullable { get; }

    /// <summary>
    /// Gets <see langword="true"/> when this series has a non-empty
    /// <see cref="CategorySet{T}"/> attached, restricting valid element values
    /// to the members of that set.
    /// </summary>
    public virtual bool IsCategorical { get; }

    /// <summary>
    /// Gets the type of the items in the series.
    /// </summary>
    public Type ItemType { get; }

    /// <summary>
    /// Gets the data type of the series.
    /// </summary>
    public SeriesDataType DataType { get; }
}
