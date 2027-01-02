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
    [Theory]
    [InlineData(NotificationLevel.Trace)]
    [InlineData(NotificationLevel.Debug)]
    [InlineData(NotificationLevel.Information)]
    [InlineData(NotificationLevel.Warning)]
    [InlineData(NotificationLevel.Error)]
    [InlineData(NotificationLevel.Critical)]
    public void Factories_create_a_notification_of_their_level(NotificationLevel level)
    {
        const string text = "CODE123456";
        var code = new DiagnosticCode(text);
        Notification[] notifications = level switch
        {
            NotificationLevel.Trace => [Notification.CreateTrace(text, "Message"), Notification.CreateTrace(code, "Message")],
            NotificationLevel.Debug => [Notification.CreateDebug(text, "Message"), Notification.CreateDebug(code, "Message")],
            NotificationLevel.Information =>
                [Notification.CreateInformation(text, "Message"), Notification.CreateInformation(code, "Message")],
            NotificationLevel.Warning => [Notification.CreateWarning(text, "Message"), Notification.CreateWarning(code, "Message")],
            NotificationLevel.Error => [Notification.CreateError(text, "Message"), Notification.CreateError(code, "Message")],
            NotificationLevel.Critical => [Notification.CreateCritical(text, "Message"), Notification.CreateCritical(code, "Message")],
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };

        Assert.All(notifications, notification =>
        {
            Assert.Equal(code, notification.Code);
            Assert.Equal(level, notification.Level);
            Assert.Equal("Message", notification.Message);
            Assert.Null(notification.Field);
        });
    }

    [Fact]
    public void New_notifications_need_a_code_a_defined_level_and_a_message()
    {
        const NotificationLevel level = NotificationLevel.Error;

        _ = Assert.Throws<ArgumentNullException>("code", () => new Notification((string)null!, level, "Message"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("code", () => new Notification("not a code", level, "Message"));
        _ = Assert.Throws<ArgumentException>("code", () => new Notification(DiagnosticCode.Empty, level, "Message"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("level",
            () => new Notification("CODE123456", (NotificationLevel)999, "Message"));
        _ = Assert.Throws<ArgumentNullException>("message", () => new Notification("CODE123456", level, null!));
        _ = Assert.Throws<ArgumentException>("message", () => new Notification("CODE123456", level, ""));
    }

    [Fact]
    public void Named_arguments_select_the_application_constructor()
    {
        var code = DiagnosticCode.FromString("CODE123456");

        Assert.Equal(Notification.CreateError(code, "Message"),
            new Notification(code: code, level: NotificationLevel.Error, message: "Message"));
        _ = Assert.Throws<ArgumentException>("code", () =>
            new Notification(level: NotificationLevel.Error, message: "Message", code: DiagnosticCode.Empty));
    }

    [Fact]
    public void The_constructor_for_JSON_reports_missing_and_invalid_values_as_invalid_JSON()
    {
        const NotificationLevel level = NotificationLevel.Error;

        _ = Assert.Throws<JsonException>(() => new Notification(level, "Message", DiagnosticCode.Empty));
        _ = Assert.Throws<JsonException>(() => new Notification((NotificationLevel)999, "Message", "CODE123456"));
        _ = Assert.Throws<JsonException>(() => new Notification(level, null!, "CODE123456"));
        _ = Assert.Throws<JsonException>(() => new Notification(level, "", "CODE123456"));
    }

    [Fact]
    public void Copies_follow_the_same_rules_as_new_notifications()
    {
        var notification = Notification.CreateWarning("CODE123456", "Message");

        Assert.Equal(Notification.CreateError("CODE123456", "Other"),
            notification with { Level = NotificationLevel.Error, Message = "Other" });
        _ = Assert.Throws<ArgumentException>(() => notification with { Code = DiagnosticCode.Empty });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => notification with { Level = (NotificationLevel)999 });
        _ = Assert.Throws<ArgumentException>(() => notification with { Message = "" });
        _ = Assert.Throws<ArgumentNullException>(() => notification with { Message = null! });
    }

    [Fact]
    public void Equality_compares_every_property()
    {
        static Notification Create() => Notification.CreateWarning("CODE123456", "Message") with { Field = "name" };
        var notification = Create();

        Assert.Equal(notification, Create());
        Assert.NotEqual(notification, notification with { Code = "CODE654321" });
        Assert.NotEqual(notification, notification with { Level = NotificationLevel.Error });
        Assert.NotEqual(notification, notification with { Message = "Other" });
        Assert.NotEqual(notification, notification with { Field = null });
    }

    [Fact]
    public void ToString_gives_the_level_code_and_message()
    {
        var notification = Notification.CreateWarning("CODE123456", "Message") with { Field = "name" };

        Assert.Equal("Warning (CODE123456): Message", notification.ToString());
    }

    [Theory]
    [InlineData(NotificationLevel.Trace, "trace")]
    [InlineData(NotificationLevel.Debug, "debug")]
    [InlineData(NotificationLevel.Information, "information")]
    [InlineData(NotificationLevel.Warning, "warning")]
    [InlineData(NotificationLevel.Error, "error")]
    [InlineData(NotificationLevel.Critical, "critical")]
    public void Writes_and_reads_the_wire_form(NotificationLevel level, string name)
    {
        var notification = new Notification("CODE123456", level, "Message");

        AssertWireForm(notification, $$"""{"code":"CODE123456","level":"{{name}}","message":"Message"}""");
        AssertWireForm(notification with { Field = "name" },
            $$"""{"code":"CODE123456","level":"{{name}}","message":"Message","field":"name"}""");

        static void AssertWireForm(Notification notification, string json)
        {
            Assert.Equal(json, JsonSerializer.Serialize(notification));
            Assert.Equal(notification, JsonSerializer.Deserialize<Notification>(json));
        }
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
    public void Refuses_to_write_an_undefined_level()
    {
        const NotificationLevel level = (NotificationLevel)999;

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(level));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Dictionary<NotificationLevel, int> { [level] = 1 }));
    }

    [Fact]
    public void Reads_fully_escaped_codes_and_levels_across_segments_as_names_and_values()
    {
        Check("Information", NotificationLevel.Information);
        Check("ABCD12345678", DiagnosticCode.FromString("ABCD12345678"));

        static void Check<T>(string text, T expected) where T : struct
        {
            var escaped = EscapeEveryCharacter(text);
            var json = $$"""{"{{escaped}}":"{{escaped}}"}""";
            // Split inside a Unicode escape at each end of the document.
            var reader = CreateSplitReader(json, 5, json.Length - 5);

            var result = JsonSerializer.Deserialize<Dictionary<T, T>>(ref reader);

            Assert.Equal(expected, result![expected]);
        }
    }

    // The reader gives even a number of one digit as a sequence if a segment ends after it.
    [Fact]
    public void Reads_a_level_number_at_the_end_of_a_segment()
    {
        var reader = CreateSplitReader("""{"a":4}""", 6);

        var result = JsonSerializer.Deserialize<Dictionary<string, NotificationLevel>>(ref reader);

        Assert.Equal(NotificationLevel.Error, result!["a"]);
    }

    [Fact]
    public void Rejects_oversized_text_across_segments()
    {
        var json = $"\"{new string('A', 1024)}\"";

        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = CreateSplitReader(json, 512);
            return JsonSerializer.Deserialize<DiagnosticCode>(ref reader);
        });
        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = CreateSplitReader(json, 512);
            return JsonSerializer.Deserialize<NotificationLevel>(ref reader);
        });
    }

    [Fact]
    public void Errors_leave_out_the_rejected_value()
    {
        const string json = "\"secret\"";

        Assert.DoesNotContain("secret",
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DiagnosticCode>(json)).Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain("secret",
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NotificationLevel>(json)).Message,
            StringComparison.Ordinal);
    }

    // The input of the reader has a new segment at each position.
    private static Utf8JsonReader CreateSplitReader(string json, params ReadOnlySpan<int> positions)
    {
        var bytes = Encoding.UTF8.GetBytes(json).AsMemory();
        var start = new Segment(bytes[..positions[0]]);
        var end = start;
        for (var i = 0; i < positions.Length; i++)
        {
            end = end.Append(bytes[positions[i]..(i + 1 < positions.Length ? positions[i + 1] : bytes.Length)]);
        }

        return new Utf8JsonReader(new ReadOnlySequence<byte>(start, 0, end, end.Memory.Length));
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
    public void Level_keys_require_names_even_when_values_allow_numbers()
    {
        var levels = JsonSerializer.Deserialize<Dictionary<NotificationLevel, NotificationLevel>>("""{"WARNING":4}""");

        Assert.Equal(NotificationLevel.Error, levels![NotificationLevel.Warning]);
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Dictionary<NotificationLevel, int>>("""{"3":1}"""));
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
        _ = Assert.Throws<ArgumentException>(() => Notification.CreateError(DiagnosticCode.Empty, "Message"));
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
        var notification = Notification.CreateError("CODE123456", "Message") with { Field = "name" };

        var json = JsonSerializer.Serialize(notification, NotificationJsonContext.Default.Notification);

        Assert.Equal(JsonSerializer.Serialize(notification), json);
        Assert.Equal(notification, JsonSerializer.Deserialize(json, NotificationJsonContext.Default.Notification));
    }
}

[JsonSerializable(typeof(Notification))]
internal sealed partial class NotificationJsonContext : JsonSerializerContext;
