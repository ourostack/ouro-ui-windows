// What OuroScreen does with what a person did, apart from drawing: one event at a time, each checked against the newest
// tree when its turn comes, after the app has answered the one before (core's screenEventProblems, decision
// 2026-12-29-screen-components.md, 7). Plain .NET, so it is tested off Windows (tests/Ouro.Tests/ScreenTests.cs).
using System.Runtime.ExceptionServices;
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>A screen's events, in turn: each is checked when its turn comes, and only one that counts reaches the app.</summary>
internal sealed class OuroScreenTurns
{
    private sealed record Waiting(JsonObject Event, OuroScreenCatalog? Catalog, JsonObject Drawn, Func<bool>? Still = null, TaskCompletionSource<bool>? Completion = null, bool Typed = false, bool Again = false, bool Held = false);

    private readonly Queue<Waiting> waiting = new();
    private bool answering;

    /// <summary>The catalog the newest tree passed with.</summary>
    public OuroScreenCatalog? Catalog { get; set; }

    /// <summary>The newest tree that passed its check, just as the app sent it. Nothing may change it: a new tree replaces it.</summary>
    public JsonObject? Tree { get; set; }

    /// <summary>The app's answer to an event that counts. The next event waits for it.</summary>
    public Func<OuroScreenEvent, Task>? Answer { get; set; }

    /// <summary>How many events counted and reached the app, and how many were refused.</summary>
    public int Counted { get; private set; }

    public int Refused { get; private set; }

    /// <summary>Why the latest refused event didn't count.</summary>
    public OuroTreeProblem? Refusal { get; private set; }

    /// <summary>An event counted or was refused.</summary>
    public event Action? Changed;

    /// <summary>
    /// A person did something to the tree on the screen now. The task ends when every event waiting has had its turn; an
    /// event that arrives while another is being answered waits, and the task for it ends at once. <paramref name="still"/> is
    /// asked when its turn comes: false when the page it was done to has given way to another, whatever that one holds.
    /// </summary>
    public Task Act(OuroScreenEvent e, Func<bool>? still = null)
    {
        if (Tree is null) return Task.CompletedTask;
        waiting.Enqueue(new(e.ToJson(), Catalog, Tree, still));
        return Turns();
    }

    /// <summary>Acts like <see cref="Act"/> but completes when this event has had its turn, even if it waited, and fails when the app fails on it. Says whether the event counted.</summary>
    public Task<bool> ActAndWait(OuroScreenEvent e, Func<bool>? still = null)
    {
        if (Tree is null) return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Enqueue(new(e.ToJson(), Catalog, Tree, still, completion, Held: true));
        Observe(Turns());
        return completion.Task;
    }

    /// <summary>
    /// Puts what a person typed in line without giving it its turn, so that what they did next can join it from the same tree
    /// first. <paramref name="again"/> says it was sent before: then it is dropped if a tree has answered it by its turn. The
    /// task completes when it has had its turn.
    /// </summary>
    public Task Add(OuroScreenEvent change, bool again = false)
    {
        if (Tree is null) return Task.CompletedTask;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Enqueue(new(change.ToJson(), Catalog, Tree, null, completion, Typed: true, again));
        return completion.Task;
    }

    /// <summary>Gives each event in line its turn, unless that is happening already. Fails with the first thing the app threw.</summary>
    public Task Run() => Turns();

    /// <summary>Whether something typed in this field is still in line, so the app hasn't heard it.</summary>
    public bool Waits(string id) => waiting.Any(w => w.Typed && w.Event["id"]!.GetValue<string>() == id);

    // What the app threw on another event in line reaches it as a Click handler's would.
    private static async void Observe(Task turns) => await turns;

    // The app failed on an event. What a person did after it goes no further: it may have needed what failed, and must not
    // happen later by itself. What they typed still goes.
    private void Drop()
    {
        var all = waiting.ToList();
        waiting.Clear();
        foreach (var w in all)
        {
            if (w.Typed) waiting.Enqueue(w);
            else Refuse(w, new("", "The app failed on the event before it."));
        }
    }

    // A refused event does nothing.
    private void Refuse(Waiting next, OuroTreeProblem why)
    {
        Refused++;
        Refusal = why;
        Changed?.Invoke();
        next.Completion?.TrySetResult(false);
    }

    // What a person typed counts even when its field has gone since: then it is checked against the tree they typed it in.
    private IReadOnlyList<OuroTreeProblem> Faults(Waiting next)
    {
        if (Catalog is null || Tree is null) return new OuroTreeProblem[] { new("", "The screen shows no tree.") };
        if (next.Still?.Invoke() == false) return new OuroTreeProblem[] { new("/id", $"{OuroJson.Write(next.Event["id"]!)} is no longer on the screen.") };
        var problems = OuroScreenRules.EventProblems(Catalog, Tree, next.Event, next.Drawn);
        return !next.Typed || problems.Count == 0 ? problems : OuroScreenRules.EventProblems(next.Catalog ?? Catalog, next.Drawn, next.Event, next.Drawn);
    }

    private async Task Turns()
    {
        if (answering) return;
        answering = true;
        ExceptionDispatchInfo? failed = null;
        try
        {
            while (waiting.TryDequeue(out var next))
            {
                try
                {
                    if (next.Again && Tree is { } newest && Edit(newest, next.Event["id"]!.GetValue<string>()) == OuroJson.Write(next.Event["value"]!["edit"]!))
                    {
                        next.Completion?.TrySetResult(true);
                        continue;
                    }
                    var problems = Faults(next);
                    if (problems.Count > 0)
                    {
                        Refuse(next, problems[0]);
                        continue;
                    }
                    Counted++;
                    Changed?.Invoke();
                    if (Answer is { } answer) await answer(Read(next.Event));
                    next.Completion?.TrySetResult(true);
                }
                catch (Exception error)
                {
                    next.Completion?.TrySetException(error);
                    if (!next.Held)
                    {
                        failed ??= ExceptionDispatchInfo.Capture(error);
                        // Read, so that it isn't reported again as one nobody saw.
                        _ = next.Completion?.Task.Exception;
                    }
                    Drop();
                }
            }
        }
        finally
        {
            answering = false;
        }
        failed?.Throw();
    }

    // The edit a tree answers in the field with this id.
    private static string? Edit(JsonObject node, string id)
    {
        if (node["id"]!.GetValue<string>() == id) return node["props"]!["edit"] is JsonValue v && v.TryGetValue<string>(out var at) ? at : null;
        foreach (var child in node["children"]!.AsArray())
            if (Edit(child!.AsObject(), id) is { } edit) return edit;
        return null;
    }

    private static OuroScreenEvent Read(JsonObject e) => new(
        e["id"]!.GetValue<string>(),
        e["event"]!.GetValue<string>(),
        e["value"]?.DeepClone() as JsonObject,
        e["origin"]?.GetValue<string>() switch { "pointer" => OuroPressOrigin.Pointer, "keyboard" => OuroPressOrigin.Keyboard, "assistive-technology" => OuroPressOrigin.AssistiveTechnology, _ => null });
}
