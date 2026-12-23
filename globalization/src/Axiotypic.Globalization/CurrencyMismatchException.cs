// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization;

/// <summary>
/// The exception that is thrown when <see cref="Money"/> values in different currencies are added, subtracted or ordered.
/// </summary>
public class CurrencyMismatchException : InvalidOperationException
{
    /// <summary>Initializes a new instance.</summary>
    public CurrencyMismatchException()
    {
    }

    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message that describes the error.</param>
    public CurrencyMismatchException(string message) : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public CurrencyMismatchException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
