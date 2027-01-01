// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says why a study in a file has no result. It stands for the exception that the study threw.</summary>
public sealed class SavedStudyException : Exception
{
    internal SavedStudyException(string typeName, string? message)
        : base(message ?? $"The study ended with {typeName}. The file does not have the message of that exception.")
    {
        (TypeName, SavedMessage) = (typeName, message);
    }

    /// <summary>Gets the name of the type of the exception that the study threw, such as <c>InvalidOperationException</c>.</summary>
    public string TypeName { get; }

    // Null if the file leaves the message out. Another save must not take the sentence above for the message of the study.
    internal string? SavedMessage { get; }
}
