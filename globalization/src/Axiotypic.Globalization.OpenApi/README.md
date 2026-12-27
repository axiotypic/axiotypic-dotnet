# Axiotypic.Globalization.OpenApi

This adapter describes language tags, ISO country, language and currency codes, and money. It includes the converters
these types use, so you can install it on its own. A `Money` value is an object with `amount` and `currency` strings.
A property that uses `JsonStringMoneyConverter` is a string instead.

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
