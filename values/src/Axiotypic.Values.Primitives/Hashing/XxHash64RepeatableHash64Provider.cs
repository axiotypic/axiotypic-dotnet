// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Hashing;

namespace Axiotypic.Values.Primitives.Hashing;

/// <summary>
/// A <see cref="RepeatableHash64Provider"/> that produces 64-bit hashes using the XxHash64 algorithm.
/// </summary>
public class XxHash64RepeatableHash64Provider : RepeatableHash64Provider
{
    /// <inheritdoc/>
    protected override ulong GetRepeatableHashCodeCore(ReadOnlySpan<byte> value)
    {
        return XxHash64.HashToUInt64(value);
    }
}
