// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Units;

/// <summary>An exception for operations involving incompatible units of measure.</summary>
public class UnitOfMeasureMismatchException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="UnitOfMeasureMismatchException"/> class.</summary>
    public UnitOfMeasureMismatchException() { }

    /// <summary>Initializes a new instance with an error message.</summary>
    /// <param name="message">The message that describes the error.</param>
    public UnitOfMeasureMismatchException(string message) : base(message) { }

    /// <summary>Initializes a new instance with an error message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public UnitOfMeasureMismatchException(string message, Exception innerException) : base(message, innerException) { }

    /// <summary>Initializes a new instance with an error message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="dataSource">This value is not used.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public UnitOfMeasureMismatchException(string message, string dataSource, Exception innerException)
        : base(message, innerException) { }
}
