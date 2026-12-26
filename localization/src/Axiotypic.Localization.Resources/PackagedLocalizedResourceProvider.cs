// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Resources;

namespace Axiotypic.Localization.Resources;

/// <summary>
/// Looks up packaged resources with a <see cref="System.Resources.ResourceManager"/>.
/// </summary>
/// <remarks>
/// Supply the resource manager in a subclass or use <see cref="ResourceProviderAttribute"/>
/// with the localization generator.
/// </remarks>
public abstract class PackagedLocalizedResourceProvider() : ILocalizedResourceProvider
{
    /// <summary>
    /// The underlying <see cref="System.Resources.ResourceManager"/> that supplies resources.
    /// </summary>
    protected abstract ResourceManager ResourceManager { get; }

    /// <summary>
    /// The culture used to format interpolated values in <see cref="GetFormattedString(string, ReadOnlySpan{object?})"/>.
    /// Defaults to <see cref="CultureInfo.CurrentCulture"/> when no value has been set.
    /// </summary>
    [AllowNull]
    [field: AllowNull, MaybeNull]
    public virtual CultureInfo PresentationCulture
    {
        get => field ?? CultureInfo.CurrentCulture;
        protected set;
    }

    /// <summary>
    /// The culture used when looking up a resource key if no explicit culture is supplied.
    /// Defaults to <see cref="CultureInfo.CurrentUICulture"/> when no value has been set.
    /// </summary>
    [AllowNull]
    [field: AllowNull, MaybeNull]
    public virtual CultureInfo LookupCulture
    {
        get => field ?? CultureInfo.CurrentUICulture;
        protected set;
    }

    /// <summary>
    /// Looks up a composite format string using <see cref="LookupCulture"/> and formats
    /// its arguments using <see cref="PresentationCulture"/>.
    /// </summary>
    /// <param name="name">The resource key.</param>
    /// <param name="args">The arguments to substitute into the format string.</param>
    /// <returns>The formatted message.</returns>
    /// <inheritdoc cref="GetFormattedString(string, CultureInfo, ReadOnlySpan{object})" path="/exception"/>
    public string GetFormattedString(string name, params ReadOnlySpan<object?> args)
    {
        return GetFormattedString(name, null, args);
    }

    /// <summary>
    /// Looks up a composite format string and substitutes values for numbered placeholders.
    /// </summary>
    /// <param name="name">The resource key.</param>
    /// <param name="cultureInfo">
    /// Culture used both for the resource lookup and for formatting the arguments.
    /// If <see langword="null"/>, the resource is looked up using <see cref="LookupCulture"/>
    /// and arguments are formatted using <see cref="PresentationCulture"/>.
    /// </param>
    /// <param name="args">The arguments to substitute into the format string.</param>
    /// <returns>The formatted message.</returns>
    /// <exception cref="FormatException">The format string is invalid or an argument index is out of range.</exception>
    /// <inheritdoc cref="ILocalizedResourceProvider.GetString" path="/exception"/>
    public string GetFormattedString(string name, CultureInfo? cultureInfo, params ReadOnlySpan<object?> args)
    {
        var format = GetString(name, cultureInfo);
        return string.Format(cultureInfo ?? PresentationCulture, format, args);
    }

    /// <inheritdoc />
    public string GetString(string name, CultureInfo? cultureInfo = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        cultureInfo ??= LookupCulture;
        return ResourceManager.GetString(name, cultureInfo) ?? throw new ResourceNotFoundException(name);
    }

    /// <inheritdoc />
    public Stream GetStream(string name, CultureInfo? cultureInfo = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        cultureInfo ??= LookupCulture;
        return ResourceManager.GetStream(name, cultureInfo) ?? throw new ResourceNotFoundException(name);
    }
}
