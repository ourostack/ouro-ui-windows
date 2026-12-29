// Core's app-host messages (vendor/core/ouro-app-host.mts) in C#, a preview: it can change without notice until an app has shipped with it on
// iPhone, Android and the web. The messages are JSON; times are signed 64-bit whole milliseconds and bytes are base64. Core reads a whole
// number too large for a double as an exact 64-bit one, and so does this: a JsonNode keeps the number's text, and Time reads it exactly.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>Core's app-host messages, replies and jobs, and their checks (core's <c>app-host.mts</c>). A preview.</summary>
public static partial class OuroAppMessages
{
    /// <summary>The version of the messages' shapes, in every message's and reply's <c>v</c>.</summary>
    public const int Version = 1;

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

    private static readonly JsonDocumentOptions Reading = new() { MaxDepth = 1024 };

    /// <summary>Read a message or a reply. Deeper than <see cref="OuroComposed.MaxNesting"/> still reads, so the checks can say so.</summary>
    public static JsonNode? Parse(string text) => JsonNode.Parse(text, null, Reading);

    /// <summary>Write a message or a reply, every number as it was read.</summary>
    public static string Write(JsonNode? value) => value?.ToJsonString() ?? "null";

    private const double MaxSafe = 9007199254740991;

    [GeneratedRegex(@"^-?(?:0|[1-9]\d*)\z")]
    private static partial Regex WholeText();

    [GeneratedRegex(@"^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?\z")]
    private static partial Regex Base64Text();

    private enum Numeric { No, Exact, Double }

    // As core's parseAppHostJson reads a number: a whole one too large for a double is exact (a bigint) when it fits 64 bits.
    private static Numeric NumberOf(JsonNode? node, out double value, out long exact)
    {
        value = 0;
        exact = 0;
        if (node is not JsonValue v || v.GetValueKind() != JsonValueKind.Number) return Numeric.No;
        var raw = v.ToJsonString();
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
        if (node is not JsonValue v || v.GetValueKind() != JsonValueKind.String) return false;
        value = v.GetValue<string>();
        return true;
    }

    internal static bool IsBool(JsonNode? node, bool want) => node is JsonValue v && v.GetValueKind() == (want ? JsonValueKind.True : JsonValueKind.False);

    /// <summary>Whether this is the <c>v</c> of these messages.</summary>
    public static bool IsVersion(JsonNode? node) => NumberOf(node, out var d, out _) == Numeric.Double && d == Version;

    /// <summary>Whether this is canonical base64, as core's checks want bytes.</summary>
    public static bool IsBytes(JsonNode? node)
    {
        if (!IsString(node, out var s) || !Base64Text().IsMatch(s)) return false;
        if (s.EndsWith("==", StringComparison.Ordinal)) return "AQgw".Contains(s[^3]);
        if (s.EndsWith('=')) return "AEIMQUYcgkosw048".Contains(s[^2]);
        return true;
    }

    private delegate void Check(JsonNode? value, string path, List<string> problems);

    private static void Problem(List<string> problems, string path, string expected) => problems.Add($"{path}: {expected}");

    private static readonly Check Text = (v, p, e) => { if (!IsString(v, out var s) || s.Trim().Length == 0) Problem(e, p, "expected a non-empty string"); };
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
    private static readonly Check VersionOne = (v, p, e) =>
    {
        if (NumberOf(v, out var d, out _) != Numeric.Double || d != Version) Problem(e, p, $"expected {Version}");
    };
    private static Check Literal(bool want) => (v, p, e) => { if (!IsBool(v, want)) Problem(e, p, $"expected {(want ? "true" : "false")}"); };
    private static readonly Check Nothing = (v, p, e) => { if (v is not null) Problem(e, p, "expected null"); };
    private static Check OneOf(params string[] values) => (v, p, e) =>
    {
        if (!IsString(v, out var s) || !values.Contains(s)) Problem(e, p, $"expected {string.Join(" or ", values)}");
    };
    private static readonly Check Bytes = (v, p, e) => { if (!IsBytes(v)) Problem(e, p, "expected canonical base64"); };
    private static readonly Check Seed = (v, p, e) =>
    {
        var before = e.Count;
        Bytes(v, p, e);
        if (e.Count == before && (!IsString(v, out var s) || s.Length != 44 || !s.EndsWith('='))) Problem(e, p, "expected 32 bytes");
    };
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
        optional ??= [];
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
    private static readonly Check Json = (root, path, problems) => Walk(root, path, 0, problems);

    private static void Walk(JsonNode? v, string p, int depth, List<string> e)
    {
        switch (v)
        {
            case null:
                return;
            case JsonValue j:
                switch (j.GetValueKind())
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
                for (var i = 0; i < a.Count; i++) Walk(a[i], $"{p}[{i}]", depth + 1, e);
                return;
            case JsonObject o:
                foreach (var (key, inner) in o) Walk(inner, $"{p}.{key}", depth + 1, e);
                return;
        }
    }

    private static readonly Check AnObject = (v, p, e) => { if (v is not JsonObject) Problem(e, p, "expected an object"); };

    private static readonly Check Device = Shape(new()
    {
        ["timeZone"] = Text, ["language"] = Text, ["network"] = OneOf("online", "offline"), ["textSize"] = Positive, ["reducedMotion"] = Bool,
    });

    private static Dictionary<string, Check> Envelope(string type) => new() { ["v"] = VersionOne, ["now"] = Timestamp, ["type"] = OneOf(type) };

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
        if (IsBool(o["ok"], true)) Shape(new() { ["ok"] = Literal(true), ["value"] = Json })(v, p, e);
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
            if (key.Trim().Length == 0) Problem(e, $"{p} key", "expected a non-empty string");
            AString(value, $"{p}.{key}", e);
        }
    };

    private static readonly Check Request = (v, p, e) =>
    {
        Shape(new() { ["url"] = Text, ["method"] = Text, ["headers"] = Headers, ["retryable"] = Bool }, new() { ["body"] = Bytes, ["idempotencyKey"] = Text })(v, p, e);
        if (v is JsonObject o && IsBool(o["retryable"], true) && !o.ContainsKey("idempotencyKey")) Problem(e, $"{p}.idempotencyKey", "required for a retryable request");
    };

    private static readonly Dictionary<string, Check> JobInputs = new()
    {
        ["request"] = Request,
        ["file-read"] = Shape(new() { ["path"] = Text }),
        ["file-write"] = Shape(new() { ["path"] = Text, ["bytes"] = Bytes }),
        ["file-delete"] = Shape(new() { ["path"] = Text }),
        ["setting-read"] = Shape(new() { ["key"] = Text }),
        ["setting-write"] = Shape(new() { ["key"] = Text, ["value"] = Json }),
        ["key-read"] = Shape(new() { ["key"] = Text }),
        ["key-write"] = Shape(new() { ["key"] = Text, ["bytes"] = Bytes }),
        ["random"] = Shape(new() { ["count"] = Count }),
        ["action"] = Shape(new() { ["name"] = Text, ["input"] = Json }),
    };

    private static readonly Check Status = (v, p, e) =>
    {
        if (NumberOf(v, out var d, out _) != Numeric.Double || Math.Floor(d) != d || d < 100 || d > 599) Problem(e, p, "expected an HTTP status");
    };

    private static readonly Dictionary<string, Check> JobResults = new()
    {
        ["request"] = Shape(new() { ["status"] = Status, ["headers"] = Headers, ["body"] = Bytes }),
        ["file-read"] = Bytes,
        ["file-write"] = Nothing,
        ["file-delete"] = Nothing,
        ["setting-read"] = Json,
        ["setting-write"] = Nothing,
        ["key-read"] = Bytes,
        ["key-write"] = Nothing,
        ["random"] = Bytes,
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
        if (v is JsonArray a && a.Select(Write).Distinct(StringComparer.Ordinal).Count() != a.Count) Problem(e, p, "duplicate id");
    };

    private static readonly Check Link = (v, p, e) => { if (v is not null) Text(v, p, e); };

    /// <summary>
    /// Problems in a message, empty when it has a supported shape (core's <c>messageProblems</c>). With the job it answers, an
    /// answer's id, failure and value are checked against that job too.
    /// </summary>
    public static IReadOnlyList<string> MessageProblems(JsonNode? value, JsonObject? originatingJob = null)
    {
        var problems = new List<string>();
        Json(value, "$", problems);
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
        if (IsBool(result["ok"], true) && result.TryGetPropertyValue("value", out var value) && JobResults.TryGetValue(kind, out var check))
        {
            check(value, "$.result.value", problems);
            if (kind == "random" && job["input"] is JsonObject input && NumberOf(input["count"], out var want, out _) == Numeric.Double && IsString(value, out var encoded))
            {
                var length = encoded.Length / 4.0 * 3 - (encoded.EndsWith("==", StringComparison.Ordinal) ? 2 : encoded.EndsWith('=') ? 1 : 0);
                if (length != want) Problem(problems, "$.result.value", "does not match the requested byte count");
            }
        }
    }

    /// <summary>
    /// Problems in an untrusted reply, empty when it has a supported shape (core's <c>replyProblems</c>). It says nothing about
    /// <c>tree</c>: a screen that fails its check isn't drawn, but the rest of its reply still counts. <see cref="ReplyTreeProblems"/> checks that.
    /// </summary>
    public static IReadOnlyList<string> ReplyProblems(JsonNode? value)
    {
        var problems = new List<string>();
        if (value is JsonObject withTree && withTree.ContainsKey("tree") && !withTree.ContainsKey("unsupportedVersion"))
            value = new JsonObject(withTree.Where(p => p.Key != "tree").Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())));
        Json(value, "$", problems);
        if (problems.Count > 0) return problems;
        if (value is JsonObject unsupported && unsupported.ContainsKey("unsupportedVersion"))
        {
            Shape(new() { ["v"] = VersionOne, ["unsupportedVersion"] = Count })(value, "$", problems);
            return problems;
        }
        Shape(new() { ["v"] = VersionOne }, new()
        {
            ["jobs"] = ArrayOf(Job), ["cancel"] = Unique, ["wakeAt"] = Timestamp, ["errandsDone"] = Unique, ["focus"] = Text, ["say"] = Text,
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
