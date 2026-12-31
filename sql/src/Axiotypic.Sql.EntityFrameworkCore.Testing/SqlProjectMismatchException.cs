// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>A model does not match its SQL project. The message lists each difference.</summary>
public sealed class SqlProjectMismatchException : Exception
{
    /// <summary>Creates an exception without a message of its own.</summary>
    public SqlProjectMismatchException()
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public SqlProjectMismatchException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public SqlProjectMismatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    internal SqlProjectMismatchException(SqlProjectComparison comparison)
        : base(comparison.ToString())
    {
        Comparison = comparison;
    }

    /// <summary>
    /// The comparison that failed in <see cref="SqlProjectComparison.ThrowIfDifferent"/>, or <see langword="null"/>
    /// for an exception created directly.
    /// </summary>
    public SqlProjectComparison? Comparison { get; }
}
