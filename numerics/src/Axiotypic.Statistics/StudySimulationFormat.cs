// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.ObjectModel;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics;

/// <summary>Writes and reads the <c>axiotypic.study-simulation</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
internal static class StudySimulationFormat
{
    // The failure of a study that has none.
    private const int NoFailure = -1;

    // The code of a status in a file is its place here. The order can differ from that of the enumeration.
    private static readonly (string Word, StudyStatus Status)[] s_statuses =
    [
        ("notStarted", StudyStatus.NotStarted),
        ("completed", StudyStatus.Completed),
        ("failed", StudyStatus.Failed),
        ("canceled", StudyStatus.Canceled),
    ];

    private static readonly SavedFormat s_format = new("axiotypic.study-simulation", 1,
        SavedElementType.Float64, SavedElementType.Int32, SavedElementType.UInt8, SavedElementType.Bool);

    public static void Save<TResult>(Stream destination, StudySimulationReport<TResult>[] reports, StudyValue<TResult>[] values,
        KeyValuePair<string, string>[] settings, bool includeFailureMessages, SavedFileLimits limits)
    {
        CheckText(values, settings);
        CheckLength(reports, values.Length, limits);
        var failures = new FailureList(includeFailureMessages);
        var arrays = new List<SavedArray>();
        var parts = new List<(string Status, string TruthKnown, string Truth, string Values, string? Failure)>(reports.Length);
        for (var i = 0; i < reports.Length; i++)
        {
            parts.Add(AddArrays(reports[i], i, values, failures, arrays));
        }

        SavedFile.Write(destination, s_format, SavedTrainingData.None, json =>
        {
            json.WriteStartObject();
            s_format.Write(json);
            json.WriteString("randomStreams", PhiloxStreams.Scheme);
            json.WriteStartArray("settings");
            foreach (var (name, value) in settings)
            {
                json.WriteStartObject();
                json.WriteString("name", name);
                json.WriteString("value", value);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            WriteWords(json, "values", values.Select(value => value.Name));
            WriteWords(json, "statuses", s_statuses.Select(status => status.Word));
            failures.Write(json);
            json.WriteStartArray("reports");
            foreach (var (report, part) in reports.Zip(parts))
            {
                json.WriteStartObject();
                json.WriteNumber("size", report.Size);

                // Some tools round a JSON number above 2^53, so the seed is text.
                json.WriteString("seed", report.Seed.ToString(CultureInfo.InvariantCulture));
                json.WriteNumber("studies", report.Scheduled);
                SavedJson.WriteReference(json, "status", part.Status);
                SavedJson.WriteReference(json, "truthKnown", part.TruthKnown);
                SavedJson.WriteReference(json, "truth", part.Truth);
                SavedJson.WriteReference(json, "results", part.Values);
                if (part.Failure is { } failure)
                {
                    SavedJson.WriteReference(json, "failure", failure);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }, arrays, limits);
    }

    public static SavedStudies Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        if (file.TrainingData != SavedTrainingData.None)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue, "The file says that it holds training data, but this format holds none.");
        }

        var content = file.Content;
        _ = s_format.Check(content);
        content.CheckObject("format", "version", "randomStreams", "settings", "values", "statuses", "failures", "reports");
        var streams = content.Required("randomStreams");
        if (streams.Text() != PhiloxStreams.Scheme)
        {
            throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {streams.Path} is unknown.");
        }

        var settings = ReadSettings(content.Required("settings"));
        var names = ReadNames(content.Required("values"));
        var statuses = content.Required("statuses").Items(ReadStatus);
        var failures = content.Required("failures").Items(ReadFailure);
        var field = content.Required("reports");
        var seen = new HashSet<(int Size, ulong Seed)>();
        var reports = field.Items(item => ReadReport(file, item, names, statuses, failures, seen));
        return reports.Length > 0
            ? new SavedStudies(Array.AsReadOnly(reports), Array.AsReadOnly(names.Keys.ToArray()), settings)
            : throw field.Invalid("at least one report");
    }

    private static void CheckText<TResult>(StudyValue<TResult>[] values, KeyValuePair<string, string>[] settings)
    {
        foreach (var value in values)
        {
            SavedJson.CheckText(value.Name, "The name of a number");
        }

        foreach (var (name, value) in settings)
        {
            SavedJson.CheckText(name, "The name of a setting");
            SavedJson.CheckText(value, "A setting");
        }
    }

    /// <summary>Refuses arrays that alone exceed the limit, before anything makes them. The writer checks the whole file.</summary>
    private static void CheckLength<TResult>(StudySimulationReport<TResult>[] reports, int values, SavedFileLimits limits)
    {
        Int128 length = 0;
        foreach (var report in reports)
        {
            var study = sizeof(byte) + sizeof(bool) + sizeof(double) + ((Int128)values * sizeof(double))
                + (HasFailures(report) ? sizeof(int) : 0);
            length += report.Scheduled * study;
        }

        if (length > limits.MaxFileBytes)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "The file is too long.");
        }
    }

    private static bool HasFailures<TResult>(StudySimulationReport<TResult> report) => report.Failed + report.Canceled > 0;

    private static (string, string, string, string, string?) AddArrays<TResult>(StudySimulationReport<TResult> report, int position,
        StudyValue<TResult>[] values, FailureList failures, List<SavedArray> arrays)
    {
        var studies = report.Scheduled;
        if ((long)studies * values.Length > Array.MaxLength)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "A report has too many numbers for one array.");
        }

        var status = new byte[studies];
        var truthKnown = new bool[studies];
        var truth = new double[studies];
        var results = new double[studies * values.Length];
        var failure = new int[studies];
        Array.Fill(status, (byte)Array.FindIndex(s_statuses, item => item.Status == StudyStatus.NotStarted));
        Array.Fill(truth, double.NaN);
        Array.Fill(results, double.NaN);
        Array.Fill(failure, NoFailure);
        foreach (var outcome in report.Started)
        {
            var i = outcome.Study.Index;
            status[i] = (byte)Array.FindIndex(s_statuses, item => item.Status == outcome.Status);
            if (outcome.Truth is { } effect)
            {
                (truthKnown[i], truth[i]) = (true, effect);
            }

            if (outcome.TryGetResult(out var result))
            {
                for (var j = 0; j < values.Length; j++)
                {
                    results[(i * values.Length) + j] = values[j].Read(result);
                }
            }
            else
            {
                failure[i] = failures.Add(outcome.Failure!);
            }
        }

        var hasFailures = HasFailures(report);
        var prefix = string.Create(CultureInfo.InvariantCulture, $"report{position}.");
        arrays.Add(SavedArray.Create<byte>(prefix + "status", status, studies));
        arrays.Add(SavedArray.Create<bool>(prefix + "truthKnown", truthKnown, studies));
        arrays.Add(SavedArray.Create<double>(prefix + "truth", truth, studies));
        arrays.Add(SavedArray.Create<double>(prefix + "results", results, studies, values.Length));
        if (hasFailures)
        {
            arrays.Add(SavedArray.Create<int>(prefix + "failure", failure, studies));
        }

        return (prefix + "status", prefix + "truthKnown", prefix + "truth", prefix + "results", hasFailures ? prefix + "failure" : null);
    }

    private static void WriteWords(Utf8JsonWriter json, string name, IEnumerable<string> words)
    {
        json.WriteStartArray(name);
        foreach (var word in words)
        {
            json.WriteStringValue(word);
        }

        json.WriteEndArray();
    }

    private static ReadOnlyDictionary<string, string> ReadSettings(SavedField field)
    {
        var settings = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        _ = field.Items(item =>
        {
            item.CheckObject("name", "value");
            var name = item.Required("name");
            return settings.TryAdd(name.NonblankText(), item.Required("value").Text()) ? true : throw Repeated(name);
        });
        return new ReadOnlyDictionary<string, string>(settings);
    }

    private static OrderedDictionary<string, int> ReadNames(SavedField field)
    {
        var names = new OrderedDictionary<string, int>(StringComparer.Ordinal);
        _ = field.Items(item => names.TryAdd(item.NonblankText(), names.Count) ? true : throw Repeated(item));
        return names.Count > 0 ? names : throw field.Invalid("at least one name");
    }

    private static StudyStatus ReadStatus(SavedField field)
    {
        var position = Array.FindIndex(s_statuses, status => status.Word == field.Text());
        return position >= 0
            ? s_statuses[position].Status
            : throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {field.Path} is unknown.");
    }

    private static SavedStudyException ReadFailure(SavedField field)
    {
        field.CheckObject("type", "message");
        return new SavedStudyException(field.Required("type").NonblankText(), field.Optional("message")?.Text());
    }

    private static StudySimulationReport<SavedStudyResult> ReadReport(SavedFile file, SavedField field,
        OrderedDictionary<string, int> names, StudyStatus[] statuses, SavedStudyException[] failures, HashSet<(int, ulong)> seen)
    {
        field.CheckObject("size", "seed", "studies", "status", "truthKnown", "truth", "results", "failure");
        var size = ReadPositive(field.Required("size"));
        var seedField = field.Required("seed");
        var seed = ulong.TryParse(seedField.Text(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number.ToString(CultureInfo.InvariantCulture) == seedField.Text()
                ? number
                : throw seedField.Invalid("the digits of a seed");
        if (!seen.Add((size, seed)))
        {
            throw SavedFileError.Load(SavedFileError.RepeatedKey,
                $"The report at {field.Path} uses the same random numbers as an earlier one.");
        }

        var studies = ReadPositive(field.Required("studies"));
        var status = file.Values<byte>(field.Required("status"), studies);
        var truthKnown = file.Values<bool>(field.Required("truthKnown"), studies);
        var truth = file.Values<double>(field.Required("truth"), studies);
        var results = file.Values<double>(field.Required("results"), studies, names.Count);
        var failure = field.Optional("failure") is { } reference ? file.Values<int>(reference, studies) : ReadOnlyMemory<int>.Empty;
        var outcomes = new StudyOutcome<SavedStudyResult>?[studies];
        for (var i = 0; i < studies; i++)
        {
            var code = status.Span[i];
            var state = code < statuses.Length ? statuses[code] : throw field.Required("status").Invalid("codes of the listed words");
            double? effect = truthKnown.Span[i] ? truth.Span[i] : null;
            var isKnown = state switch
            {
                StudyStatus.NotStarted => false,
                StudyStatus.Completed => true,
                _ => effect is not null,
            };
            if (effect is not null != isKnown || (effect is null && !double.IsNaN(truth.Span[i])))
            {
                throw field.Required("truth").Invalid("a true effect for each study with a result, and NaN for each study without data");
            }

            var hasFailure = state is StudyStatus.Failed or StudyStatus.Canceled;
            var reason = failure.IsEmpty ? NoFailure : failure.Span[i];
            if (hasFailure ? (uint)reason >= (uint)failures.Length : reason != NoFailure)
            {
                throw field.Invalid("a listed failure for each study that failed or was canceled, and for no other");
            }

            var numbers = results.Slice(i * names.Count, names.Count);
            if (state != StudyStatus.Completed && numbers.Span.ContainsAnyExceptNaN())
            {
                throw field.Required("results").Invalid("NaN for each study without a result");
            }

            if (state == StudyStatus.NotStarted)
            {
                continue;
            }

            outcomes[i] = new StudyOutcome<SavedStudyResult>(StudySimulation.Start(size, i, seed).Study, state, effect,
                state == StudyStatus.Completed ? new SavedStudyResult(names, numbers) : null, hasFailure ? failures[reason] : null);
        }

        return new StudySimulationReport<SavedStudyResult>(size, seed, outcomes);
    }

    private static int ReadPositive(SavedField field) =>
        field.Integer<int>() is > 0 and var number ? number : throw field.Invalid("a whole number above zero");

    private static FormatException Repeated(SavedField field) =>
        SavedFileError.Load(SavedFileError.RepeatedKey, $"The name at {field.Path} is already in use.");

    private static bool ContainsAnyExceptNaN(this ReadOnlySpan<double> numbers)
    {
        foreach (var number in numbers)
        {
            if (!double.IsNaN(number))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lists each failure once. Thousands of studies can fail in the same way.</summary>
    private sealed class FailureList(bool includeMessages)
    {
        private readonly OrderedDictionary<(string Type, string? Message), int> _failures = [];

        public int Add(Exception failure)
        {
            var saved = failure as SavedStudyException;
            var type = saved?.TypeName ?? failure.GetType().Name;

            // Code of the caller can make the message, and it can throw. Read it only if the file needs it.
            var message = !includeMessages ? null : saved is null ? failure.Message : saved.SavedMessage;
            var key = (type, message);
            if (_failures.TryGetValue(key, out var position))
            {
                return position;
            }

            SavedJson.CheckText(type, "The name of an exception");
            SavedJson.CheckText(message ?? "", "The message of an exception");
            _failures.Add(key, _failures.Count);
            return _failures.Count - 1;
        }

        public void Write(Utf8JsonWriter json)
        {
            json.WriteStartArray("failures");
            foreach (var (type, message) in _failures.Keys)
            {
                json.WriteStartObject();
                json.WriteString("type", type);
                if (message is not null)
                {
                    json.WriteString("message", message);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
        }
    }
}
