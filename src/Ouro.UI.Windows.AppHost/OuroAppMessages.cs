// Core's app-host messages (vendor/core/ouro-app-host.mts) in C#, a preview: it can change without notice until an app has shipped with it on
// iPhone, Android and the web. The messages are JSON, and their bytes travel beside it (OuroAppPacket). Times are signed 64-bit whole
// milliseconds. Core reads a whole number too large for a double as an exact 64-bit one, and so does this: a JsonNode keeps the number's
// text, and Time reads it exactly.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>
/// A message or a reply on its way between a host and its brain (core's <c>AppHostPacket</c>). A field that holds bytes has their place in
/// <paramref name="Bytes"/> in the JSON, counted from 0, and no two fields name the same place. A preview.
/// </summary>
public sealed record OuroAppPacket(string Json, IReadOnlyList<byte[]> Bytes);

// Bytes in a message's tree. A type of its own, so nothing that was only read from JSON can pass for bytes.
[JsonConverter(typeof(HeldBytesConverter))]
internal sealed record HeldBytes(byte[] Value);

// Written as core's cases write bytes. Only Pack sends them.
internal sealed class HeldBytesConverter : JsonConverter<HeldBytes>
{
    public override HeldBytes Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException("bytes never come from JSON");

    public override void Write(Utf8JsonWriter writer, HeldBytes value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteBase64String("$bytes", value.Value);
        writer.WriteEndObject();
    }
}

[JsonSerializable(typeof(HeldBytes))]
internal sealed partial class HeldBytesJson : JsonSerializerContext;

/// <summary>Core's app-host messages, replies and jobs, and their checks (core's <c>app-host.mts</c>). A preview.</summary>
public static partial class OuroAppMessages
{
    /// <summary>The version of the messages' shapes, in every message's and reply's <c>v</c>.</summary>
    public const int Version = 2;

    /// <summary>Why a job failed.</summary>
    public static readonly IReadOnlyList<string> JobErrors = ["missing", "damaged", "locked", "offline", "refused", "timed-out", "cancelled", "unsupported"];

    /// <summary>The failures each kind of job may end with. An app's own <c>App.…</c> kinds may end with any.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> JobErrorsByKind = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["request"] = ["damaged", "offline", "refused", "timed-out", "cancelled", "unsupported"],
        ["file-read"] = ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["file-write"] = ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["file-delete"] = ["missing", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["setting-read"] = ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["setting-write"] = ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["key-read"] = ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["key-write"] = ["missing", "damaged", "locked", "refused", "timed-out", "cancelled", "unsupported"],
        ["random"] = ["refused", "timed-out", "cancelled", "unsupported"],
        ["action"] = ["missing", "damaged", "locked", "offline", "refused", "timed-out", "cancelled", "unsupported"],
    };

    /// <summary>The kinds of job core names. An app adds its own as <c>App.…</c>.</summary>
    public static readonly IReadOnlyList<string> JobKinds = ["request", "file-read", "file-write", "file-delete", "setting-read", "setting-write", "key-read", "key-write", "random", "action"];

    /// <summary>The jobs that change the store. The host keeps the lock while one runs, and one that lands moves the store on.</summary>
    public static readonly IReadOnlyList<string> StoreJobs = ["file-write", "file-delete", "setting-write", "key-write"];

    /// <summary>Whether a job of this kind changes the store.</summary>
    public static bool IsStoreJob(string kind) => StoreJobs.Contains(kind);

    /// <summary>
    /// Read a message or a reply as JavaScript's <c>JSON.parse</c> does: of a key named twice, the last counts. A list or an object nested past
    /// every limit here is read as an empty one, and the checks refuse it. Text that isn't JSON throws <see cref="JsonException"/>.
    /// </summary>
    public static JsonNode? Parse(string text) => OuroAppReader.Read(text);

    /// <summary>Write a value as text, every number as it was read and bytes as core's cases write them. <see cref="Pack"/> is what sends one.</summary>
    public static string Write(JsonNode? value) => value?.ToJsonString() ?? "null";

    /// <summary>Bytes to put in a message, such as a file's in the answer to a <c>file-read</c>. The array isn't copied, so don't change it afterwards.</summary>
    public static JsonNode Bytes(byte[] value) => JsonValue.Create(new HeldBytes(value), HeldBytesJson.Default.HeldBytes)!;

    /// <summary>The bytes this field holds, such as a <c>file-write</c>'s; false when it holds anything else, base64 included.</summary>
    public static bool TryBytes(JsonNode? node, out byte[] value)
    {
        value = [];
        if (node is not JsonValue v || !v.TryGetValue<HeldBytes>(out var held)) return false;
        value = held.Value;
        return true;
    }

    /// <summary>A copy of its own, to put elsewhere. It shares the bytes, which <see cref="JsonNode.DeepClone"/> would turn into JSON.</summary>
    internal static T Copy<T>(this T node) where T : JsonNode => (T)CopyOf(node);

    private static JsonNode CopyOf(JsonNode node, Func<byte[], JsonNode>? bytesAs = null) => node switch
    {
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, p.Value is null ? null : CopyOf(p.Value, bytesAs)))),
        JsonArray a => new JsonArray(a.Select(inner => inner is null ? null : CopyOf(inner, bytesAs)).ToArray()),
        _ when TryBytes(node, out var bytes) => (bytesAs ?? Bytes)(bytes),
        _ => node.DeepClone(),
    };

    /// <summary>A copy of what an app made, or null when it can't be written as JSON or nests past every limit.</summary>
    internal static JsonObject? CopyIfJson(JsonObject made)
    {
        var left = new Stack<(JsonNode Node, int Depth)>();
        left.Push((made, 0));
        while (left.Count > 0)
        {
            var (node, depth) = left.Pop();
            if (depth > OuroComposed.MaxNesting) return null;
            foreach (var inner in node switch { JsonObject o => o.Select(p => p.Value), JsonArray a => a, _ => Enumerable.Empty<JsonNode?>() })
                if (inner is not null) left.Push((inner, depth + 1));
        }
        try
        {
            return made.Copy();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Pack a checked message for a brain (core's <c>packAppHost</c>). Its bytes are listed in the order their fields come.</summary>
    public static OuroAppPacket Pack(JsonObject message)
    {
        var bytes = new List<byte[]>();
        var json = CopyOf(message, one =>
        {
            bytes.Add(one);
            return JsonValue.Create(bytes.Count - 1);
        });
        return new(Write(json), bytes);
    }

    /// <summary>
    /// Read a brain's reply (core's <c>unpackAppHostReply</c>). What comes back is untrusted: <see cref="ReplyProblems"/> checks it. Throws
    /// <see cref="JsonException"/> when the text isn't JSON.
    /// </summary>
    public static JsonNode? UnpackReply(OuroAppPacket packet)
    {
        var reply = Parse(packet.Json);
        if (reply is not JsonObject o || o["jobs"] is not JsonArray jobs) return reply;
        var left = packet.Bytes.ToArray<byte[]?>();
        foreach (var job in jobs.OfType<JsonObject>())
        {
            var field = !IsString(job["kind"], out var kind) ? null : kind switch { "request" => "body", "file-write" or "key-write" => "bytes", _ => null };
            if (field is null || job["input"] is not JsonObject input) continue;
            // A place that isn't in the list, or that an earlier job took, stays a number, and the check refuses it.
            if (NumberOf(input[field], out var place, out _) != Numeric.Double || !IsSafeWhole(place) || place < 0 || place >= left.Length || left[(int)place] is not { } bytes) continue;
            input[field] = Bytes(bytes);
            left[(int)place] = null;
        }
        return reply;
    }

    private const double MaxSafe = 9007199254740991;

    [GeneratedRegex(@"^-?(?:0|[1-9]\d*)\z")]
    private static partial Regex WholeText();

    private enum Numeric { No, Exact, Double }

    // What a value is, and Undefined for bytes, which it would otherwise write out to answer.
    private static JsonValueKind KindOf(JsonNode? node) => node is null ? JsonValueKind.Null : TryBytes(node, out _) ? JsonValueKind.Undefined : node.GetValueKind();

    // As core's parseAppHostJson reads a number: a whole one too large for a double is exact (a bigint) when it fits 64 bits.
    private static Numeric NumberOf(JsonNode? node, out double value, out long exact)
    {
        value = 0;
        exact = 0;
        if (KindOf(node) != JsonValueKind.Number) return Numeric.No;
        string raw;
        try
        {
            raw = node!.ToJsonString();
        }
        catch (ArgumentException)
        {
            // An app can make one of these, and JSON has no way to write it.
            value = double.NaN;
            return Numeric.Double;
        }
        value = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (WholeText().IsMatch(raw) && !(Math.Abs(value) <= MaxSafe) && long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exact)) return Numeric.Exact;
        return Numeric.Double;
    }

    private static bool IsSafeWhole(double value) => double.IsFinite(value) && Math.Floor(value) == value && Math.Abs(value) <= MaxSafe;

    /// <summary>A time, in whole milliseconds since 1970, read exactly; false when it isn't one.</summary>
    public static bool TryTime(JsonNode? node, out long milliseconds)
    {
        milliseconds = 0;
        switch (NumberOf(node, out var value, out var exact))
        {
            case Numeric.Exact:
                milliseconds = exact;
                return true;
            case Numeric.Double when IsSafeWhole(value):
                milliseconds = (long)value;
                return true;
            default:
                return false;
        }
    }

    /// <summary>A time that has passed its check.</summary>
    public static long Time(JsonNode? node) => TryTime(node, out var ms) ? ms : throw new FormatException("expected a signed 64-bit integer in milliseconds");

    /// <summary>A whole number large enough that a double can't hold it, which core reads as a bigint.</summary>
    internal static bool IsExactWhole(JsonNode? node) => NumberOf(node, out _, out _) == Numeric.Exact;

    internal static bool IsString(JsonNode? node, out string value)
    {
        value = "";
        if (KindOf(node) != JsonValueKind.String) return false;
        // An app's own date or Guid is text too, once it's written.
        if (!node!.AsValue().TryGetValue<string>(out var text)) text = Parse(node.ToJsonString())!.GetValue<string>();
        value = text;
        return true;
    }

    internal static bool IsBool(JsonNode? node, bool want) => KindOf(node) == (want ? JsonValueKind.True : JsonValueKind.False);

    /// <summary>Whether this is the <c>v</c> of these messages.</summary>
    public static bool IsVersion(JsonNode? node) => NumberOf(node, out var d, out _) == Numeric.Double && d == Version;

    private delegate void Check(JsonNode? value, string path, List<string> problems);

    private static void Problem(List<string> problems, string path, string expected) => problems.Add($"{path}: {expected}");

    /// <summary>Whether text is empty or only space, by JavaScript's trim, so a reply reads the same here as in core.</summary>
    internal static bool IsBlank(string text) => text.All(c => c is '\t' or '\v' or '\f' or ' ' or '\u00A0' or '\uFEFF' or '\n' or '\r' or '\u2028' or '\u2029' ||
        char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator);

    private static readonly Check Text = (v, p, e) => { if (!IsString(v, out var s) || IsBlank(s)) Problem(e, p, "expected a non-empty string"); };
    private static readonly Check AString = (v, p, e) => { if (!IsString(v, out _)) Problem(e, p, "expected a string"); };
    private static readonly Check Bool = (v, p, e) => { if (!IsBool(v, true) && !IsBool(v, false)) Problem(e, p, "expected a boolean"); };
    private static readonly Check Timestamp = (v, p, e) =>
    {
        if (!TryTime(v, out _)) Problem(e, p, "expected a signed 64-bit integer in milliseconds");
    };
    private static readonly Check Positive = (v, p, e) =>
    {
        if (NumberOf(v, out var d, out _) != Numeric.Double || !double.IsFinite(d) || d <= 0) Problem(e, p, "expected a positive finite number");
    };
    private static readonly Check Count = (v, p, e) =>
    {
        if (NumberOf(v, out var d, out _) != Numeric.Double || !IsSafeWhole(d) || d <= 0) Problem(e, p, "expected a positive safe integer");
    };
    private static readonly Check ThisVersion = (v, p, e) =>
    {
        if (NumberOf(v, out var d, out _) != Numeric.Double || d != Version) Problem(e, p, $"expected {Version}");
    };
    private static Check Literal(bool want) => (v, p, e) => { if (!IsBool(v, want)) Problem(e, p, $"expected {(want ? "true" : "false")}"); };
    private static readonly Check Nothing = (v, p, e) => { if (v is not null) Problem(e, p, "expected null"); };
    private static Check OneOf(params string[] values) => (v, p, e) =>
    {
        if (!IsString(v, out var s) || !values.Contains(s)) Problem(e, p, $"expected {string.Join(" or ", values)}");
    };
    private static readonly Check SomeBytes = (v, p, e) => { if (!TryBytes(v, out _)) Problem(e, p, "expected bytes"); };
    private static readonly Check Seed = (v, p, e) => { if (!TryBytes(v, out var bytes) || bytes.Length != 32) Problem(e, p, "expected 32 bytes"); };
    private static Check ArrayOf(Check check) => (v, p, e) =>
    {
        if (v is not JsonArray a)
        {
            Problem(e, p, "expected an array");
            return;
        }
        for (var i = 0; i < a.Count; i++) check(a[i], $"{p}[{i}]", e);
    };
    private static Check Shape(Dictionary<string, Check> required, Dictionary<string, Check>? optional = null) => (v, p, e) =>
    {
        optional ??= new();
        if (v is not JsonObject o)
        {
            Problem(e, p, "expected an object");
            return;
        }
        foreach (var (key, _) in o)
            if (!required.ContainsKey(key) && !optional.ContainsKey(key)) Problem(e, $"{p}.{key}", "unexpected field");
        foreach (var (key, check) in required)
        {
            if (!o.TryGetPropertyValue(key, out var inner)) Problem(e, $"{p}.{key}", "required");
            else check(inner, $"{p}.{key}", e);
        }
        foreach (var (key, check) in optional)
            if (o.TryGetPropertyValue(key, out var inner)) check(inner, $"{p}.{key}", e);
    };

    // Any JSON at all, at most 100 levels deep, with no whole number a double has rounded.
    private static readonly Check Json = (root, path, problems) => Walk(root, path, 0, problems, false);

    // What a whole message may hold before anyone knows its shape. The check on each field then says where bytes belong.
    private static readonly Check JsonOrBytes = (root, path, problems) => Walk(root, path, 0, problems, true);

    private static void Walk(JsonNode? v, string p, int depth, List<string> e, bool allowsBytes)
    {
        switch (v)
        {
            case null:
                return;
            case JsonValue when allowsBytes && TryBytes(v, out _):
                return;
            case JsonValue j:
                switch (KindOf(j))
                {
                    case JsonValueKind.String or JsonValueKind.True or JsonValueKind.False:
                        return;
                    case JsonValueKind.Number:
                        var kind = NumberOf(j, out var d, out _);
                        if (kind == Numeric.Exact) return;
                        if (!double.IsFinite(d)) Problem(e, p, "expected JSON with at most 100 levels");
                        else if (Math.Floor(d) == d && Math.Abs(d) > MaxSafe) Problem(e, p, "integer lost precision; parse raw JSON with OuroAppMessages.Parse");
                        return;
                    default:
                        Problem(e, p, "expected JSON with at most 100 levels");
                        return;
                }
            case JsonArray or JsonObject when depth > 100:
                Problem(e, p, "expected JSON with at most 100 levels");
                return;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++) Walk(a[i], $"{p}[{i}]", depth + 1, e, allowsBytes);
                return;
            case JsonObject o:
                foreach (var (key, inner) in o) Walk(inner, $"{p}.{key}", depth + 1, e, allowsBytes);
                return;
        }
    }

    private static readonly Check AnObject = (v, p, e) =>
    {
        if (v is not JsonObject) Problem(e, p, "expected an object");
        else Json(v, p, e);
    };

    // Without its job, nobody knows what an answer should hold, but bytes can only be all of it or a request's body.
    private static readonly Check AnswerValue = (v, p, e) =>
    {
        if (TryBytes(v, out _)) return;
        var body = v is JsonObject o && TryBytes(o["body"], out _);
        if (!body) Json(v, p, e);
        else foreach (var (key, inner) in (JsonObject)v!) if (key != "body") Walk(inner, $"{p}.{key}", 1, e, false);
    };

    private static readonly Check Device = Shape(new()
    {
        ["timeZone"] = Text, ["language"] = Text, ["network"] = OneOf("online", "offline"), ["textSize"] = Positive, ["reducedMotion"] = Bool,
    });

    private static Dictionary<string, Check> Envelope(string type) => new() { ["v"] = ThisVersion, ["now"] = Timestamp, ["type"] = OneOf(type) };

    private static Dictionary<string, Check> With(this Dictionary<string, Check> fields, Dictionary<string, Check> more)
    {
        foreach (var (key, check) in more) fields[key] = check;
        return fields;
    }

    private static readonly Dictionary<string, Check> Changes = new()
    {
        ["link"] = Text, ["push"] = Json, ["timeZone"] = Text, ["language"] = Text, ["network"] = OneOf("online", "offline"),
        ["textSize"] = Positive, ["reducedMotion"] = Bool,
    };

    private static readonly Check Result = (v, p, e) =>
    {
        if (v is not JsonObject o)
        {
            Problem(e, p, "expected an object");
            return;
        }
        if (IsBool(o["ok"], true)) Shape(new() { ["ok"] = Literal(true), ["value"] = AnswerValue })(v, p, e);
        else if (IsBool(o["ok"], false)) Shape(new() { ["ok"] = Literal(false), ["error"] = OneOf([.. JobErrors]) })(v, p, e);
        else Problem(e, $"{p}.ok", "expected a boolean");
    };

    private static readonly Check Headers = (v, p, e) =>
    {
        if (v is not JsonObject o)
        {
            Problem(e, p, "expected an object");
            return;
        }
        foreach (var (key, value) in o)
        {
            if (IsBlank(key)) Problem(e, $"{p} key", "expected a non-empty string");
            AString(value, $"{p}.{key}", e);
        }
    };

    private static readonly Check Request = (v, p, e) =>
    {
        Shape(new() { ["url"] = Text, ["method"] = Text, ["headers"] = Headers, ["retryable"] = Bool }, new() { ["body"] = SomeBytes, ["idempotencyKey"] = Text })(v, p, e);
        if (v is JsonObject o && IsBool(o["retryable"], true) && !o.ContainsKey("idempotencyKey")) Problem(e, $"{p}.idempotencyKey", "required for a retryable request");
    };

    private static readonly Dictionary<string, Check> JobInputs = new()
    {
        ["request"] = Request,
        ["file-read"] = Shape(new() { ["path"] = Text }),
        ["file-write"] = Shape(new() { ["path"] = Text, ["bytes"] = SomeBytes }),
        ["file-delete"] = Shape(new() { ["path"] = Text }),
        ["setting-read"] = Shape(new() { ["key"] = Text }),
        ["setting-write"] = Shape(new() { ["key"] = Text, ["value"] = Json }),
        ["key-read"] = Shape(new() { ["key"] = Text }),
        ["key-write"] = Shape(new() { ["key"] = Text, ["bytes"] = SomeBytes }),
        ["random"] = Shape(new() { ["count"] = Count }),
        ["action"] = Shape(new() { ["name"] = Text, ["input"] = Json }),
    };

    private static readonly Check Status = (v, p, e) =>
    {
        if (NumberOf(v, out var d, out _) != Numeric.Double || Math.Floor(d) != d || d < 100 || d > 599) Problem(e, p, "expected an HTTP status");
    };

    private static readonly Dictionary<string, Check> JobResults = new()
    {
        ["request"] = Shape(new() { ["status"] = Status, ["headers"] = Headers, ["body"] = SomeBytes }),
        ["file-read"] = SomeBytes,
        ["file-write"] = Nothing,
        ["file-delete"] = Nothing,
        ["setting-read"] = Json,
        ["setting-write"] = Nothing,
        ["key-read"] = SomeBytes,
        ["key-write"] = Nothing,
        ["random"] = SomeBytes,
        ["action"] = Json,
    };

    private static readonly Check Job = (v, p, e) =>
    {
        if (v is not JsonObject o)
        {
            Problem(e, p, "expected an object");
            return;
        }
        var input = IsString(o["kind"], out var kind) && JobInputs.TryGetValue(kind, out var known) ? known : Json;
        Shape(new() { ["id"] = Text, ["kind"] = Text, ["input"] = input }, new() { ["finish"] = Bool })(v, p, e);
    };

    private static readonly Check Unique = (v, p, e) =>
    {
        ArrayOf(Text)(v, p, e);
        if (v is JsonArray a && a.Select(one => IsString(one, out var id) ? id : Write(one)).Distinct(StringComparer.Ordinal).Count() != a.Count) Problem(e, p, "duplicate id");
    };

    private static readonly Check Link = (v, p, e) => { if (v is not null) Text(v, p, e); };

    /// <summary>
    /// Problems in a message, empty when it has a supported shape (core's <c>messageProblems</c>). With the job it answers, an
    /// answer's id, failure and value are checked against that job too.
    /// </summary>
    public static IReadOnlyList<string> MessageProblems(JsonNode? value, JsonObject? originatingJob = null)
    {
        var problems = new List<string>();
        JsonOrBytes(value, "$", problems);
        if (problems.Count > 0) return problems;
        if (value is not JsonObject message) return ["$: expected an object"];
        IsString(message["type"], out var type);
        switch (type)
        {
            case "start":
                Shape(Envelope("start").With(new() { ["capabilities"] = Unique, ["link"] = Link, ["seed"] = Seed, ["device"] = Device }))(message, "$", problems);
                break;
            case "answer":
                Shape(Envelope("answer").With(new() { ["id"] = Text, ["result"] = Result }))(message, "$", problems);
                if (originatingJob is not null) AnswerProblems(message, originatingJob, problems);
                break;
            case "event":
                Shape(Envelope("event").With(new() { ["id"] = Text, ["event"] = Text }), new() { ["value"] = AnObject, ["origin"] = OneOf("pointer", "keyboard", "assistive-technology") })(message, "$", problems);
                break;
            case "wake":
                Shape(Envelope("wake"))(message, "$", problems);
                break;
            case "errand":
                Shape(Envelope("errand").With(new() { ["id"] = Text, ["value"] = Json }))(message, "$", problems);
                break;
            case "life":
                Shape(Envelope("life").With(new() { ["state"] = OneOf("foreground", "background", "closing") }))(message, "$", problems);
                break;
            case "device":
                IsString(message["change"], out var change);
                if (change == "back") Shape(Envelope("device").With(new() { ["change"] = OneOf("back") }))(message, "$", problems);
                else if (Changes.TryGetValue(change, out var check)) Shape(Envelope("device").With(new() { ["change"] = OneOf(change), ["value"] = check }))(message, "$", problems);
                else Problem(problems, "$.change", "unknown device change");
                break;
            default:
                Problem(problems, "$.type", "unknown message type");
                break;
        }
        return problems;
    }

    private static void AnswerProblems(JsonObject message, JsonObject job, List<string> problems)
    {
        IsString(job["kind"], out var kind);
        IsString(job["id"], out var jobId);
        if (!IsString(message["id"], out var id) || id != jobId) Problem(problems, "$.id", "does not match the job");
        if (message["result"] is not JsonObject result) return;
        if (IsBool(result["ok"], false) && JobErrorsByKind.TryGetValue(kind, out var allowed) && !(IsString(result["error"], out var error) && allowed.Contains(error)))
            Problem(problems, "$.result.error", "not a failure for this job kind");
        if (!IsBool(result["ok"], true) || !result.TryGetPropertyValue("value", out var value)) return;
        JobResults.GetValueOrDefault(kind, Json)(value, "$.result.value", problems);
        if (kind == "random" && job["input"] is JsonObject input && NumberOf(input["count"], out var want, out _) == Numeric.Double && TryBytes(value, out var bytes) && bytes.Length != want)
            Problem(problems, "$.result.value", "does not match the requested byte count");
    }

    /// <summary>
    /// Problems in an untrusted reply, empty when it has a supported shape (core's <c>replyProblems</c>). It says nothing about
    /// <c>tree</c>: a screen that fails its check isn't drawn, but the rest of its reply still counts. <see cref="ReplyTreeProblems"/> checks that.
    /// </summary>
    public static IReadOnlyList<string> ReplyProblems(JsonNode? value)
    {
        var problems = new List<string>();
        if (value is JsonObject withTree && withTree.ContainsKey("tree") && !withTree.ContainsKey("unsupportedVersion"))
            value = new JsonObject(withTree.Where(p => p.Key != "tree").Select(p => KeyValuePair.Create(p.Key, p.Value?.Copy())));
        JsonOrBytes(value, "$", problems);
        if (problems.Count > 0) return problems;
        if (value is JsonObject unsupported && unsupported.ContainsKey("unsupportedVersion"))
        {
            Shape(new() { ["v"] = ThisVersion, ["unsupportedVersion"] = Count })(value, "$", problems);
            return problems;
        }
        Shape(new() { ["v"] = ThisVersion }, new()
        {
            ["jobs"] = ArrayOf(Job), ["cancel"] = Unique, ["wakeAt"] = Timestamp, ["errandsDone"] = Unique, ["focus"] = Text, ["say"] = Text, ["canBack"] = Bool,
        })(value, "$", problems);
        if (value is JsonObject reply && reply["jobs"] is JsonArray jobs)
        {
            var ids = jobs.OfType<JsonObject>().Select(j => IsString(j["id"], out var id) ? id : null).OfType<string>().ToList();
            if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count) Problem(problems, "$.jobs", "duplicate job id");
        }
        return problems;
    }

    /// <summary>
    /// Why a reply's screen can't be drawn, empty when it can or the reply has none (core's <c>replyTreeProblems</c>). The last good
    /// screen stays when it can't.
    /// </summary>
    public static IReadOnlyList<OuroTreeProblem> ReplyTreeProblems(OuroScreenCatalog catalog, JsonObject reply)
    {
        if (!reply.TryGetPropertyValue("tree", out var tree)) return [];
        // A whole number too large for a double: no prop holds one. Looked for only in a tree that isn't nested too deep to walk.
        if (ExactWholeAt(tree) is { } large) return [new(large, "A screen holds no whole number this large. Fix: send it as text.")];
        return OuroScreenRules.TreeProblems(catalog, tree);
    }

    private static string? ExactWholeAt(JsonNode? root)
    {
        var stack = new Stack<(JsonNode? Node, string Path, int Depth)>();
        stack.Push((root, "", 0));
        var found = (string?)null;
        while (stack.Count > 0)
        {
            var (node, path, depth) = stack.Pop();
            if (node is JsonObject or JsonArray && depth >= OuroComposed.MaxNesting) return null;
            if (found is null && IsExactWhole(node)) found = path;
            if (node is JsonObject o) foreach (var (key, inner) in o.Reverse()) stack.Push((inner, $"{path}/{key}", depth + 1));
            else if (node is JsonArray a) for (var i = a.Count - 1; i >= 0; i--) stack.Push((a[i], $"{path}/{i}", depth + 1));
        }
        return found;
    }
}
