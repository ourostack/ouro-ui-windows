// What OuroScreen does with what a person did, apart from drawing: one event at a time, each checked against the newest
// tree when its turn comes, after the app has answered the one before (core's screenEventProblems, decision
// 2026-12-29-screen-components.md, 7). Plain .NET, so it is tested off Windows (tests/Ouro.Tests/ScreenTests.cs).
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>A screen's events, in turn: each is checked when its turn comes, and only one that counts reaches the app.</summary>
internal sealed class OuroScreenTurns
{
    private readonly Queue<(JsonObject Event, JsonObject Drawn, JsonObject? Tree)> waiting = new();
    private bool answering;
    private TaskCompletionSource? idle;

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

    public event Action<OuroScreenEvent>? Processed;

    public Task WhenIdle => idle?.Task ?? Task.CompletedTask;

    /// <summary>
    /// A person did something to the tree on the screen now. The task ends when every event waiting has had its turn; an
    /// event that arrives while another is being answered waits, and the task for it ends at once.
    /// </summary>
    public Task Act(OuroScreenEvent e, JsonObject? treeOverride = null)
    {
        var drawn = treeOverride ?? Tree;
        if (drawn is null) return Task.CompletedTask;
        waiting.Enqueue((e.ToJson(), drawn, treeOverride));
        return Turns();
    }

    private async Task Turns()
    {
        if (answering) return;
        answering = true;
        var finished = idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            while (waiting.TryDequeue(out var next))
            {
                var current = next.Tree ?? Tree;
                IReadOnlyList<OuroTreeProblem> problems = Catalog is null || current is null ? new[] { new OuroTreeProblem("", "The screen shows no tree.") } : OuroScreenRules.EventProblems(Catalog, current, next.Event, next.Drawn);
                if (problems.Count > 0)
                {
                    // A refused event does nothing.
                    Refused++;
                    Refusal = problems[0];
                    Changed?.Invoke();
                    continue;
                }
                Counted++;
                Changed?.Invoke();
                var read = Read(next.Event);
                try
                {
                    if (Answer is { } answer) await answer(read);
                }
                finally
                {
                    Processed?.Invoke(read);
                }
            }
        }
        catch (Exception error)
        {
            finished.TrySetException(error);
            throw;
        }
        finally
        {
            answering = false;
            finished.TrySetResult();
            idle = null;
        }
    }

    private static OuroScreenEvent Read(JsonObject e) => new(
        e["id"]!.GetValue<string>(),
        e["event"]!.GetValue<string>(),
        e["value"]?.DeepClone() as JsonObject,
        e["origin"]?.GetValue<string>() switch { "pointer" => OuroPressOrigin.Pointer, "keyboard" => OuroPressOrigin.Keyboard, "assistive-technology" => OuroPressOrigin.AssistiveTechnology, _ => null });
}
