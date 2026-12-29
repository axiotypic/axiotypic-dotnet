// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public static partial class FrameColumnExtensions
{
    /// <summary>Orders present keys from lowest to highest, respecting a declared category order.</summary>
    public static RowSort Ascending(this ColumnRef column, MissingPlacement missing) => new(column, missing, descending: false);

    /// <summary>Orders present keys from highest to lowest, respecting a declared category order.</summary>
    public static RowSort Descending(this ColumnRef column, MissingPlacement missing) => new(column, missing, descending: true);
}
