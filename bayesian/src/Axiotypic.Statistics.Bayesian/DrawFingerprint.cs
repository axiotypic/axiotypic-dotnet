// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Ties a file of draws to the record of the run that made them.</summary>
internal static class DrawFingerprint
{
    /// <summary>The name of the detail of an outcome that holds the fingerprint.</summary>
    public const string Detail = "orderedDrawsSha256";

    /// <summary>Hashes the exact bits of each value, in the order of the chains, the draws and the elements.</summary>
    /// <remarks>It leaves out the shape, so compare that with the settings of the method.</remarks>
    public static string Compute(VariableDraws draws)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[checked(sizeof(double) * draws.Length)];
        for (var chain = 0; chain < draws.Chains; chain++)
        {
            for (var draw = 0; draw < draws.DrawsPerChain; draw++)
            {
                var row = draws.Row(chain, draw);
                for (var element = 0; element < row.Length; element++)
                {
                    BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(element * sizeof(double)), row[element]);
                }

                hash.AppendData(bytes);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
