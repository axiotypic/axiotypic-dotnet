// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>A number to save from the result of each simulated study, such as its p-value.</summary>
/// <typeparam name="TResult">The type that the analysis returns.</typeparam>
public sealed class StudyValue<TResult>
{
    /// <summary>Names a number and says how to get it.</summary>
    /// <param name="name">The name of the number in the file. You need it to read the number again.</param>
    /// <param name="read">Gets the number from a result. It can be NaN or infinite. Save true or false as 1 or 0.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or blank.</exception>
    public StudyValue(string name, Func<TResult, double> read)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(read);
        (Name, Read) = (name, read);
    }

    /// <summary>Gets the name of the number in the file.</summary>
    public string Name { get; }

    internal Func<TResult, double> Read { get; }
}
