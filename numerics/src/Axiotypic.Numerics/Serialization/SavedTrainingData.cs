// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Serialization;

/// <summary>Says what a saved file keeps from the training rows.</summary>
internal enum SavedTrainingData
{
    /// <summary>Fitted results only, such as centers and category keys.</summary>
    None,
    /// <summary>Also values computed from the rows that are not themselves results, such as cross products.</summary>
    Derived,
    /// <summary>Also training inputs or responses.</summary>
    Rows,
}
