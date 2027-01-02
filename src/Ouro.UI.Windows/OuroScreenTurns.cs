// What OuroScreen does with what a person did, apart from drawing: one event at a time, each checked against the newest
// tree when its turn comes, after the app has answered the one before (core's screenEventProblems, decision
// 2026-12-29-screen-components.md, 7). Plain .NET, so it is tested off Windows (tests/Ouro.Tests/ScreenTests.cs).
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>A screen's events, in turn: each is checked when its turn comes, and only one that counts reaches the app.</summary>
internal sealed class OuroScreenTurns
{
    private readonly Queue<(JsonObject Event, JsonObject Drawn, Func<bool>? Still, TaskCompletionSource? Completion)> waiting = new();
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
        waiting.Enqueue((e.ToJson(), Tree, still, null));
        return Turns();
    }

    /// <summary>Acts like <see cref="Act"/> but completes when this event has had its turn, even if it waited.</summary>
    public Task ActAndWait(OuroScreenEvent e, Func<bool>? still = null)
    {
        if (Tree is null) return Task.CompletedTask;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Enqueue((e.ToJson(), Tree, still, completion));
        _ = Turns();
        return completion.Task;
    }

    private async Task Turns()
    {
        if (answering) return;
        answering = true;
        try
        {
            while (waiting.TryDequeue(out var next))
            {
                try
                {
                    IReadOnlyList<OuroTreeProblem> problems = Catalog is null || Tree is null ? new[] { new OuroTreeProblem("", "The screen shows no tree.") }
                        : next.Still?.Invoke() == false ? new[] { new OuroTreeProblem("/id", $"{OuroJson.Write(next.Event["id"]!)} is no longer on the screen.") }
                        : OuroScreenRules.EventProblems(Catalog, Tree, next.Event, next.Drawn);
                    if (problems.Count > 0)
                    {
                        // A refused event does nothing.
                        Refused++;
                        Refusal = problems[0];
                        Changed?.Invoke();
                        next.Completion?.TrySetResult();
                        continue;
                    }
                    Counted++;
                    Changed?.Invoke();
                    if (Answer is { } answer) await answer(Read(next.Event));
                    next.Completion?.TrySetResult();
                }
                catch (Exception error)
                {
                    next.Completion?.TrySetException(error);
                    throw;
                }
            }
        }
        finally
        {
            answering = false;
        }
    }

    private static OuroScreenEvent Read(JsonObject e) => new(
        e["id"]!.GetValue<string>(),
        e["event"]!.GetValue<string>(),
        e["value"]?.DeepClone() as JsonObject,
        e["origin"]?.GetValue<string>() switch { "pointer" => OuroPressOrigin.Pointer, "keyboard" => OuroPressOrigin.Keyboard, "assistive-technology" => OuroPressOrigin.AssistiveTechnology, _ => null });
}
