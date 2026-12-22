// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Globalization;

/// <summary>
/// The exception that is thrown when an attempt is made to perform arithmetic
/// operations on Money values that are not denominated in the same currency.
/// </summary>
public class CurrencyMismatchException : InvalidOperationException
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="CurrencyMismatchException" />
    ///     class.
    /// </summary>
    public CurrencyMismatchException()
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="CurrencyMismatchException" />
    ///     class with a specified error message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public CurrencyMismatchException(string message) : base(message)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="CurrencyMismatchException" />
    ///     class with a specified error message and a reference to the inner exception that is
    ///     the cause of this exception.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public CurrencyMismatchException(string message, Exception innerException) : base(message, innerException)
    {
    }

    /// <summary>Throws a <see cref="CurrencyMismatchException"/>.</summary>
    [DoesNotReturn]
    [StackTraceHidden]
    public static void Throw()
    {
        throw new CurrencyMismatchException();
    }

    /// <summary>Throws a <see cref="CurrencyMismatchException"/> with the specified <paramref name="message"/>.</summary>
    [DoesNotReturn]
    [StackTraceHidden]
    public static void Throw(string message)
    {
        throw new CurrencyMismatchException(message);
    }

    /// <summary>Throws a <see cref="CurrencyMismatchException"/> wrapping <paramref name="innerException"/>.</summary>
    [DoesNotReturn]
    [StackTraceHidden]
    public static void Throw(string message, Exception innerException)
    {
        throw new CurrencyMismatchException(message, innerException);
    }
}
