// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Starter;

/// <summary>Greets people.</summary>
public static class Greeting
{
    /// <summary>Returns a greeting for <paramref name="name"/>.</summary>
    /// <param name="name">Whom to greet.</param>
    /// <returns>The greeting.</returns>
    public static string For(string name) => $"Hello, {name}.";
}
