// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;

namespace Axiotypic.Notifications.Tests;

public class NotificationTests
{
    [Fact]
    public void Create_Error()
    {
        var notification = Notification.Error("CODE123456", "Message");
        Assert.Equal("CODE123456", notification.Code);
        Assert.Equal("Message", notification.Message);
        Assert.Equal(NotificationLevel.Error, notification.Level);
    }

    [Fact]
    public void Create_Information()
    {
        var notification = Notification.Information("CODE123456", "Message");
        Assert.Equal("CODE123456", notification.Code);
        Assert.Equal("Message", notification.Message);
        Assert.Equal(NotificationLevel.Information, notification.Level);
    }

    [Fact]
    public void Create_Trace()
    {
        var notification = Notification.Trace("CODE123456", "Message");
        Assert.Equal("CODE123456", notification.Code);
        Assert.Equal("Message", notification.Message);
        Assert.Equal(NotificationLevel.Trace, notification.Level);
    }

    [Fact]
    public void Create_Debug()
    {
        var notification = Notification.Debug("CODE123456", "Message");
        Assert.Equal("CODE123456", notification.Code);
        Assert.Equal("Message", notification.Message);
        Assert.Equal(NotificationLevel.Debug, notification.Level);
    }

    [Fact]
    public void Create_Critical()
    {
        var notification = Notification.Critical("CODE123456", "Message");
        Assert.Equal("CODE123456", notification.Code);
        Assert.Equal("Message", notification.Message);
        Assert.Equal(NotificationLevel.Critical, notification.Level);
    }

    [Fact]
    public void Create_Warning()
    {
        var notification = Notification.Warning("CODE123456", "Message");
        Assert.Equal("CODE123456", notification.Code);
        Assert.Equal("Message", notification.Message);
        Assert.Equal(NotificationLevel.Warning, notification.Level);
    }

    [Fact]
    public void Create_InvalidLevel_ThrowsArgumentOutOfRange()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => new Notification("CODE123456", (NotificationLevel)999, "Message"));
    }

    [Fact]
    public void Create_NullMessage_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => new Notification("CODE123456", NotificationLevel.Information, null!));
    }

    [Fact]
    public void Create_EmptyMessage_Throws()
    {
        _ = Assert.Throws<ArgumentException>(
            () => new Notification("CODE123456", NotificationLevel.Information, string.Empty));
    }

    [Fact]
    public void Create_NullCodeString_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => new Notification((string)null!, NotificationLevel.Information, "Message"));
    }

    [Fact]
    public void Create_DiagnosticCodeOverload_Trace()
    {
        var code = new DiagnosticCode("CODE123456");
        var notification = Notification.Trace(code, "Message");
        Assert.Equal(code, notification.Code);
        Assert.Equal(NotificationLevel.Trace, notification.Level);
    }

    [Fact]
    public void Create_DiagnosticCodeOverload_Debug()
    {
        var code = new DiagnosticCode("CODE123456");
        var notification = Notification.Debug(code, "Message");
        Assert.Equal(code, notification.Code);
        Assert.Equal(NotificationLevel.Debug, notification.Level);
    }

    [Fact]
    public void Create_DiagnosticCodeOverload_Information()
    {
        var code = new DiagnosticCode("CODE123456");
        var notification = Notification.Information(code, "Message");
        Assert.Equal(code, notification.Code);
        Assert.Equal(NotificationLevel.Information, notification.Level);
    }

    [Fact]
    public void Create_DiagnosticCodeOverload_Warning()
    {
        var code = new DiagnosticCode("CODE123456");
        var notification = Notification.Warning(code, "Message");
        Assert.Equal(code, notification.Code);
        Assert.Equal(NotificationLevel.Warning, notification.Level);
    }

    [Fact]
    public void Create_DiagnosticCodeOverload_Error()
    {
        var code = new DiagnosticCode("CODE123456");
        var notification = Notification.Error(code, "Message");
        Assert.Equal(code, notification.Code);
        Assert.Equal(NotificationLevel.Error, notification.Level);
    }

    [Fact]
    public void Create_DiagnosticCodeOverload_Critical()
    {
        var code = new DiagnosticCode("CODE123456");
        var notification = Notification.Critical(code, "Message");
        Assert.Equal(code, notification.Code);
        Assert.Equal(NotificationLevel.Critical, notification.Level);
    }

    [Fact]
    public void Value_Equality()
    {
        var n1 = Notification.Warning("CODE123456", "Message");
        var n2 = n1 with { };
        Assert.NotSame(n1, n2);
        Assert.Equal(n1, n2);
    }

    [Fact]
    public void Copies_follow_the_same_rules_as_new_notifications()
    {
        var notification = Notification.Warning("CODE123456", "Message");

        Assert.Equal(Notification.Error("CODE123456", "Other"),
            notification with { Level = NotificationLevel.Error, Message = "Other" });
        _ = Assert.Throws<ArgumentException>(() => notification with { Code = DiagnosticCode.Empty });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => notification with { Level = (NotificationLevel)999 });
        _ = Assert.Throws<ArgumentException>(() => notification with { Message = "" });
        _ = Assert.Throws<ArgumentNullException>(() => notification with { Message = null! });
    }

    [Fact]
    public void Value_Equality_DifferentMessage_NotEqual()
    {
        var n1 = Notification.Warning("CODE123456", "Message A");
        var n2 = Notification.Warning("CODE123456", "Message B");
        Assert.NotEqual(n1, n2);
    }

    [Fact]
    public void Value_Equality_DifferentLevel_NotEqual()
    {
        var n1 = Notification.Warning("CODE123456", "Message");
        var n2 = Notification.Error("CODE123456", "Message");
        Assert.NotEqual(n1, n2);
    }

    [Fact]
    public void Value_Equality_DifferentCode_NotEqual()
    {
        var n1 = Notification.Warning("CODE123456", "Message");
        var n2 = Notification.Warning("CODE654321", "Message");
        Assert.NotEqual(n1, n2);
    }

    [Fact]
    public void ToString_Output()
    {
        var n1 = Notification.Warning("CODE123456", "Message");
        Assert.Equal("Warning (CODE123456): Message", n1.ToString());
    }

    [Theory]
    [InlineData(NotificationLevel.Trace)]
    [InlineData(NotificationLevel.Debug)]
    [InlineData(NotificationLevel.Information)]
    [InlineData(NotificationLevel.Warning)]
    [InlineData(NotificationLevel.Error)]
    [InlineData(NotificationLevel.Critical)]
    public void Serialize_Deserialize_RoundTrips_ForAllLevels(NotificationLevel level)
    {
        var n1 = new Notification("CODE123456", level, "Message");
        Assert.Equal(n1, JsonSerializer.Deserialize<Notification>(JsonSerializer.Serialize(n1)));
    }

    [Fact]
    public void Serialize_Deserialize()
    {
        var n1 = Notification.Warning("CODE123456", "Message");
        Assert.Equal(n1, JsonSerializer.Deserialize<Notification>(JsonSerializer.Serialize(n1)));
    }

    [Theory]
    [InlineData(NotificationLevel.Trace, "trace")]
    [InlineData(NotificationLevel.Debug, "debug")]
    [InlineData(NotificationLevel.Information, "information")]
    [InlineData(NotificationLevel.Warning, "warning")]
    [InlineData(NotificationLevel.Error, "error")]
    [InlineData(NotificationLevel.Critical, "critical")]
    public void Writes_the_wire_names_of_the_code_and_level(NotificationLevel level, string name)
    {
        var json = JsonSerializer.Serialize(new Notification("CODE123456", level, "Message") { Field = "name" });

        Assert.Equal($$"""{"code":"CODE123456","level":"{{name}}","message":"Message","field":"name"}""", json);
    }

    [Theory]
    [InlineData("\"information\"")]
    [InlineData("\"Information\"")]
    [InlineData("\"INFORMATION\"")]
    [InlineData("2")]
    public void Reads_a_level_name_in_any_case_or_its_number(string level)
    {
        var notification = JsonSerializer.Deserialize<Notification>(
            $$"""{"code":"CODE123456","level":{{level}},"message":"Message"}""");

        Assert.Equal(NotificationLevel.Information, notification!.Level);
        Assert.Equal("CODE123456", notification.Code);
    }

    [Theory]
    [InlineData("\"code123456\"")]
    [InlineData("\"CODE12\"")]
    [InlineData("\"CODE1234567890123\"")]
    [InlineData("123456")]
    [InlineData("null")]
    public void Rejects_an_invalid_code(string code)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Notification>(
            $$"""{"code":{{code}},"level":"error","message":"Message"}"""));
    }

    [Theory]
    [InlineData("""{"level":"error","message":"Message"}""")]
    [InlineData("""{"code":"","level":"error","message":"Message"}""")]
    [InlineData("""{"code":"CODE123456","message":"Message"}""")]
    [InlineData("""{"code":"CODE123456","level":null,"message":"Message"}""")]
    [InlineData("""{"code":"CODE123456","level":"error"}""")]
    [InlineData("""{"code":"CODE123456","level":"error","message":null}""")]
    [InlineData("""{"code":"CODE123456","level":"error","message":""}""")]
    [InlineData("""{"code":"CODE123456","level":"error","message":1}""")]
    public void Rejects_a_missing_or_invalid_property(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Notification>(json));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize(json, NotificationJsonContext.Default.Notification));
    }

    [Fact]
    public void The_schema_types_the_message_and_requires_the_properties_that_reading_does()
    {
        var schema = JsonSerializerOptions.Default.GetJsonSchemaAsNode(typeof(Notification));

        Assert.Equal("string", (string?)schema["properties"]!["message"]!["type"]);
        Assert.Equal(["code", "level", "message"], schema["required"]!.AsArray().Select(name => (string?)name).Order());
    }

    [Theory]
    [InlineData("\"debug,information\"")]
    [InlineData("\"debug, information\"")]
    [InlineData("\"unknown\"")]
    [InlineData("\"\"")]
    [InlineData("\"2\"")]
    [InlineData("100")]
    [InlineData("-1")]
    [InlineData("2.5")]
    [InlineData("99999999999")]
    [InlineData("true")]
    public void Rejects_a_level_that_is_not_one_defined_level(string level)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NotificationLevel>(level));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Notification>(
            $$"""{"code":"CODE123456","level":{{level}},"message":"Message"}"""));
    }

    [Fact]
    public void Reads_a_fully_escaped_level_across_segments_as_a_name_or_value()
    {
        var escaped = EscapeEveryCharacter("Information");
        var json = Encoding.UTF8.GetBytes($$"""{"{{escaped}}":"{{escaped}}"}""");
        // Split inside a Unicode escape at each end of the document.
        var start = new Segment(json.AsMemory(0, 5));
        var middle = start.Append(json.AsMemory(5, json.Length - 10));
        var end = middle.Append(json.AsMemory(^5));
        var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(start, 0, end, end.Memory.Length));

        var result = JsonSerializer.Deserialize<Dictionary<NotificationLevel, NotificationLevel>>(ref reader);

        Assert.Equal(NotificationLevel.Information, result![NotificationLevel.Information]);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory)
        {
            Memory = memory;
        }

        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }

    [Fact]
    public void Rejects_an_oversized_level_name_as_a_property_or_value()
    {
        var name = new string('a', 1024);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NotificationLevel>($"\"{name}\""));
        _ = Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Dictionary<NotificationLevel, int>>($$"""{"{{name}}":0}"""));
    }

    [Fact]
    public void Levels_round_trip_as_dictionary_keys()
    {
        var counts = new Dictionary<NotificationLevel, int> { [NotificationLevel.Warning] = 2 };

        var json = JsonSerializer.Serialize(counts);

        Assert.Equal("""{"warning":2}""", json);
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<NotificationLevel, int>>(json));
    }

    [Fact]
    public void Codes_round_trip_as_dictionary_keys()
    {
        var counts = new Dictionary<DiagnosticCode, int> { ["CODE123456"] = 2, [DiagnosticCode.Empty] = 1 };

        var json = JsonSerializer.Serialize(counts);

        Assert.Equal("""{"CODE123456":2,"":1}""", json);
        Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<DiagnosticCode, int>>(json));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Dictionary<DiagnosticCode, int>>("""{"not a code":2}"""));
    }

    // Trace is the default level, and reading requires a level.
    [Theory]
    [InlineData(NotificationLevel.Trace)]
    [InlineData(NotificationLevel.Error)]
    public void Round_trips_when_the_options_ignore_default_values(NotificationLevel level)
    {
        var options = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };
        var notification = new Notification("CODE123456", level, "Message");

        Assert.Equal(notification,
            JsonSerializer.Deserialize<Notification>(JsonSerializer.Serialize(notification, options), options));
    }

    [Fact]
    public void An_empty_code_round_trips_on_its_own_but_not_in_a_notification()
    {
        Assert.Equal("\"\"", JsonSerializer.Serialize(DiagnosticCode.Empty));
        Assert.Equal(DiagnosticCode.Empty, JsonSerializer.Deserialize<DiagnosticCode>("\"\""));
        _ = Assert.Throws<ArgumentException>(() => Notification.Error(DiagnosticCode.Empty, "Message"));
    }

    // Longer than any escaped code, so the converter refuses it before copying it to its stack buffer.
    [Fact]
    public void Rejects_a_code_longer_than_any_escaped_code()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Notification>(
            $$"""{"code":"{{new string('A', 200)}}","level":"error","message":"Message"}"""));
    }

    // Every character escaped is the longest form a valid code can take on the wire.
    [Theory]
    [InlineData("CODE123456")]
    [InlineData("ABCD12345678")]
    public void Reads_a_code_with_every_character_escaped(string code)
    {
        var escaped = EscapeEveryCharacter(code);

        var notification = JsonSerializer.Deserialize<Notification>(
            $$"""{"code":"{{escaped}}","level":"error","message":"Message"}""");

        Assert.Contains("\\u", escaped, StringComparison.Ordinal);
        Assert.Equal(code, notification!.Code);
    }

    private static string EscapeEveryCharacter(string text)
    {
        return string.Concat(text.Select(c => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}")));
    }

    [Fact]
    public void Source_generated_metadata_writes_and_reads_the_same_form()
    {
        var notification = Notification.Error("CODE123456", "Message") with { Field = "name" };

        var json = JsonSerializer.Serialize(notification, NotificationJsonContext.Default.Notification);

        Assert.Equal(JsonSerializer.Serialize(notification), json);
        Assert.Equal(notification, JsonSerializer.Deserialize(json, NotificationJsonContext.Default.Notification));
    }
}

[JsonSerializable(typeof(Notification))]
internal sealed partial class NotificationJsonContext : JsonSerializerContext;
