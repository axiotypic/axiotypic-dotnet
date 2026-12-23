// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A way in which a model and its SQL project can differ.</summary>
public enum ModelDifferenceRule
{
    /// <summary>The model maps a table or view that the project does not declare.</summary>
    MissingTable,

    /// <summary>The model maps a column that the table or view does not declare.</summary>
    MissingColumn,

    /// <summary>
    /// The base types differ. A Unicode string in the model over a non-Unicode column is allowed, and so is a
    /// <c>(max)</c> string over a <c>json</c> column.
    /// </summary>
    ColumnType,

    /// <summary>
    /// The lengths of a string or binary column differ. A model that declares no length has <c>(max)</c>.
    /// </summary>
    Length,

    /// <summary>The precision or scale of a decimal, or the precision of a time, differs.</summary>
    Precision,

    /// <summary>
    /// Nullability differs. A nullable column with a <c>check (column is not null)</c> constraint is not nullable, and
    /// neither is one whose check has that test joined to others by AND.
    /// </summary>
    Nullability,

    /// <summary>The primary key's columns differ.</summary>
    PrimaryKey,

    /// <summary>
    /// A foreign key in the model has no constraint that references the same columns of the same table, or one that the
    /// model excludes from migrations has a constraint.
    /// </summary>
    ForeignKey,

    /// <summary>Only one side has an identity column.</summary>
    Identity,

    /// <summary>
    /// Only one side computes the column. SQL Server refuses a value that the model writes to a computed column, and
    /// the model writes none to a column that it takes for computed.
    /// </summary>
    Computed,

    /// <summary>
    /// The model maps a collection of primitive values as one JSON string, so a query over its elements does not
    /// translate. EF Core 11 does this for a collection configured with <c>Property()</c>, and not for one configured
    /// with <c>PrimitiveCollection()</c>.
    /// </summary>
    ScalarCollection,

    /// <summary>A foreign key's delete action differs. By default this is only reported.</summary>
    DeleteBehavior,

    /// <summary>
    /// The project declares a foreign key between mapped columns that the model does not have. By default this is only
    /// reported.
    /// </summary>
    UnmodeledForeignKey,

    /// <summary>One side has a fixed length and the other a variable one. By default this is only reported.</summary>
    FixedLength,

    /// <summary>
    /// A mapped table has a required column without a default that the model does not map, so an insert fails. By
    /// default this is only reported.
    /// </summary>
    UnmappedRequiredColumn,
}
