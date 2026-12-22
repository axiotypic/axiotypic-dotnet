// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;

namespace Axiotypic.Generators;

/// <summary>
/// Tells apart the hint names of types that Roslyn would otherwise treat as equal, since it ignores case.
/// </summary>
internal static class HintDigest
{
    /// <summary>
    /// Gets a digest of <paramref name="identity"/> that is the same in every process.
    /// </summary>
    public static string Compute(string identity)
    {
        using var algorithm = SHA256.Create();
        return BitConverter.ToString(algorithm.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", string.Empty);
    }
}
