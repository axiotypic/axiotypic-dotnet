# Axiotypic.Globalization.OpenApi

This adapter describes the JSON written for language tags, ISO country, language and currency codes, and money.
`LanguageTag` is a string with format `bcp47` and a maximum length of 35. A `Money` value is an object with `amount`
and `currency` strings. A property that uses `JsonStringMoneyConverter` is a string instead. The schemas describe the
output even though both money converters read both forms.

In ASP.NET Core, register the schemas for each document. In C# use

```csharp
using Axiotypic.Globalization.OpenApi;

builder.Services.AddOpenApi(options => options.AddGlobalizationSchemas());
```

In F# use

```fsharp
open Axiotypic.Globalization.OpenApi
open Microsoft.Extensions.DependencyInjection

builder.Services.AddOpenApi(fun options -> options.AddGlobalizationSchemas() |> ignore) |> ignore
```

You can chain registrations for several families. To register all of them with one call, use
[Axiotypic.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/openapi/src/Axiotypic.OpenApi/README.md).
The same guide shows how to override the schemas with `MapType` and `MapConverter`.
