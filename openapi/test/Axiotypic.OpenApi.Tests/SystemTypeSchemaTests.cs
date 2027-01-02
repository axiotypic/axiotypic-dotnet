// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.OpenApi;
using Axiotypic.Values.TestValues;

namespace Axiotypic.OpenApi.Tests;

public sealed class SystemTypeSchemaTests
{
    [Fact]
    public async Task AWrappedGuidAndDateAreStringsThatFitTheirSchemas()
    {
        var document = await OpenApiDocuments.CreateAsync<Order>(options => options.AddValuesSchemas()).ConfigureAwait(true);
        var order = new Order(
            OrderNumber.FromValue(Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e")),
            ShipDate.FromValue(new DateOnly(2026, 12, 31)));
        var written = JsonSerializer.SerializeToNode(order, JsonSerializerOptions.Web)!;

        // The format is the name of the wrapper, as for every other value that is written as text.
        Check("number", "order-number", 36, "0f8fad5b-d9cb-469f-a165-70867728950e");
        Check("shipped", "ship-date", 10, "2026-12-31");

        void Check(string name, string format, int maxLength, string text)
        {
            var schema = document.Resolve(document.GetProperty<Order>(name));
            Assert.Equal("string", schema["type"]?.GetValue<string>());
            Assert.Equal(format, schema["format"]?.GetValue<string>());
            Assert.Equal(maxLength, schema["maxLength"]?.GetValue<int>());
            Assert.Equal(text, written[name]!.GetValue<string>());
            Assert.Equal(maxLength, text.Length);
        }
    }

    private sealed record Order(OrderNumber Number, ShipDate Shipped);
}
