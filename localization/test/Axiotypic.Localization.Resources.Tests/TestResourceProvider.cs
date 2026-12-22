// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Resources;

namespace Axiotypic.Localization.Resources;

/// <summary>
/// Concrete <see cref="PackagedLocalizedResourceProvider"/> backed by a
/// <see cref="StubResourceManager"/>. Provides hooks for tests to set
/// <see cref="PackagedLocalizedResourceProvider.LookupCulture"/> and
/// <see cref="PackagedLocalizedResourceProvider.PresentationCulture"/>, which have
/// <c>protected</c> setters on the base type.
/// </summary>
internal sealed class TestResourceProvider : PackagedLocalizedResourceProvider
{
    private readonly ResourceManager _resourceManager;

    public TestResourceProvider(ResourceManager resourceManager)
    {
        _resourceManager = resourceManager;
    }

    protected override ResourceManager ResourceManager => _resourceManager;

    public void SetLookupCulture(CultureInfo? value)
    {
        LookupCulture = value;
    }

    public void SetPresentationCulture(CultureInfo? value)
    {
        PresentationCulture = value;
    }
}
