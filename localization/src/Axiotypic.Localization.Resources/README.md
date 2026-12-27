# Axiotypic.Localization.Resources

This .NET 11 library supplies the marker attribute and runtime types for
[Axiotypic.Localization.Generators](https://github.com/axiotypic/axiotypic-dotnet/blob/main/localization/src/Axiotypic.Localization.Generators/README.md).
The generator guide shows how to embed a neutral file, add a translation and call a typed method.

## Look up a resource

`ILocalizedResourceProvider` exposes `GetString` and `GetStream`. Each takes a key and an optional
culture. The caller disposes any stream it opens. If the resource manager finds no value for the key
after trying the fallback cultures, the provider throws `ResourceNotFoundException`. If the value is not
of the kind that the method returns, the provider throws `InvalidOperationException`. If the manager's
base name matches no embedded file, the provider throws `MissingManifestResourceException`. A null key throws
`ArgumentNullException`. An empty or blank key throws `ArgumentException`.

The missing-resource message includes the key. The provider escapes control characters and line separators. Keep
private data out of keys if you log these exceptions.

`PackagedLocalizedResourceProvider` uses `System.Resources.ResourceManager`. A generated provider
supplies the resource manager. You can also supply it in a subclass.

```csharp
using System.Resources;
using Axiotypic.Localization.Resources;

internal sealed class Messages(ResourceManager manager) : PackagedLocalizedResourceProvider
{
    protected override ResourceManager ResourceManager => manager;
}
```

`LookupCulture` defaults to the current UI culture. `PresentationCulture` defaults to the current culture. Pass a
culture to override both for one call. This leaves the settings on a shared provider unchanged.

Use `GetFormattedString` with .NET composite formats such as `{0:N2}`. A malformed format or a missing argument throws
`FormatException`. To format a culture as the first value, use `args: [culture]` so the call selects the intended
overload. For named placeholders such as `{amount:decimal}`, call the generated method.
