# Axiotypic.OpenApi

Use this package in an ASP.NET Core application to describe Axiotypic value types correctly in its OpenAPI documents.

Value types such as `Tag` and `Money` have their own JSON converters. ASP.NET Core cannot see what a converter writes, so
it publishes their schemas without a type, and generated clients treat the values as unknown. This package publishes
what is written: a string with a format, a number, a list of allowed values, or an object with its members.

## Add the schemas

This package includes the Values, Globalization and Notifications adapters. Call `AddValueTypeSchemas` for each document.

```csharp
using Axiotypic.OpenApi;

builder.Services.AddOpenApi(options => options.AddValueTypeSchemas());
```

In F# use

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

For example, to describe values and notifications together, use

```csharp
using Axiotypic.Notifications.OpenApi;
using Axiotypic.Values.OpenApi;

builder.Services.AddOpenApi(options => options.AddValuesSchemas().AddNotificationSchemas());
```

The adapters share one transformer per document. If you replace `CreateSchemaReferenceId`, do so before the first
registration. Adding another family preserves your explicit mappings. When you map the same type or converter twice,
the last explicit mapping wins.

## Published schemas

| .NET type | Schema |
| --- | --- |
| `Identifier`, `Tag`, `UriSlug`, `CountryCode` and other text values | `string`, with a format named after the type, such as `uri-slug`, and any maximum length |
| `LanguageTag` | `string` of at most 35 characters, format `bcp47` |
| `CurrencyCode` | `string` of three characters, format `iso4217` |
| `Money` | `object` with the strings `amount` and `currency`. An unset value has an empty currency. |
| `DiagnosticCode` | `string` with a pattern and length limits |
| `NotificationLevel`, and types that implement `IEnumeratedValue<TSelf>` | The allowed values, as `enum` |
| Types that use a numeric converter, such as `JsonInt32ValueConverter<TValue>` | `integer` or `number`, with its format |
| `YearDate` | `integer` or `string` |
| `Length`, `Mass`, `Volume` | `string`, format `length`, `mass` or `volume` |
| `BinaryValue` | `string`, format `byte` |

- **Collections.** An array of value types says what its items are, including a collection whose own converter takes the
  item's converter as a type argument.
- **Value collections.** To describe what `ReadOnlyValueCollection<T>` and the other read-only collections in
  `Axiotypic.Collections` hold, add
  [`WithValueCollections()`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/collections/src/Axiotypic.Collections/README.md#describe-the-contents-to-systemtextjson)
  to the application's JSON options.
- **Converters on properties.** A property can name another converter, such as `JsonStringMoneyConverter`. Its schema
  describes what that converter writes, and is written in place instead of referring to the type's component.
- **Limits on properties.** A property can be stricter than its type, for example with `[MaxLength(20)]`. Its schema has
  the stricter limit, and is written in place too.
- **Your own types.** A value type that uses a converter from `Axiotypic.Values` needs no more setup.

## Add or replace a schema

To describe your own converters, or to change a schema, map them. This example describes a converter that writes a
`DateTimeOffset` as a number, and gives `Tag` another example:

```csharp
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
        Examples = ["news"],
    })));
```

Each call to the function must return a new schema, and the schema needs a type. Its description is added after the one
that the type or property already has.

### Nullable value types

Register the underlying type once. For example, `MapType<CurrencyCode>` covers both `CurrencyCode` and `CurrencyCode?`.
Keep the `?` on each property or collection item that allows JSON `null`.

| Language | Throws `ArgumentException` during configuration | Use instead |
| --- | --- | --- |
| C# | `schemas.MapType<CurrencyCode?>(factory)` | `schemas.MapType<CurrencyCode>(factory)` |
| F# | `schemas.MapType<Nullable<CurrencyCode>>(factory)` | `schemas.MapType<CurrencyCode>(factory)` |

If you registered both types, keep the factory you want for both uses and remove the duplicate registration.
