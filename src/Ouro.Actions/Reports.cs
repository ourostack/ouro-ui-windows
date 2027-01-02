// What somebody did, whether it worked and how long it took, in the shape every Ouro UI kit reports (ourostack/ouro-ui#7944): web's
// action-reports.ts in C#. The app plugs in the one function that receives the reports. Nothing here keeps or sends one itself.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ouro.Actions;

/// <summary>How a reported action ended.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OuroActionOutcome>))]
public enum OuroActionOutcome
{
    /// <summary>The app knows it worked.</summary>
    [JsonStringEnumMemberName("worked")] Worked,
    /// <summary>It didn't work, or it ran out of time.</summary>
    [JsonStringEnumMemberName("failed")] Failed,
    /// <summary>It started and was then stopped, by the person or the app.</summary>
    [JsonStringEnumMemberName("cancelled")] Cancelled,
}

/// <summary>One finished action. As JSON it is what every Ouro UI kit reports: <c>{ "action": "recipe-save", "outcome": "worked", "ms": 412 }</c>.</summary>
/// <param name="Action">The name your code gave it, such as <c>recipe-save</c>.</param>
/// <param name="Outcome">Whether it worked.</param>
/// <param name="Ms">Whole milliseconds from the call to the result.</param>
/// <param name="Experiment">What the app is trying, when it has more than one version. It comes with <paramref name="Version"/>, or not at all.</param>
/// <param name="Version">The version the person saw.</param>
public sealed record OuroActionReport(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("outcome")] OuroActionOutcome Outcome,
    [property: JsonPropertyName("ms")] long Ms,
    [property: JsonPropertyName("experiment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Experiment = null,
    [property: JsonPropertyName("version"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Version = null);

/// <summary>The version a person saw, when the app is trying more than one. Your app picks it.</summary>
public sealed record OuroActionTry(string Experiment, string Version);

/// <summary>
/// Reports what somebody did, whether it worked and how long it took, to the function your app plugs in.
/// </summary>
/// <remarks>
/// A name is lower-case words joined by <c>-</c> or <c>_</c>, starting with a letter, up to 40 characters, with no three digits together.
/// Anything else is reported as <c>other</c>, and an attached debugger's output says so. An action's name has to be a constant: the
/// package makes a variable there a build error (CA1857), because it could hold what a person typed.
/// </remarks>
public static partial class OuroReports
{
    private static readonly ConcurrentDictionary<object, Func<OuroActionReport, Task?>> Sinks = new();

    /// <summary>What times an action. Tests hold it still, to check a time to the millisecond.</summary>
    internal static TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>
    /// Plugs in the function that receives your app's reports, and returns one that unplugs it. Until you call it, no report goes anywhere.
    /// </summary>
    /// <remarks>
    /// Call it once where the app starts, after any consent you need. Your function runs on the thread the action ended on, which may not be
    /// the window's, and the action waits for it to return. An error it throws loses that report and changes nothing else.
    /// </remarks>
    public static Action OnActionReport(Action<OuroActionReport> receive)
    {
        ArgumentNullException.ThrowIfNull(receive);
        return PlugIn(report => { receive(report); return null; });
    }

    /// <summary>The same, for a function that sends each report with <c>await</c>. The action doesn't wait for it to finish.</summary>
    public static Action OnActionReport(Func<OuroActionReport, Task> receive)
    {
        ArgumentNullException.ThrowIfNull(receive);
        return PlugIn(receive);
    }

    /// <summary>Runs an action and reports it. You get your function's own result, or its own error.</summary>
    /// <remarks>
    /// <para>It worked when your function finishes. It failed when that throws, or answers <c>false</c>, a refused
    /// <see cref="HttpResponseMessage"/> or an <see cref="OuroOutcome"/> that failed, was refused or didn't fit. One that was cancelled, or that
    /// the person declined, is cancelled. When your answer says no another way, pass <paramref name="worked"/>.</para>
    /// <para>An <see cref="OperationCanceledException"/> is cancelled, and a <see cref="TimeoutException"/> or an
    /// <see cref="HttpClient"/>'s own timeout is failed. A token that cancels itself after a while looks like a person's stop, so when your
    /// function uses one, pass <paramref name="cancellation"/>: the token that only the person or the app cancels. Then nothing else is cancelled.</para>
    /// <para>Call it once the action really starts, after any check that turns a second press away.</para>
    /// </remarks>
    /// <param name="name">A constant, such as <c>"recipe-save"</c>.</param>
    /// <param name="run">The action.</param>
    /// <param name="worked">Whether the answer means it worked, when the rule above can't tell.</param>
    /// <param name="saw">The version the person saw, when the app is trying more than one.</param>
    /// <param name="cancellation">The token that stops the action, when a timeout could stop it too.</param>
    // The priority keeps work that returns a task from ever being read as an answer that is already there.
    [OverloadResolutionPriority(1)]
    public static Task<T> ReportAction<T>([ConstantExpected] string name, Func<Task<T>> run, Func<T, bool>? worked = null, OuroActionTry? saw = null, CancellationToken? cancellation = null)
    {
        var finish = StartActionReport(name, saw);
        var work = Started(run, finish, cancellation);
        // The task you get takes its ending from the work's own, so it holds every error of a Task.WhenAll.
        return Ended(work, error =>
        {
            if (error is null) Answered(finish, work.Result, worked, cancellation);
            else finish(Ending(error, cancellation));
        }).ContinueWith(_ => work, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
    }

    /// <inheritdoc cref="ReportAction{T}(string, Func{Task{T}}, Func{T, bool}?, OuroActionTry?, CancellationToken?)"/>
    [OverloadResolutionPriority(1)]
    public static Task ReportAction([ConstantExpected] string name, Func<Task> run, OuroActionTry? saw = null, CancellationToken? cancellation = null)
    {
        var finish = StartActionReport(name, saw);
        var work = Started(run, finish, cancellation);
        return Ended(work, error => finish(error is null ? OuroActionOutcome.Worked : Ending(error, cancellation)))
            .ContinueWith(_ => work, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).Unwrap();
    }

    /// <summary>The same, for work that is done when your function returns.</summary>
    /// <remarks>
    /// An answer that is still on its way, such as a <see cref="ValueTask"/> or a Windows <c>IAsyncOperation</c>, isn't reported, because nobody
    /// knows yet whether it worked. Wait for it inside: <c>async () => await file.DeleteAsync()</c>.
    /// </remarks>
    /// <inheritdoc cref="ReportAction{T}(string, Func{Task{T}}, Func{T, bool}?, OuroActionTry?, CancellationToken?)"/>
    public static T ReportAction<T>([ConstantExpected] string name, Func<T> run, Func<T, bool>? worked = null, OuroActionTry? saw = null)
    {
        var finish = StartActionReport(name, saw);
        var answer = Started(run, finish, null);
        Answered(finish, answer, worked, null);
        return answer;
    }

    /// <inheritdoc cref="ReportAction{T}(string, Func{T}, Func{T, bool}?, OuroActionTry?)"/>
    public static void ReportAction([ConstantExpected] string name, Action run, OuroActionTry? saw = null)
    {
        var finish = StartActionReport(name, saw);
        Started<object?>(() => { run(); return null; }, finish, null);
        finish(OuroActionOutcome.Worked);
    }

    /// <summary>
    /// Starts timing an action whose result arrives somewhere else in your code, and returns the function that finishes it. Only the first
    /// finish counts, and an action that never finishes isn't reported.
    /// </summary>
    /// <remarks>Call it first in the press's own handler, before any <c>await</c>, so the time runs from the press.</remarks>
    /// <param name="name">A constant, such as <c>"recipe-save"</c>.</param>
    /// <param name="saw">The version the person saw, when the app is trying more than one.</param>
    public static Action<OuroActionOutcome> StartActionReport([ConstantExpected] string name, OuroActionTry? saw = null)
    {
        var clock = Clock;
        var from = clock.GetTimestamp();
        var action = Checked(name, "action");
        var experiment = saw is null ? null : Checked(saw.Experiment, "experiment");
        var version = saw is null ? null : Checked(saw.Version, "version");
        var finished = 0;
        return outcome =>
        {
            if (Interlocked.Exchange(ref finished, 1) == 1) return;
            Send(new OuroActionReport(action, outcome, (long)Math.Round(clock.GetElapsedTime(from).TotalMilliseconds), experiment, version));
        };
    }

    private static T Started<T>(Func<T> run, Action<OuroActionOutcome> finish, CancellationToken? cancellation)
    {
        try
        {
            return run();
        }
        catch (Exception e)
        {
            finish(Ending(e, cancellation));
            throw;
        }
    }

    private static async Task Ended(Task work, Action<Exception?> ended)
    {
        Exception? error = null;
        try
        {
            await work.ConfigureAwait(false);
        }
        catch (Exception e)
        {
            error = e;
        }
        ended(error);
    }

    private static void Answered<T>(Action<OuroActionOutcome> finish, T answer, Func<T, bool>? worked, CancellationToken? cancellation)
    {
        if (StillOnItsWay(typeof(T)) || (answer is not null && StillOnItsWay(answer.GetType())))
            Tell("ReportAction: the action's answer is still on its way, so nothing is reported. Fix: wait for it inside, as in ReportAction(\"recipe-save\", async () => await Save()).");
        else
            finish(Reading(answer, worked, cancellation));
    }

    private static OuroActionOutcome Ending(Exception error, CancellationToken? cancellation) =>
        // HttpClient says it ran out of time with a cancellation that holds a TimeoutException.
        error is OperationCanceledException and not { InnerException: TimeoutException } && cancellation is not { IsCancellationRequested: false }
            ? OuroActionOutcome.Cancelled
            : OuroActionOutcome.Failed;

    private static OuroActionOutcome Reading<T>(T answer, Func<T, bool>? worked, CancellationToken? cancellation)
    {
        var says = answer switch
        {
            false or HttpResponseMessage { IsSuccessStatusCode: false } => OuroActionOutcome.Failed,
            OuroOutcome { State: OuroOutcomeState.Declined } => OuroActionOutcome.Cancelled,
            OuroOutcome { State: OuroOutcomeState.Cancelled } when cancellation is not { IsCancellationRequested: false } => OuroActionOutcome.Cancelled,
            OuroOutcome { State: not OuroOutcomeState.Done } => OuroActionOutcome.Failed,
            _ => OuroActionOutcome.Worked,
        };
        if (worked is null) return says;
        try
        {
            if (worked(answer)) return OuroActionOutcome.Worked;
        }
        catch (Exception)
        {
            Tell("ReportAction: your worked function failed, so the action is reported as failed. Fix: make it answer for every result, as in worked: answer => answer?.Saved == true.");
        }
        return says == OuroActionOutcome.Cancelled ? says : OuroActionOutcome.Failed;
    }

    // WinRT's operations are known by name, because this package is plain .NET and can't see their type. An object from WinRT may not list
    // its interfaces, so the declared type is asked too.
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A trimmed GetAwaiter or interface is one the app never awaits.")]
    private static bool StillOnItsWay(Type type) =>
        typeof(Task).IsAssignableFrom(type) || type.GetMethod("GetAwaiter", Type.EmptyTypes) is not null || type.GetInterfaces().Append(type).Any(i => i.FullName == "Windows.Foundation.IAsyncInfo");

    private static Action PlugIn(Func<OuroActionReport, Task?> receive)
    {
        var key = new object();
        Sinks[key] = receive;
        return () => Sinks.TryRemove(key, out _);
    }

    private static void Send(OuroActionReport report)
    {
        foreach (var (_, receive) in Sinks) _ = Receive(receive, report);

        static async Task Receive(Func<OuroActionReport, Task?> receive, OuroActionReport report)
        {
            try
            {
                if (receive(report) is { } sending) await sending.ConfigureAwait(false);
            }
            catch (Exception)
            {
                Tell("OnActionReport: your function failed, so this report is lost. The action itself is unaffected. Fix: catch your own errors in it.");
            }
        }
    }

    // Three digits together are more likely an id, or a number a person typed.
    [GeneratedRegex(@"^(?=.{1,40}\z)(?!.*[0-9]{3})[a-z][a-z0-9]*(?:[-_][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    private static string Checked(string? value, string what)
    {
        if (value is not null && Name().IsMatch(value)) return value;
        Tell($"OuroReports: the {what} isn't a short code name (lower-case words joined by - or _, starting with a letter, up to 40 characters, no three digits together), so it is reported as \"other\". Fix: write one in your code, such as \"recipe-save\".");
        return "other";
    }

    // For the developer, in the debugger's output. It never repeats the name, which may be what a person typed.
    private static void Tell(string words) => Trace.WriteLine(words);
}
