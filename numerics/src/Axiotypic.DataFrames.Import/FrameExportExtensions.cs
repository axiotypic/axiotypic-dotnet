// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;

namespace Axiotypic.DataFrames.Import;

/// <summary>Presents a data frame to code that reads rows, such as the bulk loader of a database driver.</summary>
public static class FrameExportExtensions
{
    /// <summary>Presents the rows of a frame as one result set, starting before the first row. Copies no columns.</summary>
    /// <remarks>
    /// <para>Each field has the plain type of its column. For example, <c>NaInt&lt;int&gt;</c> becomes <see cref="int"/>.
    /// A missing value becomes <see cref="DBNull"/>. Types that databases do not share become the next type that holds
    /// every value: <see cref="sbyte"/> becomes <see cref="short"/>, <see cref="ushort"/> becomes <see cref="int"/>,
    /// <see cref="uint"/> becomes <see cref="long"/>, <see cref="ulong"/> becomes <see cref="decimal"/>,
    /// <see cref="Half"/> becomes <see cref="float"/>, <see cref="char"/> becomes <see cref="string"/> and
    /// <see cref="DateTime64"/> becomes a <see cref="DateTime"/> in UTC.</para>
    /// <para>The reader keeps the original column names. <see cref="DbDataReader.GetOrdinal"/> looks for an exact
    /// match first, then takes the first match ignoring case. The reader carries no categories, category order or
    /// value labels. <see cref="DbDataReader.GetFieldValue{T}"/>
    /// reads a number without boxing it if <c>T</c> is the type of the field.</para>
    /// </remarks>
    /// <param name="frame">The source of the rows. The reader shares its values, so do not change them until the reader is closed.</param>
    /// <param name="keepNaN">Whether a <see cref="double"/>, <see cref="float"/> or <see cref="Half"/> column supplies NaN
    /// as a number. By default NaN becomes <see cref="DBNull"/>, because SQL Server and SQLite cannot store it and PostgreSQL
    /// counts it as a value. NaN in a <c>NaFloat&lt;T&gt;</c> column always becomes <see cref="DBNull"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    /// <exception cref="ArgumentException">A column has a blank or repeated name, holds <see cref="Int128"/> or
    /// <see cref="UInt128"/>, does not supply values of the type that it reports, or differs in length from the first
    /// column.</exception>
    public static DbDataReader AsDataReader(this IReadOnlyDataFrame frame, bool keepNaN = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return new FrameDataReader(frame, keepNaN);
    }
}
