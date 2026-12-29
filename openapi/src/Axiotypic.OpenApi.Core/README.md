# Axiotypic.OpenApi.Core

This package supplies the shared ASP.NET Core schema transformer and `ValueTypeSchemaOptions`. It has no built-in
mappings. Install [Axiotypic.OpenApi](https://github.com/axiotypic/axiotypic-dotnet/blob/main/openapi/src/Axiotypic.OpenApi/README.md)
for all mappings, or choose the Values, Globalization or Notifications adapter.

The adapters share one transformer per document. Set `CreateSchemaReferenceId` before registering the first adapter.
Adding another adapter preserves your
[explicit mappings](https://github.com/axiotypic/axiotypic-dotnet/blob/main/openapi/src/Axiotypic.OpenApi/README.md#add-or-replace-a-schema).
