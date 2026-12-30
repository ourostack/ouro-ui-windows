// What an app host does next, with no clock, files, lock, process or screen: core's reference host (src/app-host-reference.mts) in C#, a
// preview. Its rules in words are core's standard/hx/app-host.md. Each input changes the state, and then Settle alone decides what is sent
// next, when a new brain starts, and when the lock goes. It passes every case in vendor/core/app-host.cases.json, for a browser and for a
// phone. A Windows app runs its brain inside its own process, as a phone does, so its host follows the phone's cases.

using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>Where a brain runs. In a browser the host outlives its brain and can start another; on a phone, and on Windows, it can't.</summary>
public enum OuroAppPlatform
{
    /// <summary>A browser: a brain that stops is ended, and a new one starts from what was saved.</summary>
    Web,

    /// <summary>A phone, or any app whose brain runs in its own process: a brain that stops takes the app's fallback, until the next launch.</summary>
    Phone,
}

/// <summary>What the host is doing.</summary>
public enum OuroAppPhase { New, Running, Background, Waiting, Closing, Stopped, Fallback }

/// <summary>Whether the host has the store's lock.</summary>
public enum OuroAppLock { Released, Waiting, Held }

/// <summary>Which of the app's own pages shows instead of the brain's screen.</summary>
public enum OuroAppFallback
{
    /// <summary>Another process has the store. The page offers to carry on here.</summary>
    StoreInUse,

    /// <summary>The brain and the host don't share a version of the messages: the app needs an update.</summary>
    Version,

    /// <summary>The brain stopped. The next launch starts a new one.</summary>
    BrainStopped,

    /// <summary>Two starts in a row stopped. The launch after this tries again.</summary>
    BadStarts,
}

/// <summary>An entry in the store's inbox: what a process was opened for, and how many brains have stopped with it.</summary>
public sealed class OuroAppInboxEntry(string id, JsonNode? value, int? tries = null)
{
    public string Id { get; } = id;
    public JsonNode? Value { get; } = value;

    /// <summary>How many brains have stopped after they were given it. Null when none has been counted.</summary>
    public int? Tries { get; internal set; } = tries;

    public OuroAppInboxEntry Copy() => new(Id, Value?.Copy(), Tries);

    public JsonObject ToJson()
    {
        var json = new JsonObject { ["id"] = Id, ["value"] = Value?.Copy() };
        if (Tries is { } tries) json["tries"] = tries;
        return json;
    }

    public static OuroAppInboxEntry FromJson(JsonObject json) =>
        new(json["id"]!.GetValue<string>(), json["value"]?.Copy(), json["tries"]?.GetValue<int>());
}

/// <summary>What a host reads beside the brain's files each time it gets the lock: another process may have changed all of it.</summary>
public sealed record OuroAppStore(long Revision, int UnprovedStarts, IReadOnlyList<OuroAppInboxEntry> Inbox);

/// <summary>Something that happened to the host. Each is core's case input of the same name.</summary>
public abstract record OuroAppInput
{
    private OuroAppInput() { }

    /// <summary>When it happened, in milliseconds since 1970.</summary>
    public abstract long Now { get; }

    /// <summary>
    /// The app opened. With the lock, <paramref name="Store"/> is what the host read; without it (<paramref name="Store"/> null) it read
    /// nothing, and <paramref name="Errand"/> is what it was opened for. <paramref name="KeepAs"/> names the inbox entry its link becomes if no brain takes it.
    /// </summary>
    public sealed record Open(OuroAppPlatform Platform, long At, JsonObject Start, OuroAppStore? Store, string? KeepAs = null, OuroAppInboxEntry? Errand = null, bool InBack = false) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>The host asked for the lock and hasn't got it after a second: another process has it.</summary>
    public sealed record LockBusy(long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>The lock came, and the store was read afresh.</summary>
    public sealed record LockAcquired(long At, OuroAppStore Store, JsonObject Start) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>Something the system said: a <c>life</c> or <c>device</c> message. A link or a push has <paramref name="KeepAs"/>. Going back is <see cref="Back"/>.</summary>
    public sealed record SystemMessage(JsonObject Message, string? KeepAs = null) : OuroAppInput
    {
        public override long Now => OuroAppMessages.Time(Message["now"]);
    }

    /// <summary>A person went back, with the platform's own back. The host decides who gets it.</summary>
    public sealed record Back(long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>Something a person did, with the tree that was on the screen when they did it.</summary>
    public sealed record Event(JsonObject Message, JsonNode Drawn) : OuroAppInput
    {
        public override long Now => OuroAppMessages.Time(Message["now"]);
    }

    /// <summary>What brain <paramref name="Generation"/> sent back, good or not.</summary>
    public sealed record Reply(JsonNode? Value, int Generation, long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>A job ended, with <c>{ ok, value }</c> or <c>{ ok: false, error }</c>.</summary>
    public sealed record JobResult(string Id, int Generation, JsonObject Answer, long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>A job ran past its time limit.</summary>
    public sealed record JobTimeout(string Id, int Generation, long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>Another process put an entry in the inbox.</summary>
    public sealed record InboxArrived(OuroAppInboxEntry Entry, long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>The brain stopped. <paramref name="Start"/> is for a brain that replaces it, where one can.</summary>
    public sealed record BrainFault(int Generation, long At, JsonObject Start) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>Another process asks to carry on there. Give the host a <see cref="Clock"/> <see cref="OuroAppRules.TakeoverTimeoutMs"/> later, when it lets go at the latest.</summary>
    public sealed record TakeoverAsked(long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>A person chose, on the page for <see cref="OuroAppFallback.StoreInUse"/>, to carry on here.</summary>
    public sealed record CarryOn(long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>The platform is about to put the app to sleep.</summary>
    public sealed record TimeUp(long At) : OuroAppInput
    {
        public override long Now => At;
    }

    /// <summary>Time passed. <paramref name="Ran"/> is how many milliseconds the app has been running since the last clock, or since the message in flight was sent if that was later. Time asleep doesn't count.</summary>
    public sealed record Clock(long At, double Ran, JsonObject Start) : OuroAppInput
    {
        public override long Now => At;
    }
}

/// <summary>What the host does about an input, in order. Each is core's case effect of the same name.</summary>
public abstract record OuroAppEffect
{
    private OuroAppEffect() { }

    /// <summary>The effect as core's cases hold it: no generation, and no report's wording.</summary>
    public abstract JsonObject ToJson();

    /// <summary>Ask for the lock (<c>acquire</c>, or <c>wait</c> when the app opened and found it taken), or let it go (<c>release</c>), which also takes back a request.</summary>
    public sealed record Lock(string Action) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "lock", ["action"] = Action };
    }

    /// <summary><c>append</c> an entry to the inbox, which needs no lock; <c>delete</c> one; or <c>count</c>, saving its new tries.</summary>
    public sealed record Inbox(string Action, OuroAppInboxEntry Entry) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "inbox", ["action"] = Action, ["entry"] = Entry.ToJson() };
    }

    /// <summary>Give brain <paramref name="Generation"/> this message.</summary>
    public sealed record Send(JsonObject Message, int Generation) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "send", ["message"] = Message.Copy() };
    }

    /// <summary>Show this screen.</summary>
    public sealed record Draw(JsonNode Tree) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "draw", ["tree"] = Tree.Copy() };
    }

    /// <summary>Move focus to this part.</summary>
    public sealed record Focus(string Id) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "focus", ["id"] = Id };
    }

    /// <summary>Give a screen reader these words.</summary>
    public sealed record Say(string Words) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "say", ["words"] = Words };
    }

    /// <summary>No answer is coming for this event, so its part stops waiting: a switch follows the tree, and sent words go back in their box.</summary>
    public sealed record RefuseEvent(string Id, string Event) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "refuse-event", ["id"] = Id, ["event"] = Event };
    }

    /// <summary>Begin this job for brain <paramref name="Generation"/>.</summary>
    public sealed record StartJob(JsonObject Job, int Generation) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "start-job", ["job"] = Job.Copy() };
    }

    /// <summary>Stop this job. A save that is stopped must never change the store afterwards.</summary>
    public sealed record CancelJob(string Id, int Generation) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "cancel-job", ["id"] = Id };
    }

    /// <summary>Show the app's own page instead of the brain's screen.</summary>
    public sealed record Fallback(OuroAppFallback Reason) : OuroAppEffect
    {
        public override JsonObject ToJson() => new()
        {
            ["type"] = "fallback",
            ["reason"] = Reason switch
            {
                OuroAppFallback.StoreInUse => "store-in-use",
                OuroAppFallback.Version => "version",
                OuroAppFallback.BrainStopped => "brain-stopped",
                _ => "bad-starts",
            },
        };
    }

    /// <summary>On the page for <see cref="OuroAppFallback.StoreInUse"/>, offer to carry on here.</summary>
    public sealed record OfferTakeover : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "offer-takeover" };
    }

    /// <summary>Ask the process that has the lock to let it go.</summary>
    public sealed record AskTakeover : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "ask-takeover" };
    }

    /// <summary>Who has back from now on: the brain, or the platform, which has it until it's told otherwise.</summary>
    public sealed record BackGoesTo(bool Brain) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "back-goes-to", ["to"] = Brain ? "brain" : "platform" };
    }

    /// <summary>Do what the platform does when a person goes back and the app has nothing to go back from.</summary>
    public sealed record PlatformBack : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "platform-back" };
    }

    /// <summary>Let go of brain <paramref name="Generation"/>, and end it where the platform can.</summary>
    public sealed record DropBrain(int Generation) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "drop-brain" };
    }

    /// <summary>Save the count of starts that haven't proved good, beside the store.</summary>
    public sealed record PersistStarts(int Count) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "persist-starts", ["count"] = Count };
    }

    /// <summary>Tell the app's error report.</summary>
    public sealed record Report(string Reason) : OuroAppEffect
    {
        public override JsonObject ToJson() => new() { ["type"] = "report" };
    }
}

/// <summary>
/// What an app host does next (core's reference host, in C#): give it each <see cref="OuroAppInput"/>, and do the <see cref="OuroAppEffect"/>s it
/// gives back, in order, finishing each before the next that depends on it. It keeps no clock, store, lock or screen. A preview.
/// </summary>
public sealed class OuroAppRules(OuroScreenCatalog? catalog = null)
{
    /// <summary>A brain that has held a message this long, in milliseconds of running time, has stopped.</summary>
    public const int BrainReplyTimeoutMs = 10_000;

    /// <summary>A host that is asked for the lock lets it go this long afterwards at the latest, in milliseconds.</summary>
    public const int TakeoverTimeoutMs = 2_000;

    /// <summary>A brain that has answered its start and lasts this long, or goes to the back or closes in good order, has started well.</summary>
    public const long GoodStartMs = 60_000;

    /// <summary>After this many bad starts in a row the host shows the app's own fallback.</summary>
    public const int BadStarts = 2;

    private enum JobState { Running, Finishing, AnswerWaiting, AnswerDelivered, Ended }

    private enum Takeover { None, Asked, Given }

    private enum Kind { Message, Event, Call }

    private sealed record Item(Kind Kind, JsonObject Message, JsonNode? Drawn = null, string? KeepAs = null)
    {
        public string Type => Kind switch { Kind.Event => "queued-event", Kind.Call => "queued-call", _ => TypeOf(Message) };
    }

    private sealed class OpenJob(JsonObject job, int generation, bool holdsLock)
    {
        private JobState state = JobState.Ended;

        // What was asked, until it has ended: a finished save must not keep its file in memory.
        public JsonObject? Job { get; private set; } = job;
        public string Id { get; } = Text(job["id"]);
        public string Kind { get; } = Text(job["kind"]);
        public bool Finish { get; } = OuroAppMessages.IsBool(job["finish"], true);
        public bool IsSave => OuroAppMessages.IsStoreJob(Kind);
        public int Generation { get; } = generation;

        // Finishing: a save whose brain has gone. It runs to its end and nobody is told.
        public JobState State
        {
            get => state;
            set
            {
                state = value;
                if (value is not (JobState.Running or JobState.Finishing)) Job = null;
            }
        }

        public bool HoldsLock { get; } = holdsLock;
    }

    private sealed class Leaving(string entry, List<string> saves, int generation, bool answered)
    {
        public string Entry { get; } = entry;
        public List<string> Saves { get; } = saves;
        public int Generation { get; } = generation;
        public bool Answered { get; } = answered;
    }

    private sealed class Opened(string link, string keepAs)
    {
        public string Link { get; } = link;
        public string KeepAs { get; } = keepAs;
        public int Tries { get; set; }
    }

    private readonly OuroScreenCatalog screens = catalog ?? OuroScreenRules.Catalog();
    private bool backWork;
    private JsonObject? nextStart;
    private Opened? openedWith;
    private List<string> capabilities = [];
    private long? startedAt;
    private List<Item> queue = [];
    private JsonObject? active;
    private Item? activeCall;
    private double activeMilliseconds;
    private readonly List<OpenJob> jobs = [];

    // The ids of this brain's jobs that are over. None can be used again.
    private readonly HashSet<string> usedIds = new(StringComparer.Ordinal);
    private int usedBy;
    private List<OuroAppInboxEntry> inbox = [];
    private readonly List<string> given = [];
    private List<string> counted = [];
    private Takeover takeover;
    private long? takeoverAskedAt;
    private bool canBack;
    private bool brainHasBack;
    private bool lockBusy;
    private bool inUsePage;
    private string? keptInFlight;
    private readonly List<Leaving> leaving = [];
    private Dictionary<string, string> lastWords = new();

    public OuroAppPlatform Platform { get; private set; } = OuroAppPlatform.Web;
    public OuroAppPhase Phase { get; private set; } = OuroAppPhase.New;
    public bool InForeground { get; private set; } = true;
    public OuroAppLock Lock { get; private set; } = OuroAppLock.Released;

    /// <summary>The store's revision. Each save that lands moves it on.</summary>
    public long Revision { get; private set; }

    /// <summary>The revision the brain knows. Null: there is no brain, and the next thing one gets is a start.</summary>
    public long? LoadedRevision { get; private set; }

    /// <summary>Which brain this is: 1 for the first, 2 for the next.</summary>
    public int Generation { get; private set; }

    /// <summary>Starts in a row that haven't proved good, this one included.</summary>
    public int UnprovedStarts { get; private set; }

    /// <summary>When to send <c>wake</c>, or null.</summary>
    public long? WakeAt { get; private set; }

    /// <summary>The inbox as this host knows it.</summary>
    public IReadOnlyList<OuroAppInboxEntry> Inbox => inbox;

    /// <summary>The newest tree that passed its check: what is on the screen, and what events are checked against.</summary>
    public JsonNode? Tree { get; private set; }

    /// <summary>Whether nothing starts or is sent again: the app is on its way out, or its fallback is showing.</summary>
    public bool Ended => Phase is OuroAppPhase.Closing or OuroAppPhase.Stopped or OuroAppPhase.Fallback;

    private static string Text(JsonNode? node) => OuroAppMessages.IsString(node, out var s) ? s : "";
    private static string TypeOf(JsonObject? message) => Text(message?["type"]);
    private string ActiveType => TypeOf(active);
    private string ActiveId => Text(active?["id"]);

    private static bool IsCall(JsonObject message) => TypeOf(message) == "device" && Text(message["change"]) is "link" or "push";
    private static bool IsBack(JsonObject message) => TypeOf(message) == "device" && Text(message["change"]) == "back";
    private static Int128 Since(long now, long then) => (Int128)now - then;
    private static bool Holds(JsonNode? node, string id) =>
        node is JsonObject o && (Text(o["id"]) == id || (o["children"] is JsonArray children && children.Any(child => Holds(child, id))));

    private static JsonObject Message(long now, string type, params (string Key, JsonNode? Value)[] fields)
    {
        var message = new JsonObject { ["v"] = OuroAppMessages.Version, ["now"] = now, ["type"] = type };
        foreach (var (key, value) in fields) message[key] = value;
        return message;
    }

    private static JsonObject Failure(string error) => new() { ["ok"] = false, ["error"] = error };

    private OpenJob? FindJob(string id, int generation) => jobs.Find(item => item.Id == id && item.Generation == generation);

    /// <summary>Problems in what the kit itself hands the host. A reply is checked part by part, and a job's result where it's used.</summary>
    public static IReadOnlyList<string> InputProblems(OuroAppInput input)
    {
        IEnumerable<string> If(bool wrong, string problem) => wrong ? [problem] : [];
        return input switch
        {
            OuroAppInput.Open open => [.. OuroAppMessages.MessageProblems(open.Start),
                .. If(open.Start["link"] is not null && (open.Store is not null ? string.IsNullOrEmpty(open.KeepAs) : open.Errand is null), "open: a link needs an id for the inbox")],
            OuroAppInput.LockAcquired acquired => OuroAppMessages.MessageProblems(acquired.Start),
            OuroAppInput.BrainFault fault => OuroAppMessages.MessageProblems(fault.Start),
            OuroAppInput.Clock clock => OuroAppMessages.MessageProblems(clock.Start),
            OuroAppInput.SystemMessage system => [.. OuroAppMessages.MessageProblems(system.Message),
                .. If(TypeOf(system.Message) is not ("life" or "device"), "message: the system says only life or device"),
                .. If(IsBack(system.Message), "message: back is an input of its own"),
                .. If(IsCall(system.Message) && string.IsNullOrEmpty(system.KeepAs), "keepAs: a link or a push needs an id for the inbox")],
            OuroAppInput.Event ev => OuroAppMessages.MessageProblems(ev.Message),
            _ => [],
        };
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Small steps
    // ---------------------------------------------------------------------------------------------------------------

    private void Answer(OpenJob item, JsonObject result, long now)
    {
        item.State = JobState.AnswerWaiting;
        queue.Add(new(Kind.Message, Message(now, "answer", ("id", item.Id), ("result", result))));
    }

    // Stop a job, and take its answer back out of the queue if it's waiting there.
    private void Cancel(OpenJob item, List<OuroAppEffect> effects, long? answerAt)
    {
        if (item.State is JobState.Ended or JobState.AnswerDelivered) return;
        if (item.State is JobState.Running or JobState.Finishing) effects.Add(new OuroAppEffect.CancelJob(item.Id, item.Generation));
        if (item.Generation == Generation) queue.RemoveAll(m => m.Type == "answer" && Text(m.Message["id"]) == item.Id);
        var told = answerAt is not null && item.State != JobState.Finishing;
        item.State = JobState.Ended;
        SaveEnded(item, false, effects);
        if (told) Answer(item, Failure("cancelled"), answerAt!.Value);
    }

    // An errand goes once every save it waits for has landed. When one didn't, the entry stays.
    private void SaveEnded(OpenJob item, bool landed, List<OuroAppEffect> effects)
    {
        bool Waits(Leaving l) => l.Generation == item.Generation && l.Saves.Contains(item.Id);
        if (!landed)
        {
            leaving.RemoveAll(Waits);
            return;
        }
        foreach (var l in leaving.Where(Waits)) l.Saves.RemoveAll(id => id == item.Id);
        ClearInbox(effects);
    }

    private void ClearInbox(List<OuroAppEffect> effects)
    {
        if (Lock != OuroAppLock.Held) return;
        foreach (var l in leaving.Where(l => l.Saves.Count == 0).ToList())
        {
            if (inbox.Find(e => e.Id == l.Entry) is { } entry) effects.Add(new OuroAppEffect.Inbox("delete", entry.Copy()));
            inbox.RemoveAll(e => e.Id == l.Entry);
        }
        leaving.RemoveAll(l => l.Saves.Count == 0);
    }

    private void ClearStarts(List<OuroAppEffect> effects)
    {
        if (Lock != OuroAppLock.Held) return;
        startedAt = null;
        if (UnprovedStarts == 0) return;
        UnprovedStarts = 0;
        if (Platform == OuroAppPlatform.Phone) effects.Add(new OuroAppEffect.PersistStarts(0));
    }

    // Only a brain that is still there, and has answered its start, has started well.
    private void StartedWell(List<OuroAppEffect> effects)
    {
        if (LoadedRevision is not null && ActiveType != "start") ClearStarts(effects);
    }

    // A time before it was asked means the device's clock was set back, and then nobody knows how long it has been.
    private static bool TakeoverIsDue(long now, long askedAt) => Since(now, askedAt) >= TakeoverTimeoutMs || Since(now, askedAt) < 0;

    private bool LastedAMinute(long now) => startedAt is { } at && Since(now, at) >= GoodStartMs;

    private void AskForLock(List<OuroAppEffect> effects)
    {
        if (Lock != OuroAppLock.Released) return;
        Lock = OuroAppLock.Waiting;
        effects.Add(new OuroAppEffect.Lock("acquire"));
    }

    // An app that has let go in the back takes the lock again for this.
    private void WakeForWork(List<OuroAppEffect> effects)
    {
        if (Lock != OuroAppLock.Released) return;
        if (!InForeground) backWork = true;
        AskForLock(effects);
    }

    private static void Count(OuroAppInboxEntry entry, int more, List<OuroAppEffect> effects)
    {
        entry.Tries = (entry.Tries ?? 0) + more;
        effects.Add(new OuroAppEffect.Inbox("count", entry.Copy()));
    }

    // Like a press, a waiting back goes with its screen: done later, it could take a person somewhere they never asked to go.
    private void ForgetBacks() => queue.RemoveAll(i => i.Kind == Kind.Message && IsBack(i.Message));

    private void ShowInUse(List<OuroAppEffect> effects)
    {
        ForgetBacks();
        inUsePage = true;
        effects.Add(new OuroAppEffect.Fallback(OuroAppFallback.StoreInUse));
        effects.Add(new OuroAppEffect.OfferTakeover());
    }

    private bool BusyWith(string id) => (ActiveType == "errand" && ActiveId == id) || keptInFlight == id;

    // A brain that hasn't stopped did no harm with what it isn't still busy with.
    private void TakeBackTries(List<OuroAppEffect> effects)
    {
        if (Lock != OuroAppLock.Held) return;
        foreach (var entry in inbox)
            if (counted.Contains(entry.Id) && !BusyWith(entry.Id)) Count(entry, -1, effects);
    }

    private void LetGo(List<OuroAppEffect> effects)
    {
        ForgetBacks();
        takeoverAskedAt = null;
        backWork = false;
        lockBusy = false;
        TakeBackTries(effects);
        // What it's still busy with keeps its count until the brain answers, so one brain never counts twice.
        counted = counted.Where(BusyWith).ToList();
        if (Lock != OuroAppLock.Released) effects.Add(new OuroAppEffect.Lock("release"));
        Lock = OuroAppLock.Released;
        if (takeover != Takeover.None && !Ended)
        {
            takeover = Takeover.Given;
            ShowInUse(effects);
            // A person who came back to this one gets it when the other closes. It asks nobody to let go.
            if (InForeground) AskForLock(effects);
        }
    }

    private void GotLock(OuroAppStore store, List<OuroAppEffect> effects)
    {
        Lock = OuroAppLock.Held;
        lockBusy = false;
        Revision = store.Revision;
        inbox = store.Inbox.Select(e => e.Copy()).ToList();
        // A phone's waiting links and pushes are in the inbox, where another process may have dealt with them meanwhile.
        if (Platform == OuroAppPlatform.Phone) queue.RemoveAll(i => i.Kind == Kind.Call && !inbox.Any(e => e.Id == i.KeepAs && MayGive(e)));
        // In a browser the host outlives its brain, so it counts for itself: a page reloaded in a hurry isn't a bad start.
        if (Platform == OuroAppPlatform.Phone) UnprovedStarts = store.UnprovedStarts;
        // Another process has changed what this brain read, so it's out of date.
        if (LoadedRevision is not null && LoadedRevision != store.Revision)
        {
            var closing = IsClosing;
            ForgetBrain(effects);
            if (closing) Leave(effects);
        }
        ClearInbox(effects);
        if (!Ended && LoadedRevision is null && UnprovedStarts >= BadStarts) ShowFallback(OuroAppFallback.BadStarts, effects);
    }

    private static OuroAppEffect.RefuseEvent Refuse(JsonObject message) => new(Text(message["id"]), Text(message["event"]));

    private void RefuseWaitingEvents(List<OuroAppEffect> effects)
    {
        foreach (var item in queue.Where(i => i.Kind == Kind.Event)) effects.Add(Refuse(item.Message));
        queue.RemoveAll(i => i.Kind == Kind.Event);
    }

    // No brain here can take these, so they go in the inbox for the next one. That needs no lock. A phone's are there already.
    private void KeepWaitingCalls(List<OuroAppEffect> effects)
    {
        if (Platform == OuroAppPlatform.Web)
        {
            if (openedWith is not null) effects.Add(Keep("link", JsonValue.Create(openedWith.Link), openedWith.KeepAs, openedWith.Tries));
            foreach (var item in queue.Where(i => i.Kind == Kind.Call)) effects.Add(Keep(item.Message, item.KeepAs!));
        }
        openedWith = null;
        queue.RemoveAll(i => i.Kind == Kind.Call);
    }

    // The app may be ended in its sleep, so what the brain hasn't answered yet goes in the inbox too, and out again if it does answer.
    private void KeepCallInFlight(List<OuroAppEffect> effects)
    {
        if (Platform == OuroAppPlatform.Phone)
        {
            activeCall = null;
            return;
        }
        var id = activeCall?.KeepAs ?? openedWith?.KeepAs;
        if (active is null || id is null) return;
        if (activeCall is not null) effects.Add(Keep(activeCall.Message, id));
        activeCall = null;
        keptInFlight = id;
        given.Add(id);
    }

    private static OuroAppEffect.Inbox Keep(JsonObject call, string id, int tries = 0) => Keep(Text(call["change"]), call["value"], id, tries);

    private static OuroAppEffect.Inbox Keep(string change, JsonNode? value, string id, int tries = 0) =>
        new("append", new OuroAppInboxEntry(id, new JsonObject { [change] = value?.Copy() }, tries > 0 ? tries : null));

    // A phone writes a link or a push down the moment it comes, so a crash can't lose it.
    private void KeepOnArrival(OuroAppEffect.Inbox kept, List<OuroAppEffect> effects)
    {
        effects.Add(kept);
        inbox.Add(kept.Entry.Copy());
    }

    private bool EventCounts(Item item)
    {
        if (Tree is null) return false;
        var ev = new JsonObject(item.Message.Where(p => p.Key is not ("v" or "now" or "type")).Select(p => KeyValuePair.Create(p.Key, p.Value?.Copy())));
        var id = Text(ev["id"]);
        var words = Text(ev["event"]) == "change" && ev["value"] is JsonObject value && IsPlainNumber(value["edit"]) ? OuroAppMessages.Write(value) : null;
        var here = Holds(Tree, id);
        // What a person typed in a field that has gone still counts, but once, checked against the tree that held it.
        if (!here && (words is null || lastWords.GetValueOrDefault(id) == words)) return false;
        if (OuroScreenRules.EventProblems(screens, here ? Tree : item.Drawn, ev, item.Drawn).Count > 0) return false;
        if (words is not null) lastWords[id] = words;
        return true;
    }

    private static bool IsPlainNumber(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number && !OuroAppMessages.IsExactWhole(node);

    // Forget everything that belonged to the old brain. Its saves run on; what a person or the system did waits for the new one.
    private void ForgetBrain(List<OuroAppEffect> effects, bool stopped = false)
    {
        if (LoadedRevision is null) return;
        ForgetBacks();
        effects.Add(new OuroAppEffect.DropBrain(Generation));
        if (ActiveType == "event") effects.Add(Refuse(active!));
        foreach (var item in jobs)
        {
            if (item.State == JobState.Running && item.IsSave) item.State = JobState.Finishing;
            else if (item.State == JobState.Running) Cancel(item, effects, null);
            else if (item.State != JobState.Finishing) item.State = JobState.Ended;
        }
        queue.RemoveAll(i => i.Type is not ("queued-event" or "queued-call" or "device" or "life"));
        if (!stopped) TakeBackTries(effects);
        if (stopped)
        {
            // A phone's is in the inbox already, its try counted.
            if (activeCall is not null && Platform == OuroAppPlatform.Web)
            {
                // It may be what stopped it, so it waits its turn among the errands.
                var effect = Keep(activeCall.Message, activeCall.KeepAs!, 1);
                effects.Add(effect);
                inbox.Add(effect.Entry.Copy());
            }
            if (openedWith is not null && ActiveType == "start") openedWith.Tries++;
            if (Lock == OuroAppLock.Held)
                foreach (var entry in inbox)
                    if (given.Contains(entry.Id) && !counted.Contains(entry.Id)) Count(entry, 1, effects);
            backWork = false;
        }
        else if (activeCall is not null) queue.Insert(0, activeCall);
        active = null;
        activeCall = null;
        keptInFlight = null;
        LoadedRevision = null;
        canBack = false;
        startedAt = null;
        WakeAt = null;
        given.Clear();
        counted = [];
        // It answered these, but what it learned from them went with it.
        leaving.RemoveAll(l => l.Answered);
        lastWords = new();
    }

    private void ShowFallback(OuroAppFallback reason, List<OuroAppEffect> effects)
    {
        // A brain that says it can't run has answered, so it isn't busy with the link that opened the app.
        if (reason == OuroAppFallback.Version) keptInFlight = null;
        ForgetBrain(effects);
        RefuseWaitingEvents(effects);
        KeepWaitingCalls(effects);
        queue = [];
        Phase = OuroAppPhase.Fallback;
        effects.Add(new OuroAppEffect.Fallback(reason));
        // The next launch tries again: an app that never got past its fallback could never be mended by an update to its data.
        if (reason != OuroAppFallback.BrainStopped) ClearStarts(effects);
    }

    private bool IsClosing => (active is not null && IsClosingMessage(active)) || queue.Any(i => i.Kind == Kind.Message && IsClosingMessage(i.Message));
    private static bool IsClosingMessage(JsonObject m) => TypeOf(m) == "life" && Text(m["state"]) == "closing";

    // Close with no brain: none starts just to be told.
    private void Leave(List<OuroAppEffect> effects)
    {
        ForgetBrain(effects);
        RefuseWaitingEvents(effects);
        KeepWaitingCalls(effects);
        queue = [];
        Phase = OuroAppPhase.Closing;
    }

    private void BrainStopped(long now, List<OuroAppEffect> effects)
    {
        // Its last reply has come, or it never had one: either way it's no longer needed.
        if (Ended || LoadedRevision is null) return;
        if (LastedAMinute(now)) StartedWell(effects);
        var closing = IsClosing;
        ForgetBrain(effects, stopped: true);
        if (!closing && UnprovedStarts < BadStarts && Platform == OuroAppPlatform.Web)
        {
            RefuseWaitingEvents(effects);
            return;
        }
        if (closing) Leave(effects);
        else ShowFallback(UnprovedStarts >= BadStarts ? OuroAppFallback.BadStarts : OuroAppFallback.BrainStopped, effects);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // What happens next
    // ---------------------------------------------------------------------------------------------------------------

    // An errand that two brains stopped with waits for an update of the app.
    private static bool MayGive(OuroAppInboxEntry entry) => (entry.Tries ?? 0) < 2;

    // After a bad start errands wait until this one has proved good, so an errand that stops the brain can't keep the app shut.
    private OuroAppInboxEntry? NextErrand() =>
        LoadedRevision is null || UnprovedStarts > 1 ? null : inbox.Find(entry => !given.Contains(entry.Id) && MayGive(entry));

    private bool BackIsTheBrains => canBack && !Ended && !inUsePage && !IsClosing;

    // The platform hears who has back as soon as that changes, before anybody goes back.
    private void SettleBack(List<OuroAppEffect> effects)
    {
        if (BackIsTheBrains == brainHasBack) return;
        brainHasBack = BackIsTheBrains;
        effects.Add(new OuroAppEffect.BackGoesTo(brainHasBack));
    }

    private OuroAppPhase PhaseOfLock => Lock switch { OuroAppLock.Held => OuroAppPhase.Running, OuroAppLock.Waiting => OuroAppPhase.Waiting, _ => OuroAppPhase.Background };

    // Send the next message, start a new brain, let the lock go or stop, whichever is due. Nothing else decides those.
    private void Settle(long now, List<OuroAppEffect> effects)
    {
        if (!Ended) Phase = PhaseOfLock;
        var running = jobs.Where(item => item.State is JobState.Running or JobState.Finishing).ToList();
        if (Phase == OuroAppPhase.Fallback)
        {
            if (running.Count == 0) LetGo(effects);
            return;
        }
        if (Phase == OuroAppPhase.Closing)
        {
            if (running.Count > 0) return;
            if (LoadedRevision is not null) effects.Add(new OuroAppEffect.DropBrain(Generation));
            StartedWell(effects);
            LoadedRevision = null;
            Phase = OuroAppPhase.Stopped;
            LetGo(effects);
            return;
        }
        if (Lock == OuroAppLock.Held && takeover == Takeover.Given && InForeground) takeover = Takeover.None;
        if (Lock == OuroAppLock.Held && inUsePage)
        {
            // The app is back here, so its screen is too.
            inUsePage = false;
            if (Tree is not null) effects.Add(new OuroAppEffect.Draw(Tree.Copy()));
        }
        if (Lock != OuroAppLock.Held || active is not null) return;

        if (LoadedRevision is null && (InForeground || backWork || queue.Count > 0 || inbox.Any(MayGive)))
        {
            // A new brain reads what was saved, so the old one's saves end first.
            if (nextStart is null || running.Any(item => item.State == JobState.Finishing)) return;
            var start = (JsonObject)nextStart.Copy();
            start["now"] = now;
            start["link"] = openedWith?.Link;
            Generation++;
            LoadedRevision = Revision;
            capabilities = start["capabilities"] is JsonArray kinds ? kinds.Select(Text).ToList() : [];
            nextStart = null;
            startedAt = now;
            UnprovedStarts++;
            if (Platform == OuroAppPlatform.Phone) effects.Add(new OuroAppEffect.PersistStarts(UnprovedStarts));
            if (!InForeground) backWork = true;
            // A start doesn't say where the app is, so a brain born in the back hears it next.
            if (!InForeground && !queue.Any(i => i.Type == "life")) queue.Insert(0, new(Kind.Message, Message(now, "life", ("state", "background"))));
            queue.Insert(0, new(Kind.Message, start));
        }

        while (true)
        {
            if (queue.Count == 0)
            {
                if (NextErrand() is { } errand)
                {
                    given.Add(errand.Id);
                    if (Platform == OuroAppPlatform.Phone)
                    {
                        counted.Add(errand.Id);
                        Count(errand, 1, effects);
                    }
                    queue.Add(new(Kind.Message, Message(now, "errand", ("id", errand.Id), ("value", errand.Value?.Copy()))));
                }
                else
                {
                    // Nothing to say and nothing to wait for: an app in the back lets go.
                    if ((InForeground && takeover != Takeover.Asked) || running.Any(item => item.HoldsLock || item.State == JobState.Finishing)) return;
                    StartedWell(effects);
                    // Errands that waited for this start to prove good can go now.
                    if (NextErrand() is not null) continue;
                    LetGo(effects);
                    Phase = PhaseOfLock;
                    return;
                }
            }
            var next = queue[0];
            queue.RemoveAt(0);
            // Its turn has come, and every reply before it has changed the screen by now.
            if (next.Kind == Kind.Event && !EventCounts(next))
            {
                effects.Add(Refuse(next.Message));
                continue;
            }
            active = next.Message;
            activeCall = next.Kind == Kind.Call ? next : null;
            var call = next.Kind == Kind.Call ? next.KeepAs : next.Type == "start" ? openedWith?.KeepAs : null;
            if (Platform == OuroAppPlatform.Phone && inbox.Find(e => e.Id == call) is { } entry)
            {
                // Its try is counted before it's given, as an errand's is.
                keptInFlight = entry.Id;
                given.Add(entry.Id);
                counted.Add(entry.Id);
                Count(entry, 1, effects);
            }
            if (next.Type == "answer" && FindJob(Text(next.Message["id"]), Generation) is { } answered) answered.State = JobState.AnswerDelivered;
            if (!InForeground && next.Type is "wake" or "errand" or "queued-call") backWork = true;
            activeMilliseconds = 0;
            effects.Add(new OuroAppEffect.Send((JsonObject)active.Copy(), Generation));
            return;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // A reply
    // ---------------------------------------------------------------------------------------------------------------

    // Each part stands on its own: one that fails its check is reported and left out, and the rest counts.
    private JsonObject SoundParts(JsonObject reply, long now, List<OuroAppEffect> effects, List<JsonObject> newJobs, out bool jobLeftOut)
    {
        var sound = new JsonObject { ["v"] = OuroAppMessages.Version };
        jobLeftOut = false;
        bool Check(string key, JsonNode? value)
        {
            var part = new JsonObject { ["v"] = OuroAppMessages.Version };
            part[key] = value;
            var problems = OuroAppMessages.ReplyProblems(part);
            if (problems.Count > 0) effects.Add(new OuroAppEffect.Report(string.Join("; ", problems)));
            return problems.Count == 0;
        }
        foreach (var (key, value) in reply)
        {
            if (key == "v") continue;
            if (key != "jobs" || value is not JsonArray list)
            {
                if (Check(key, value?.Copy())) sound[key] = value?.Copy();
                else if (key == "jobs") jobLeftOut = true;
                continue;
            }
            foreach (var job in list)
            {
                var id = job is JsonObject o && OuroAppMessages.IsString(o["id"], out var s) && !OuroAppMessages.IsBlank(s) ? s : null;
                if (id is not null && (usedIds.Contains(id) || FindJob(id, Generation) is not null || newJobs.Any(j => Text(j["id"]) == id)))
                {
                    effects.Add(new OuroAppEffect.Report($"job {id} has had its answer promised already"));
                    jobLeftOut = true;
                    continue;
                }
                if (Check("jobs", new JsonArray(job?.Copy())))
                {
                    newJobs.Add((JsonObject)job!.Copy());
                    continue;
                }
                jobLeftOut = true;
                if (id is not null)
                {
                    // The brain may be waiting for it, so it hears that it won't happen.
                    var item = new OpenJob(new JsonObject { ["id"] = id, ["kind"] = "", ["input"] = null }, Generation, false);
                    jobs.Add(item);
                    Answer(item, Failure("refused"), now);
                }
            }
        }
        return sound;
    }

    private void TakeReply(JsonNode? raw, long now, List<OuroAppEffect> effects)
    {
        var was = active;
        if (was is null)
        {
            effects.Add(new OuroAppEffect.Report("a reply with no message in flight"));
            return;
        }
        if (raw is not JsonObject reply || !OuroAppMessages.IsVersion(reply["v"]) || reply.ContainsKey("unsupportedVersion"))
        {
            if (TypeOf(was) == "start" && raw is JsonObject versioned && versioned.ContainsKey("v")) ShowFallback(OuroAppFallback.Version, effects);
            // Otherwise it isn't a reply, and a brain that sends none is stopped after ten seconds.
            else effects.Add(new OuroAppEffect.Report("not a reply"));
            return;
        }
        active = null;
        activeCall = null;
        if (TypeOf(was) == "start") openedWith = null;
        // Answering a link or a push is being done with it, wherever it's kept.
        List<string> kept = keptInFlight is null ? [] : [keptInFlight];
        keptInFlight = null;
        if (TypeOf(was) == "answer" && FindJob(Text(was["id"]), Generation) is { } answered) answered.State = JobState.Ended;
        var closing = IsClosingMessage(was);
        if (closing) Phase = OuroAppPhase.Closing;
        var newJobs = new List<JsonObject>();
        var sound = SoundParts(reply, now, effects, newJobs, out var jobLeftOut);

        // It answers with the newest state, so a wake still waiting from before is out of date.
        WakeAt = closing || !sound.ContainsKey("wakeAt") ? null : OuroAppMessages.Time(sound["wakeAt"]);
        queue.RemoveAll(i => i.Type == "wake");

        var treeProblems = OuroAppMessages.ReplyTreeProblems(screens, sound);
        if (treeProblems.Count > 0)
        {
            // The last good screen stays, and so do its focus and its words: these were about a screen nobody sees.
            effects.Add(new OuroAppEffect.Report(string.Join("; ", treeProblems.Select(p => $"{p.Path}: {p.Message}"))));
        }
        else
        {
            if (sound.ContainsKey("canBack")) canBack = OuroAppMessages.IsBool(sound["canBack"], true);
            if (sound["tree"] is { } tree)
            {
                // A field that comes back numbers its edits from the start again.
                var before = Tree;
                lastWords = lastWords.Where(w => !Holds(tree, w.Key) || (before is not null && Holds(before, w.Key))).ToDictionary(w => w.Key, w => w.Value);
                Tree = tree.Copy();
                // While the page for `store-in-use` is up, the screen waits for the lock.
                if (!inUsePage) effects.Add(new OuroAppEffect.Draw(tree.Copy()));
            }
            if (sound.ContainsKey("focus"))
            {
                var focus = Text(sound["focus"]);
                if (Tree is not null && Holds(Tree, focus)) effects.Add(new OuroAppEffect.Focus(focus));
                else effects.Add(new OuroAppEffect.Report($"focus {focus} is not on the screen"));
            }
            if (sound.ContainsKey("say")) effects.Add(new OuroAppEffect.Say(Text(sound["say"])));
        }

        foreach (var job in newJobs)
        {
            var item = new OpenJob((JsonObject)job.Copy(), Generation, OuroAppMessages.IsStoreJob(Text(job["kind"])) || backWork);
            jobs.Add(item);
            var kind = item.Kind;
            var refusal =
                !OuroAppMessages.JobKinds.Contains(kind) && !(kind.StartsWith("App.", StringComparison.Ordinal) && capabilities.Contains(kind)) ? "unsupported"
                : item.IsSave && Lock != OuroAppLock.Held ? "locked"
                : closing && !OuroAppMessages.IsBool(job["finish"], true) && !item.IsSave ? "cancelled"
                : null;
            if (refusal is not null)
            {
                Answer(item, Failure(refusal), now);
                continue;
            }
            item.State = JobState.Running;
            effects.Add(new OuroAppEffect.StartJob((JsonObject)job.Copy(), Generation));
        }
        if (sound["cancel"] is JsonArray cancels)
            foreach (var id in cancels.Select(Text))
                if (FindJob(id, Generation) is { } item) Cancel(item, effects, now);
        // The brain may say it's done while a save still runs, or before it has heard that one failed.
        var runningSaves = jobs.Where(item => item.Generation == Generation && item.IsSave && item.State == JobState.Running).Select(item => item.Id).ToList();
        var failed = jobLeftOut || queue.Any(m => m.Type == "answer" && m.Message["result"] is JsonObject result && OuroAppMessages.IsBool(result["ok"], false) &&
            jobs.Any(item => item.Id == Text(m.Message["id"]) && item.Generation == Generation && item.IsSave));
        IEnumerable<string> done = sound["errandsDone"] is JsonArray named ? named.Select(Text) : [];
        foreach (var id in kept.Concat(done).ToList())
        {
            if ((!kept.Contains(id) && !inbox.Any(e => e.Id == id)) || !given.Contains(id)) effects.Add(new OuroAppEffect.Report($"no errand {id} was given"));
            else if (!failed)
            {
                leaving.RemoveAll(l => l.Entry == id);
                leaving.Add(new(id, [.. runningSaves], Generation, kept.Contains(id)));
            }
        }
        ClearInbox(effects);

        if (closing)
        {
            // Nobody is left to hear an answer.
            foreach (var item in jobs.ToList())
                if (item.State == JobState.Running && !item.Finish && !item.IsSave) Cancel(item, effects, null);
            RefuseWaitingEvents(effects);
            KeepWaitingCalls(effects);
            queue = [];
        }
    }

    // Stop what holds the lock and let go at once: iOS ends an app that sleeps with a lock.
    private void StopAndLetGo(long now, List<OuroAppEffect> effects)
    {
        foreach (var item in jobs.ToList())
            if ((item.State == JobState.Running && (item.HoldsLock || Ended)) || item.State == JobState.Finishing) Cancel(item, effects, now);
        if (IsClosing) Leave(effects);
        if (Ended) return;
        KeepCallInFlight(effects);
        KeepWaitingCalls(effects);
        StartedWell(effects);
        LetGo(effects);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // One step
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Take one input, and say what to do about it, in order.</summary>
    public IReadOnlyList<OuroAppEffect> Step(OuroAppInput input)
    {
        var effects = new List<OuroAppEffect>();
        var problems = InputProblems(input);
        if (problems.Count > 0)
        {
            effects.Add(new OuroAppEffect.Report(string.Join("; ", problems)));
            return effects;
        }
        var now = input.Now;
        var start = input switch
        {
            OuroAppInput.Open o => o.Start,
            OuroAppInput.LockAcquired a => a.Start,
            OuroAppInput.BrainFault f => f.Start,
            OuroAppInput.Clock c => c.Start,
            _ => null,
        };
        if (start is not null) nextStart = (JsonObject)start.Copy();

        switch (input)
        {
            case OuroAppInput.Open open:
                Platform = open.Platform;
                InForeground = !open.InBack;
                backWork = !InForeground;
                if (open.Store is null)
                {
                    Lock = OuroAppLock.Waiting;
                    effects.Add(new OuroAppEffect.Lock("wait"));
                    // What it was opened for is in the inbox now, so it reaches the brain from there and only from there.
                    if (open.Errand is not null) effects.Add(new OuroAppEffect.Inbox("append", open.Errand.Copy()));
                    lockBusy = true;
                    ShowInUse(effects);
                    break;
                }
                effects.Add(new OuroAppEffect.Lock("acquire"));
                if (OuroAppMessages.IsString(open.Start["link"], out var link)) openedWith = new(link, open.KeepAs!);
                if (openedWith is not null && Platform == OuroAppPlatform.Phone)
                {
                    KeepOnArrival(Keep("link", JsonValue.Create(openedWith.Link), openedWith.KeepAs), effects);
                    GotLock(open.Store with { Inbox = [.. open.Store.Inbox, .. inbox] }, effects);
                }
                else GotLock(open.Store, effects);
                break;
            case OuroAppInput.LockBusy:
                if (Ended || Lock != OuroAppLock.Waiting) break;
                lockBusy = true;
                if (InForeground && !inUsePage) ShowInUse(effects);
                break;
            case OuroAppInput.LockAcquired acquired:
                if (Lock == OuroAppLock.Held)
                {
                    effects.Add(new OuroAppEffect.Report("it has the lock already"));
                    break;
                }
                if (Lock == OuroAppLock.Released)
                {
                    // It came as the host was taking its request back.
                    effects.Add(new OuroAppEffect.Lock("release"));
                    break;
                }
                GotLock(acquired.Store, effects);
                break;
            case OuroAppInput.SystemMessage system:
                Hear(system, effects);
                break;
            case OuroAppInput.Back:
                if (BackIsTheBrains) queue.Add(new(Kind.Message, Message(now, "device", ("change", "back"))));
                else effects.Add(new OuroAppEffect.PlatformBack());
                break;
            case OuroAppInput.Event ev:
                if (Ended) effects.Add(Refuse(ev.Message));
                else queue.Add(new(Kind.Event, (JsonObject)ev.Message.Copy(), ev.Drawn.Copy()));
                break;
            case OuroAppInput.Reply reply:
                if (reply.Generation != Generation || LoadedRevision is null) break;
                TakeReply(reply.Value, now, effects);
                break;
            case OuroAppInput.JobResult or OuroAppInput.JobTimeout:
                JobEnded(input, now, effects);
                break;
            case OuroAppInput.InboxArrived arrived:
                if (Ended) break;
                if (!inbox.Any(e => e.Id == arrived.Entry.Id)) inbox.Add(arrived.Entry.Copy());
                WakeForWork(effects);
                break;
            case OuroAppInput.BrainFault fault:
                if (fault.Generation != Generation) break;
                BrainStopped(now, effects);
                break;
            case OuroAppInput.TakeoverAsked:
                // Locks are given in order, so one that was already waiting goes behind the app where somebody tapped.
                if (Lock == OuroAppLock.Waiting)
                {
                    effects.Add(new OuroAppEffect.Lock("release"));
                    effects.Add(new OuroAppEffect.Lock("acquire"));
                }
                if (Lock != OuroAppLock.Held || takeoverAskedAt is not null) break;
                takeoverAskedAt = now;
                // One that is closing or shows its fallback lets go by itself, and has no brain to tell. The limit still counts.
                if (Ended) break;
                takeover = Takeover.Asked;
                InForeground = false;
                queue.Add(new(Kind.Message, Message(now, "life", ("state", "background"))));
                break;
            case OuroAppInput.CarryOn:
                if (Ended || Lock == OuroAppLock.Held) break;
                if (!InForeground) queue.Add(new(Kind.Message, Message(now, "life", ("state", "foreground"))));
                InForeground = true;
                backWork = false;
                AskForLock(effects);
                effects.Add(new OuroAppEffect.AskTakeover());
                break;
            case OuroAppInput.TimeUp:
                if (!InForeground && Lock != OuroAppLock.Released) StopAndLetGo(now, effects);
                break;
            case OuroAppInput.Clock clock:
                if (active is not null) activeMilliseconds += clock.Ran;
                if (takeoverAskedAt is { } askedAt && TakeoverIsDue(now, askedAt))
                {
                    // Somebody is waiting in the other app, so this one lets go even if it has come to the front again.
                    StopAndLetGo(now, effects);
                    break;
                }
                if (active is not null && activeMilliseconds >= BrainReplyTimeoutMs)
                {
                    BrainStopped(now, effects);
                    break;
                }
                if (LastedAMinute(now)) StartedWell(effects);
                if (WakeAt is not { } wakeAt || Since(now, wakeAt) < 0) break;
                WakeAt = null;
                queue.Add(new(Kind.Message, Message(now, "wake")));
                WakeForWork(effects);
                break;
        }
        Settle(now, effects);
        SettleBack(effects);
        ForgetJobs();
        return effects;
    }

    // A job that is over leaves its id behind, and an old brain's leaves nothing.
    private void ForgetJobs()
    {
        if (usedBy != Generation) usedIds.Clear();
        usedBy = Generation;
        foreach (var item in jobs)
            if (item.Generation == Generation && item.State == JobState.Ended) usedIds.Add(item.Id);
        jobs.RemoveAll(item => item.State == JobState.Ended || (item.Generation != Generation && item.State is not (JobState.Running or JobState.Finishing)));
    }

    private void Hear(OuroAppInput.SystemMessage system, List<OuroAppEffect> effects)
    {
        var message = system.Message;
        var state = Text(message["state"]);
        if (TypeOf(message) == "life") InForeground = state == "foreground";
        if (IsCall(message) && Platform == OuroAppPlatform.Phone) KeepOnArrival(Keep(message, system.KeepAs!), effects);
        if (Ended)
        {
            if (IsCall(message) && Platform == OuroAppPlatform.Web) effects.Add(Keep(message, system.KeepAs!));
            return;
        }
        if (IsCall(message) && IsClosing && Lock != OuroAppLock.Held)
        {
            if (Platform == OuroAppPlatform.Web) effects.Add(Keep(message, system.KeepAs!));
            return;
        }
        if (IsCall(message))
        {
            queue.Add(new(Kind.Call, (JsonObject)message.Copy(), KeepAs: system.KeepAs));
            WakeForWork(effects);
            return;
        }
        queue.Add(new(Kind.Message, (JsonObject)message.Copy()));
        if (TypeOf(message) != "life") return;
        if (InForeground) backWork = false;
        if (state == "closing" && Lock != OuroAppLock.Held) KeepWaitingCalls(effects);
        if (state == "closing" && LoadedRevision is null) Leave(effects);
        else if (state != "background") AskForLock(effects);
        if (InForeground && lockBusy && !inUsePage) ShowInUse(effects);
    }

    private void JobEnded(OuroAppInput input, long now, List<OuroAppEffect> effects)
    {
        var (id, generation) = input switch
        {
            OuroAppInput.JobResult r => (r.Id, r.Generation),
            OuroAppInput.JobTimeout t => (t.Id, t.Generation),
            _ => throw new ArgumentException("not a job's end", nameof(input)),
        };
        var item = FindJob(id, generation);
        if (item is null || item.State is not (JobState.Running or JobState.Finishing)) return;
        var result = Failure("timed-out");
        if (input is OuroAppInput.JobResult ended)
        {
            var answer = OuroAppMessages.CopyIfJson(ended.Answer);
            var wrong = answer is null ? [$"the answer to job {id} isn't JSON, or nests too deep"]
                : OuroAppMessages.MessageProblems(Message(now, "answer", ("id", id), ("result", answer.Copy())), item.Job);
            // The brain is waiting and the save is over, whatever the kit made of it.
            if (wrong.Count > 0) effects.Add(new OuroAppEffect.Report(string.Join("; ", wrong)));
            result = wrong.Count > 0 ? Failure("refused") : answer!;
        }
        else effects.Add(new OuroAppEffect.CancelJob(id, generation));
        var told = item.State != JobState.Finishing;
        item.State = JobState.Ended;
        if (item.IsSave)
        {
            var landed = OuroAppMessages.IsBool(result["ok"], true);
            if (landed)
            {
                Revision++;
                if (LoadedRevision is not null) LoadedRevision = Revision;
            }
            SaveEnded(item, landed, effects);
        }
        if (told) Answer(item, result, now);
    }
}
