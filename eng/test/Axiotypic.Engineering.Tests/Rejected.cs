// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering.Tests;

internal static class Rejected
{
    /// <summary>Asserts that a check fails with a message that starts with the reason.</summary>
    public static void With(string reason, Action check)
    {
        var exception = Assert.ThrowsAny<CheckFailedException>(check);
        Assert.StartsWith(reason, exception.Message, StringComparison.Ordinal);
    }

    /// <inheritdoc cref="With(string, Action)"/>
    public static void With<T>(string reason, Func<T> check)
    {
        With(reason, () => { _ = check(); });
    }
}
