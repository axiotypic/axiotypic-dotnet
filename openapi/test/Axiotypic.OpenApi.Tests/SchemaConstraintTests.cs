// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Axiotypic.Notifications;
using Axiotypic.Values.TestValues;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

public sealed class SchemaConstraintTests
{
    [Fact]
    public async Task A_pattern_on_a_property_and_the_type_pattern_both_apply()
    {
        var document = await OpenApiDocuments.CreateAsync<Codes>(options => options.AddValueTypeSchemas()).ConfigureAwait(true);
        var local = document.GetProperty<Codes>("local");
        var shared = document.Resolve(document.GetProperty<Codes>("code"));

        Assert.NotNull(shared["pattern"]);
        Assert.True(JsonNode.DeepEquals(shared["pattern"], local["pattern"]));
        Assert.Equal("^ABC[0-9]{6}$", local["allOf"]?[0]?["pattern"]?.GetValue<string>());
        Assert.Null(shared["allOf"]);
    }

    [Fact]
    public async Task Numeric_limits_that_cannot_be_combined_still_apply_together()
    {
        var document = await OpenApiDocuments.CreateAsync<Numbers>(options =>
        {
            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonPropertyInfo?.Name == "value")
                {
                    schema.Minimum = "1e-40";
                    schema.Maximum = "1e40";
                    schema.MultipleOf = 3;
                }

                return Task.CompletedTask;
            });
            options.AddValueTypeSchemas(schemas => schemas.MapType<UInt16Value>(() => new()
            {
                Type = JsonSchemaType.Integer,
                Minimum = "0",
                Maximum = "2e40",
                MultipleOf = 2,
            }));
        }).ConfigureAwait(true);

        var value = document.GetProperty<Numbers>("value");
        Assert.Equal(2, value["multipleOf"]?.GetValue<int>());
        Assert.Equal(3, value["allOf"]?[0]?["multipleOf"]?.GetValue<int>());
        Assert.Equal(1e-40, value["allOf"]?[0]?["minimum"]?.GetValue<double>());
        Assert.Equal(1e40, value["allOf"]?[0]?["maximum"]?.GetValue<double>());
        Assert.Null(document.Resolve(document.GetProperty<Numbers>("other"))["allOf"]);
    }

    private sealed record Numbers(UInt16Value Value, UInt16Value Other);

    private sealed record Codes(
        [property: RegularExpression("^ABC[0-9]{6}$")] DiagnosticCode Local,
        DiagnosticCode Code);
}
