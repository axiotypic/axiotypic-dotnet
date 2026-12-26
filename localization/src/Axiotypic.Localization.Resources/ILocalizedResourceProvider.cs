// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Resources;

/// <summary>
/// Provides localized string and stream resources, selected by culture.
/// </summary>
public interface ILocalizedResourceProvider
{
    /// <summary>
    /// The default culture used when looking up a resource if no culture is supplied
    /// to <see cref="GetString"/> or <see cref="GetStream"/>.
    /// </summary>
    CultureInfo LookupCulture { get; }

    /// <summary>
    /// Returns the localized string resource with the given <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The resource key.</param>
    /// <param name="cultureInfo">
    /// The culture to use for the lookup; if <see langword="null"/>, <see cref="LookupCulture"/>
    /// is used.
    /// </param>
    /// <returns>The localized string value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or whitespace.</exception>
    /// <exception cref="ResourceNotFoundException">No resource with the given name exists for the resolved culture.</exception>
    /// <exception cref="InvalidOperationException">The resource is not a string.</exception>
    /// <exception cref="System.Resources.MissingManifestResourceException">
    /// The assembly has no embedded resources with the name that the provider looks for.
    /// </exception>
    string GetString(string name, CultureInfo? cultureInfo = null);

    /// <summary>
    /// Returns the localized binary stream resource with the given <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The resource key.</param>
    /// <param name="cultureInfo">
    /// The culture to use for the lookup; if <see langword="null"/>, <see cref="LookupCulture"/>
    /// is used.
    /// </param>
    /// <returns>A stream over the resource bytes. The caller owns the stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or whitespace.</exception>
    /// <exception cref="ResourceNotFoundException">No resource with the given name exists for the resolved culture.</exception>
    /// <exception cref="InvalidOperationException">The resource is not a stream.</exception>
    /// <exception cref="System.Resources.MissingManifestResourceException">
    /// The assembly has no embedded resources with the name that the provider looks for.
    /// </exception>
    Stream GetStream(string name, CultureInfo? cultureInfo = null);
}
