# Axiotypic.OpenApi

ASP.NET Core cannot always infer what a custom JSON converter writes. This package describes the JSON in your
OpenAPI document so client generators can use the right types. For example, a `Tag` is a string and a `Money` value
is an object with two string properties.

## Add the schemas

This package includes the Values, Globalization and Notifications adapters. Call `AddValueTypeSchemas` for each document.

```csharp
using Axiotypic.OpenApi;
using Microsoft.Extensions.DependencyInjection;

builder.Services.AddOpenApi(options => options.AddValueTypeSchemas());
```

In F#, use `ignore` to discard the return values.

```fsharp
open Axiotypic.OpenApi
open Microsoft.Extensions.DependencyInjection

builder.Services.AddOpenApi(fun options -> options.AddValueTypeSchemas() |> ignore) |> ignore
```

## Choose individual families

To include only the mappings you need, install one or more of these packages instead. Each package has a namespace
of the same name.

| Package | Registration | Schemas |
| --- | --- | --- |
| [Axiotypic.Values.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/values/src/Axiotypic.Values.OpenApi/README.md) | `AddValuesSchemas()` | Values converters, quantities and binary values |
| [Axiotypic.Globalization.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/globalization/src/Axiotypic.Globalization.OpenApi/README.md) | `AddGlobalizationSchemas()` | Language tags, ISO codes and money |
| [Axiotypic.Notifications.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/outcomes/src/Axiotypic.Notifications.OpenApi/README.md) | `AddNotificationSchemas()` | Diagnostic codes and notification levels |

You can register values and notifications together.

```csharp
using Axiotypic.Notifications.OpenApi;
using Axiotypic.Values.OpenApi;
using Microsoft.Extensions.DependencyInjection;

builder.Services.AddOpenApi(options => options.AddValuesSchemas().AddNotificationSchemas());
```

The adapters share one transformer per document. If you replace `CreateSchemaReferenceId`, do so before the first
registration. Adding another family preserves your explicit mappings. When you map the same type or converter twice,
the last explicit mapping wins.

## Published schemas

| .NET type | Schema |
| --- | --- |
| `Identifier`, `Tag` | `string` of at most 280 or 120 characters, format `identifier` or `tag`. An unset value is an empty string. |
| `UriSlug`, `CountryCode` and other text values | `string` with a format such as `uri-slug`. Some schemas also give a maximum length. |
| `LanguageTag` | `string` of at most 35 characters, format `bcp47` |
| `CurrencyCode` | `string` of three characters, format `iso4217` |
| `Money` | `object` with the strings `amount` and `currency`. An unset value has an empty currency. |
| `DiagnosticCode` | An empty string or three or four uppercase ASCII letters followed by six to eight digits. `Notification.Code` requires a nonempty code. |
| `NotificationLevel` and types that implement `IEnumeratedValue<TSelf>` | An `enum` of JSON values when the serializer can enumerate them |
| Types that use a numeric converter, such as `JsonInt32ValueConverter<TValue>` | `integer` or `number`, with a format when one fits |
| `YearDate` | `integer` or `string` |
| `Length`, `Mass`, `Volume` | `string`, format `length`, `mass` or `volume` |
| `BinaryValue` | `string`, format `byte` |

- **Collections.** Arrays describe their elements in `items`. Dictionaries describe their values in
  `additionalProperties`. For a collection with its own converter, the adapter assumes an array if the converter
  takes both a known item type and its JSON converter as type arguments.
- **Value collections.** To describe what `ReadOnlyValueCollection<T>` and the other read-only collections in
  `Axiotypic.Collections` hold, add
  [`WithValueCollections()`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/collections/src/Axiotypic.Collections/README.md#describe-the-contents-to-systemtextjson)
  to the application's JSON type information resolver.
- **Properties.** A property with a different JSON representation or a stricter limit gets its own schema. For
  example, `JsonStringMoneyConverter` writes a string, and `[MaxLength(20)]` limits just that property. When both
  the type and property specify patterns, the property must match both.
- **Your own types.** The adapters recognize types that use the mapped Values converters. If you replace a converter,
  map its replacement to describe the JSON it writes.

## Add or replace a schema

`MapConverter` describes a converter you already use. It does not install it in the JSON serializer. For example,
if your application uses a `UnixTimeSecondsConverter` for `DateTimeOffset`, this code describes its output and
sets a new example for `Tag`.

```csharp
using Axiotypic.OpenApi;
using Axiotypic.Values;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

builder.Services.AddOpenApi(options => options.AddValueTypeSchemas(schemas => schemas
    .MapConverter(typeof(UnixTimeSecondsConverter), () => new OpenApiSchema
    {
        Type = JsonSchemaType.Integer,
        Format = "int64",
        Description = "Unix time in seconds.",
    })
    .MapType<Tag>(() => new OpenApiSchema
    {
        Type = JsonSchemaType.String,
        Format = "tag",
        MaxLength = Tag.MaxLength,
        Examples = ["news"],
    })));
```

`MapConverter` replaces the default mapping for that converter. For a type that uses the converter, `MapType`
takes precedence if the JSON types agree. A property can specify a different converter. If that converter has no
mapping, the property keeps the schema ASP.NET Core supplies, which may have no type.

Finish registration before generating documents. The generator can call a factory more than once or concurrently.
Return a new schema with a `Type` each time. The generator appends its description to any existing description.
Use only public text and examples in a document you publish.

### Nullable value types

Register the underlying type once. For example, `MapType<CurrencyCode>` covers both `CurrencyCode` and `CurrencyCode?`.
Keep the `?` on each property or collection item that allows JSON `null`.

| Language | Throws `ArgumentException` during configuration | Use instead |
| --- | --- | --- |
| C# | `schemas.MapType<CurrencyCode?>(factory)` | `schemas.MapType<CurrencyCode>(factory)` |
| F# | `schemas.MapType<Nullable<CurrencyCode>>(factory)` | `schemas.MapType<CurrencyCode>(factory)` |

If you register a converter specifically for `CurrencyCode?`, use `MapConverter` to describe its output. The
transformer cannot assume it writes the same JSON as `CurrencyCode`.
