// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Says whether a new collection copies the list or set that it receives, or takes it over.
/// </summary>
public enum CollectionOwnership
{
    /// <summary>
    /// The new collection copies the items. The caller can go on using the original.
    /// </summary>
    Copy,

    /// <summary>
    /// The new collection stores its items in the original, without a copy. The caller must not use the original again.
    /// </summary>
    Transfer,
}
