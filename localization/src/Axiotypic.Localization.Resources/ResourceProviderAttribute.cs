// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Resources;

/// <summary>
/// Marks a partial class for the localization generator, which adds a method for each resource key.
/// </summary>
/// <param name="resource">
/// The marker type beside the neutral <c>.restext</c> file with the same name.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="resource"/> is null.</exception>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ResourceProviderAttribute(Type resource) : Attribute
{
    /// <summary>The resource type whose keys this provider exposes.</summary>
    public Type Resource { get; } = resource ?? throw new ArgumentNullException(nameof(resource));
}
