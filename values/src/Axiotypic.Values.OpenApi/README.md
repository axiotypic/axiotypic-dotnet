# Axiotypic.Values.OpenApi

This adapter describes identifiers, tags, dates, quantities, binary values and types that use the Values JSON converters.
For example, a `Tag` is a string with the format `tag`, and a `Mass` is a string such as `76.5g`.

In ASP.NET Core, register the schemas for each document. In C# use

```csharp
using Axiotypic.Values.OpenApi;

builder.Services.AddOpenApi(options => options.AddValuesSchemas());
```

In F# use

```fsharp
open Axiotypic.Values.OpenApi
open Microsoft.Extensions.DependencyInjection

builder.Services.AddOpenApi(fun options -> options.AddValuesSchemas() |> ignore) |> ignore
```

You can chain registrations for several families. To register all of them with one call, use
[Axiotypic.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/openapi/src/Axiotypic.OpenApi/README.md).
The same guide shows how to override the schemas with `MapType` and `MapConverter`.
