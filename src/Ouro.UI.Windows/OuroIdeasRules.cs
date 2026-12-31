using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ouro.Actions;

namespace Ouro.UI.Windows;

public sealed record OuroIdeaDrawing(string Screen, string? Alone, string Says);
public abstract record OuroIdea(string Id, string? Words);
public sealed record OuroIdeaMine(
    string Id, string? Words, string State, string Given, string? Answer = null, string? Line = null,
    OuroIdeaDrawing? Drawing = null, string? Spot = null, bool Unseen = false, bool Update = false,
    bool CanChange = false) : OuroIdea(Id, Words);
public sealed record OuroIdeaOther(
    string Id, string? Words, string Place, string? Answer = null, string? Line = null,
    OuroIdeaDrawing? Drawing = null, bool Wanted = false, double? Count = null, bool CanReport = true,
    string? Spot = null, bool Unseen = false, bool Update = false) : OuroIdea(Id, Words);
public sealed record OuroIdeaNew(string Id, string Spot, string Name);
public sealed record OuroIdeasPage(
    bool Open, IReadOnlyList<OuroIdeaMine> Yours, IReadOnlyList<OuroIdeaOther> Others,
    OuroIdeaNew? New = null, IReadOnlyList<string>? ReadBy = null);
public sealed record OuroIdeasNews(string Says, OuroIdeaMine? Asked = null, OuroIdea? Arrived = null);
public sealed record OuroIdeasSections(
    IReadOnlyList<OuroIdeaMine> Waiting, IReadOnlyList<OuroIdeaMine> Arrived,
    IReadOnlyList<OuroIdeaOther> IsNew, IReadOnlyList<OuroIdeaOther> Building,
    IReadOnlyList<OuroIdeaOther> Ideas, bool IsCut);

/// <summary>Pure port of core v1.18.28's ideas.mts. Unknown records are omitted; a malformed page is refused.</summary>
public static class OuroIdeasRules
{
    public static IReadOnlyDictionary<string, string> Words { get; } = new ReadOnlyDictionary<string, string>(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["title"] = "Got an idea?",
            ["yourIdea"] = "Your idea",
            ["yours"] = "Yours",
            ["building"] = "Being built",
            ["ideas"] = "Ideas",
            ["findRest"] = "Start writing to find the rest.",
            ["addPicture"] = "Add a picture",
            ["removePicture"] = "Take the picture off",
            ["pictureAdded"] = "Added. Only we see it.",
            ["pictureFailed"] = "That picture didn't open. Try another.",
            ["send"] = "Send",
            ["sending"] = "Sending",
            ["sent"] = "Sent. You'll usually get an answer in a few minutes.",
            ["replaces"] = "This replaces what you sent.",
            ["leaveIt"] = "Leave it as it was",
            ["shut"] = "We're behind, so this is shut for now.",
            ["meant"] = "Is this what you meant?",
            ["question"] = "We like it! Is this what you meant?",
            ["yes"] = "Yes, that!",
            ["changeWords"] = "Change my words",
            ["seeOthers"] = "See the other ideas",
            ["notNow"] = "Not now",
            ["showMe"] = "Show me",
            ["takeDown"] = "Take it down",
            ["tellMe"] = "Tell me on this device",
            ["want"] = "I want this",
            ["wantBuilding"] = "Tell me when it's in",
            ["wantedIn"] = "You wanted this too",
            ["willTell"] = "We'll tell you when it's in the app.",
            ["report"] = "Report this",
            ["takeBack"] = "Take back my ideas",
            ["takeBackSays"] = "This takes down everything you've sent, and everything you said you want.",
            ["takeBackYes"] = "Take them back",
            ["takeBackNo"] = "Keep them",
            ["newer"] = "It's in the newest version. Update the app to get it.",
            ["isNew"] = "New",
            ["anIdea"] = "An idea",
            ["tryAgain"] = "Try again",
            ["didNotLoad"] = "This didn't load. Check your connection.",
            ["didNotSend"] = "That didn't send. Check your connection and send it again.",
            ["didNotGoThrough"] = "That didn't go through. Check your connection and try again.",
        });

    private static readonly Regex Break = new(@"[\p{Cc}\p{Zl}\p{Zp}]", RegexOptions.CultureInvariant);
    private static readonly Regex Spaces = new(
        @"[\u0009-\u000D\u0020\u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000\uFEFF]+",
        RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Common = new(
        "the and for you your can could would should that this with have want wish when what from like more make add get let its but not are was were one some there they them then than app please into just also how who why all".Split(' '),
        StringComparer.Ordinal);

    public static OuroIdeaMine? ReadMine(JsonNode? value) => Readable(value, fields =>
    {
        var given = Needed(fields, "state");
        var state = given switch
        {
            "sent" or "deciding" => "sent",
            "kept" or "no" => "no",
            "asked" or "yes" or "in" => given,
            _ => throw new FormatException("Unknown idea state."),
        };
        return new OuroIdeaMine(Needed(fields, "id"), Needed(fields, "words"), state, given,
            Text(fields, "answer"), Text(fields, "line"), ReadDrawing(fields["drawing"]),
            Text(fields, "spot"), Flag(fields, "unseen") ?? false, Flag(fields, "update") ?? false,
            Flag(fields, "canChange") ?? (state is "sent" or "asked"));
    });

    public static OuroIdeaOther? ReadOther(JsonNode? value) => Readable(value, fields =>
    {
        var place = Needed(fields, "place");
        if (place is not ("idea" or "building" or "in" or "no")) throw new FormatException("Unknown idea place.");
        var count = fields["count"] is not JsonNode node ? 0
            : node.GetValueKind() == JsonValueKind.Number &&
              double.TryParse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
              double.IsFinite(number) && number == Math.Truncate(number) ? number
            : throw new FormatException("The store gave \"count\" as something other than a whole number.");
        var wanted = Flag(fields, "wanted") ?? false;
        return new OuroIdeaOther(Needed(fields, "id"), Text(fields, "words"), place,
            Text(fields, "answer"), Text(fields, "line"), ReadDrawing(fields["drawing"]),
            wanted, wanted && count > 0 ? count : null, Flag(fields, "canReport") ?? true,
            Text(fields, "spot"), Flag(fields, "unseen") ?? false, Flag(fields, "update") ?? false);
    });

    public static OuroIdeasPage ReadPage(JsonNode? value)
    {
        if (value is not JsonObject fields) throw new FormatException("The store's load() gave no page.");
        var open = Flag(fields, "open") ?? true;
        var yours = List(fields, "yours").Select(ReadMine).OfType<OuroIdeaMine>().ToArray();
        var others = List(fields, "others").Select(ReadOther).OfType<OuroIdeaOther>().ToArray();
        var made = Readable(fields["new"], f => new OuroIdeaNew(Needed(f, "id"), Needed(f, "spot"), Needed(f, "name")));
        var readers = fields["readBy"] is JsonArray names &&
            names.All(n => n is JsonValue v && v.TryGetValue<string>(out _))
            ? names.Select(n => n!.GetValue<string>()).ToArray() : null;
        return new(open, yours, others, made, readers);
    }

    public static string ProblemWords(Exception? error, string otherwise) =>
        error is OuroIdeasRefusal refusal ? refusal.Message : otherwise;

    public static string BeforeSend(bool board, IReadOnlyList<string> readBy, string? whoSees = null)
    {
        var who = whoSees ?? (board ? "Everyone can see your idea, without your name." : "Only we see your idea.");
        if (readBy.Count == 0) return who;
        var owned = readBy.Select(name => $"{name}'s").ToArray();
        var listed = owned.Length < 3 ? string.Join(" and ", owned)
            : $"{string.Join(", ", owned.Take(owned.Length - 1))}, and {owned[^1]}";
        return $"{who} {listed} AI {(readBy.Count == 1 ? "reads" : "read")} it first.";
    }

    public static string? ComeBack(OuroIdeaMine idea, string? sent = null) => idea.State switch
    {
        "sent" => idea.Answer ?? sent ?? "No answer yet.",
        "yes" => idea.Answer ?? "Yes! We'll tell you when it's in the app.",
        "no" => idea.Answer ?? "We're not doing this one.",
        "in" => idea.Update ? Words["newer"] : idea.Answer,
        _ => idea.Answer,
    };

    public static string? WantedCount(OuroIdeaOther idea)
    {
        if (!idea.Wanted || idea.Place is not ("idea" or "building")) return null;
        return idea.Count is not double count ? Words["willTell"]
            : $"You and {count.ToString("N0", CultureInfo.GetCultureInfo("en-US"))} other{(count == 1 ? "" : "s")} want this. {Words["willTell"]}";
    }

    public static string? Status(OuroIdeaOther idea) => idea.Place switch
    {
        "no" => idea.Answer,
        "in" => idea.Update ? Words["newer"] : idea.Wanted ? Words["wantedIn"] : null,
        _ => WantedCount(idea),
    };

    public static string NameFor(string title, string? words = null, string? line = null, OuroIdeaDrawing? drawing = null)
    {
        var about = OneLine(words ?? line ?? drawing?.Says ?? "");
        return about.Length == 0 || Break.IsMatch(about) || OuroAccessibleName.MachineIdIn(about) is not null
            ? title : $"{title}: {about}";
    }

    public static string NameFor(string title, OuroIdeaMine idea) => NameFor(title, idea.Words, idea.Line, idea.Drawing);
    public static string NameFor(string title, OuroIdeaOther idea) => NameFor(title, idea.Words, idea.Line, idea.Drawing);

    public static OuroIdeasNews? NewsFor(OuroIdeasPage? page, bool drawings = true)
    {
        if (page is null) return null;
        var ownNews = page.Yours.Any(i => i.Unseen);
        var wantedNews = page.Others.Any(i => i.Wanted && i.Unseen);
        var asked = page.Yours.FirstOrDefault(i => i.State == "asked" && i.Unseen)
            ?? (ownNews || wantedNews ? null : page.Yours.FirstOrDefault(i => i.State == "asked"));
        if (asked is not null)
            return new(drawings && asked.Drawing is not null ? "There's a drawing of your idea" : "There's an answer", asked);
        OuroIdea? arrived = page.Yours.FirstOrDefault(i => i.State == "in" && i.Unseen);
        arrived ??= page.Others.FirstOrDefault(i => i.Place == "in" && i.Wanted && i.Unseen);
        if (arrived is not null)
            return new(arrived.Words is null ? "Something you wanted is in" : $"It's in: {OneLine(arrived.Words)}", Arrived: arrived);
        if (ownNews) return new("There's an answer");
        return wantedNews ? new("There's news on one you wanted") : null;
    }

    public static OuroIdeasSections SectionsFor(OuroIdeasPage page, IReadOnlyList<OuroIdeaOther> others, string draft)
    {
        var waiting = page.Yours.Where(i => i.State != "in").ToArray();
        var arrived = page.Yours.Where(i => i.State == "in").ToArray();
        var isNew = others.Where(i => i.Place == "in").ToArray();
        var building = others.Where(i => i.Place == "building").ToArray();
        var ideas = others.Where(i => i.Place == "no" && i.Wanted).Concat(others.Where(i => i.Place == "idea")).ToArray();
        if (isNew.Length <= 12 && building.Length <= 12 && ideas.Length <= 12)
            return new(waiting, arrived, isNew, building, ideas, false);
        var wanted = Keys(draft);
        // Core's Set uses identity, not value equality: equal records can be separate entries.
        var found = new HashSet<OuroIdeaOther>(ReferenceEqualityComparer.Instance);
        foreach (var idea in isNew.Concat(building).Concat(ideas))
            if (Keys($"{idea.Words ?? ""} {idea.Line ?? ""}").Any(has =>
                wanted.Any(want => has.StartsWith(want, StringComparison.Ordinal) || want.StartsWith(has, StringComparison.Ordinal))))
                found.Add(idea);
        OuroIdeaOther[] Cut(OuroIdeaOther[] section)
        {
            var plain = 0;
            return section.Where(i => found.Count > 0 ? found.Contains(i) : i.Wanted || i.Unseen || plain++ < 12).ToArray();
        }
        return new(waiting, arrived, Cut(isNew), Cut(building), Cut(ideas), found.Count == 0);
    }

    private static string OneLine(string words) => Spaces.Replace(words, " ").Trim(' ');

    private static string[] Keys(string words)
    {
        var unmarked = Regex.Replace(words.Normalize(NormalizationForm.FormKD), @"\p{M}", "");
        // Unicode's full uppercase mapping expands ß; .NET's invariant simple mapping does not.
        var folded = unmarked.Replace("ß", "SS", StringComparison.Ordinal).ToUpperInvariant().ToLowerInvariant();
        var keys = new List<string>();
        var word = new StringBuilder();
        void Finish()
        {
            var key = word.ToString();
            if (key.Length > 2 && !Common.Contains(key)) keys.Add(key);
            word.Clear();
        }
        foreach (var rune in folded.EnumerateRunes())
            if (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber)
                word.Append(rune.ToString());
            else Finish();
        Finish();
        return keys.ToArray();
    }

    private static OuroIdeaDrawing? ReadDrawing(JsonNode? value) =>
        Readable(value, f => new OuroIdeaDrawing(Needed(f, "screen"), Text(f, "alone"), Needed(f, "says")));

    private static T? Readable<T>(JsonNode? value, Func<JsonObject, T> read) where T : class
    {
        if (value is not JsonObject fields) return null;
        try { return read(fields); }
        catch (Exception error) when (error is InvalidOperationException or FormatException or ArgumentException) { return null; }
    }

    private static string? Text(JsonObject fields, string key) =>
        fields[key] is not JsonNode value ? null
            : value is JsonValue scalar && scalar.TryGetValue<string>(out var text) ? text
            : throw new FormatException($"The store gave \"{key}\" as something other than a string.");

    private static string Needed(JsonObject fields, string key) =>
        Text(fields, key) ?? throw new FormatException($"The store left out \"{key}\".");

    private static bool? Flag(JsonObject fields, string key) =>
        fields[key] is not JsonNode value ? null
            : value is JsonValue scalar && scalar.TryGetValue<bool>(out var flag) ? flag
            : throw new FormatException($"The store gave \"{key}\" as something other than a boolean.");

    private static IEnumerable<JsonNode?> List(JsonObject fields, string key) =>
        fields[key] is not JsonNode value ? []
            : value is JsonArray list ? list
            : throw new FormatException($"The store gave \"{key}\" as something other than a list.");
}
