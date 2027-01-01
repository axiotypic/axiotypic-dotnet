// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

/// <summary>
/// Says whether a new value copies the memory that it receives or shares it.
/// </summary>
internal enum StorageMode
{
    /// <summary>
    /// The value copies the memory. A later change to the memory does not reach it.
    /// </summary>
    Copy,

    /// <summary>
    /// The value uses the memory itself. Nothing may change the memory afterwards.
    /// </summary>
    Share,
}
