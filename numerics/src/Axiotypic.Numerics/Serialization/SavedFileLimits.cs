// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Serialization;

/// <summary>Limits on the size of a saved file. Reading and writing apply the same limits.</summary>
/// <remarks>A file that is saved with the default limits also loads with them.</remarks>
public sealed class SavedFileLimits
{
    // The reader visits nested values recursively, so a caller cannot remove this limit.
    private const int DeepestAllowed = 256;

    /// <summary>Gets the default limits.</summary>
    public static SavedFileLimits Default { get; } = new();

    /// <summary>Gets the maximum length of the whole file in bytes. The default is 1 GiB.</summary>
    public long MaxFileBytes { get; init => field = Positive(value, long.MaxValue); } = 1L << 30;

    /// <summary>Gets the maximum length of the header in bytes. The default is 2 MiB.</summary>
    public int MaxHeaderBytes { get; init => field = (int)Positive(value, Array.MaxLength); } = 2 << 20;

    /// <summary>Gets the maximum length of the manifest in bytes. The default is 16 MiB.</summary>
    /// <remarks>The JSON parser can need about 25 times this much memory.</remarks>
    public int MaxManifestBytes { get; init => field = (int)Positive(value, Array.MaxLength); } = 16 << 20;

    /// <summary>Gets the maximum number of nested objects and arrays in the manifest, up to 256. The default is 16.</summary>
    public int MaxDepth { get; init => field = (int)Positive(value, DeepestAllowed); } = 16;

    /// <summary>Gets the maximum number of arrays, including the manifest and the checksum. The default is 4,096.</summary>
    public int MaxArrays { get; init => field = (int)Positive(value, int.MaxValue); } = 4096;

    /// <summary>Gets the maximum number of columns in a design. The default is 100,000.</summary>
    /// <remarks>
    /// A few keys in a small file can describe a very wide interaction, so the size of the file does not limit this. In a
    /// file with many designs, the limit can also cover their total. The time to load a regression fit grows with the cube
    /// of its columns. Use a lower limit for files from other people.
    /// </remarks>
    public int MaxColumns { get; init => field = (int)Positive(value, int.MaxValue); } = 100_000;

    private static long Positive(long value, long maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, maximum);
        return value;
    }
}
