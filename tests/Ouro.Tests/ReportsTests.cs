using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Xunit;

namespace Windows.Foundation
{
    // Stands for WinRT's own, which only a Windows build has.
    public interface IAsyncInfo;
}

namespace Ouro.Tests
{
    public sealed class ReportsTests : IDisposable
    {
        private readonly List<Action> stops = [];

        public void Dispose() => stops.ForEach(stop => stop());

        private List<OuroActionReport> PlugIn()
        {
            var reports = new List<OuroActionReport>();
            stops.Add(OuroReports.OnActionReport(reports.Add));
            return reports;
        }

        /// <summary>Hears every connection, name lookup and web request this process starts.</summary>
        private sealed class Network : EventListener
        {
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Heard = new();

            protected override void OnEventSourceCreated(EventSource source)
            {
                if (source.Name is "System.Net.Http" or "System.Net.Sockets" or "System.Net.NameResolution") EnableEvents(source, EventLevel.LogAlways);
            }

            protected override void OnEventWritten(EventWrittenEventArgs e)
            {
                if (e.EventName != "EventCounters") Heard.Enqueue($"{e.EventSource.Name} {e.EventName}");
            }
        }

        [Fact]
        public async Task Nothing_leaves_an_app_that_plugged_nothing_in()
        {
            using var network = new Network();
            OuroReports.ReportAction("recipe-save", () => 1);
            await OuroReports.ReportAction("recipe-save", () => Task.FromResult(1));
            OuroReports.StartActionReport("recipe-save")(OuroActionOutcome.Failed);
            Assert.Empty(network.Heard);

            // A function plugged in later gets nothing from before.
            Assert.Empty(PlugIn());

            // The listener does hear a connection, so the silence above means something.
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            using var client = new TcpClient();
            await client.ConnectAsync((IPEndPoint)server.LocalEndpoint);
            Assert.NotEmpty(network.Heard);
        }

        [Fact]
        public async Task A_report_is_the_shape_every_kit_sends_and_nothing_else()
        {
            var reports = PlugIn();
            await OuroReports.ReportAction("recipe-save", () => Task.Delay(60));
            OuroReports.ReportAction("recipe-save", () => { }, saw: new("save-words", "short"));
            var ms = reports[0].Ms;
            Assert.InRange(ms, 50, 30_000);
            Assert.Equal($$"""{"action":"recipe-save","outcome":"worked","ms":{{ms}}}""", JsonSerializer.Serialize(reports[0]));
            Assert.Equal("""{"action":"recipe-save","outcome":"worked","ms":0,"experiment":"save-words","version":"short"}""", JsonSerializer.Serialize(reports[1] with { Ms = 0 }));
            Assert.Equal(reports[1], JsonSerializer.Deserialize<OuroActionReport>(JsonSerializer.Serialize(reports[1])));
        }

        private static OuroOutcome Outcome(OuroOutcomeState state) => new(state, new JsonObject());

        public static TheoryData<string, Func<Task<object?>>, string> Endings => new()
        {
            { "it answers", () => Task.FromResult<object?>("saved"), "worked" },
            { "it answers null", () => Task.FromResult<object?>(null), "worked" },
            { "it says no", () => Task.FromResult<object?>(false), "failed" },
            { "a server accepts", () => Task.FromResult<object?>(new HttpResponseMessage(HttpStatusCode.OK)), "worked" },
            { "a server refuses", () => Task.FromResult<object?>(new HttpResponseMessage(HttpStatusCode.InternalServerError)), "failed" },
            { "an Ouro Action is done", () => Task.FromResult<object?>(Outcome(OuroOutcomeState.Done)), "worked" },
            { "an Ouro Action fails", () => Task.FromResult<object?>(Outcome(OuroOutcomeState.Failed)), "failed" },
            { "an Ouro Action is refused", () => Task.FromResult<object?>(Outcome(OuroOutcomeState.Refused)), "failed" },
            { "an Ouro Action gets input that doesn't fit", () => Task.FromResult<object?>(Outcome(OuroOutcomeState.Invalid)), "failed" },
            { "an Ouro Action is cancelled", () => Task.FromResult<object?>(Outcome(OuroOutcomeState.Cancelled)), "cancelled" },
            { "the person says no to an Ouro Action", () => Task.FromResult<object?>(Outcome(OuroOutcomeState.Declined)), "cancelled" },
            { "its task fails", () => Task.FromException<object?>(new InvalidOperationException("no")), "failed" },
            { "it throws before its task", () => throw new InvalidOperationException("no"), "failed" },
            { "its task is cancelled", () => Task.FromCanceled<object?>(new CancellationToken(true)), "cancelled" },
            { "it runs out of time", async () => { await new TaskCompletionSource().Task.WaitAsync(TimeSpan.FromMilliseconds(1)); return null; }, "failed" },
        };

        [Theory, MemberData(nameof(Endings), DisableDiscoveryEnumeration = true)]
        public async Task It_says_how_an_action_ended(string what, Func<Task<object?>> run, string outcome)
        {
            var reports = PlugIn();
            await Record.ExceptionAsync(() => OuroReports.ReportAction("recipe-save", run));
            Assert.True(reports.Count == 1, what);
            Assert.Equal((what, outcome), (what, reports[0].Outcome.ToString().ToLowerInvariant()));
        }

        private sealed class NeverAnswers : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
            {
                await Task.Delay(Timeout.Infinite, cancellation);
                return new HttpResponseMessage();
            }
        }

        [Fact]
        public async Task An_http_client_that_runs_out_of_time_failed_and_one_the_person_stops_is_cancelled()
        {
            var reports = PlugIn();
            using var impatient = new HttpClient(new NeverAnswers()) { Timeout = TimeSpan.FromMilliseconds(50) };
            await Assert.ThrowsAsync<TaskCanceledException>(() => OuroReports.ReportAction("recipe-save", () => impatient.GetAsync("https://example.invalid/")));

            using var stop = new CancellationTokenSource();
            using var client = new HttpClient(new NeverAnswers());
            var saving = OuroReports.ReportAction("recipe-save", () => client.GetAsync("https://example.invalid/", stop.Token));
            stop.Cancel();
            await Assert.ThrowsAsync<TaskCanceledException>(() => saving);
            Assert.Equal([OuroActionOutcome.Failed, OuroActionOutcome.Cancelled], reports.Select(r => r.Outcome));
        }

        [Fact]
        public async Task A_token_that_cancels_itself_after_a_while_is_a_timeout_when_the_persons_own_is_named()
        {
            var reports = PlugIn();
            using var person = new CancellationTokenSource();
            async Task Save()
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(person.Token);
                limit.CancelAfter(1);
                await Task.Delay(Timeout.Infinite, limit.Token);
            }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OuroReports.ReportAction("recipe-save", Save, cancellation: person.Token));
            person.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OuroReports.ReportAction("recipe-save", Save, cancellation: person.Token));
            Assert.Equal([OuroActionOutcome.Failed, OuroActionOutcome.Cancelled], reports.Select(r => r.Outcome));
        }

        [Fact]
        public async Task An_Ouro_Action_that_runs_out_of_time_failed_when_the_persons_own_token_is_named()
        {
            var reports = PlugIn();
            var runtime = new OuroActionRuntime(OuroShop.Actions.OuroActions.Catalog, async (_, _, stop) => { await Task.Delay(Timeout.Infinite, stop); return []; });
            var call = new OuroCall("add_shopping_list_item", new() { ["name"] = "oat milk", ["quantity"] = 1 }, OuroDoor.Person);
            using var person = new CancellationTokenSource();
            using var limit = new CancellationTokenSource(1);
            var outcome = await OuroReports.ReportAction("add-item", () => runtime.InvokeAsync(call, limit.Token), cancellation: person.Token);
            Assert.Equal(OuroOutcomeState.Cancelled, outcome.State);
            person.Cancel();
            await OuroReports.ReportAction("add-item", () => runtime.InvokeAsync(call, person.Token), cancellation: person.Token);
            Assert.Equal([OuroActionOutcome.Failed, OuroActionOutcome.Cancelled], reports.Select(r => r.Outcome));
        }

        [Fact]
        public async Task The_app_can_say_whether_an_answer_worked()
        {
            var reports = PlugIn();
            await OuroReports.ReportAction("recipe-save", () => Task.FromResult("taken"), worked: answer => answer == "saved");
            await OuroReports.ReportAction("recipe-save", () => Task.FromResult(false), worked: _ => true);
            OuroReports.ReportAction("recipe-save", () => 0, worked: rows => rows > 0);
            // A mistake in the app's own rule isn't a success, and breaks nothing.
            Assert.Equal("saved", OuroReports.ReportAction("recipe-save", () => "saved", worked: _ => throw new InvalidOperationException("bug")));
            Assert.Equal([OuroActionOutcome.Failed, OuroActionOutcome.Worked, OuroActionOutcome.Failed, OuroActionOutcome.Failed], reports.Select(r => r.Outcome));
        }

        [Fact]
        public async Task Wrapping_an_action_changes_neither_its_answer_nor_its_error()
        {
            PlugIn();
            var error = new InvalidOperationException("no");
            void Fail() => throw error;
            async Task FailLater() { await Task.Yield(); throw error; }
            Assert.Equal("saved", OuroReports.ReportAction("recipe-save", () => "saved"));
            Assert.Equal("saved", await OuroReports.ReportAction("recipe-save", async () => { await Task.Yield(); return "saved"; }));
            Assert.Same(error, Assert.Throws<InvalidOperationException>(() => OuroReports.ReportAction("recipe-save", Fail)));
            Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => OuroReports.ReportAction("recipe-save", FailLater)));

            var both = OuroReports.ReportAction("recipe-save", () => Task.WhenAll(FailLater(), FailLater()));
            await Record.ExceptionAsync(() => both);
            Assert.Equal(2, both.Exception!.InnerExceptions.Count);
            var bothAnswers = OuroReports.ReportAction("recipe-save", () => Task.WhenAll(Task.FromException<int>(error), Task.FromException<int>(error)));
            await Record.ExceptionAsync(() => bothAnswers);
            Assert.Equal(2, bothAnswers.Exception!.InnerExceptions.Count);

            var stopped = new CancellationToken(true);
            var cancelled = OuroReports.ReportAction("recipe-save", () => Task.FromCanceled(stopped));
            Assert.Equal(stopped, (await Assert.ThrowsAsync<TaskCanceledException>(() => cancelled)).CancellationToken);
            Assert.True(cancelled.IsCanceled);
        }

        private sealed class WindowsOperation : Windows.Foundation.IAsyncInfo;

        [Fact]
        public async Task An_answer_still_on_its_way_never_counts_as_worked()
        {
            var reports = PlugIn();
            var later = new TaskCompletionSource();
            _ = OuroReports.ReportAction("recipe-save", () => new ValueTask(later.Task)).AsTask();
            OuroReports.ReportAction("recipe-save", () => new WindowsOperation());
            OuroReports.ReportAction("recipe-save", () => (Windows.Foundation.IAsyncInfo?)null);
            _ = OuroReports.ReportAction("recipe-save", () => later.Task);
            // A forgotten await: the answer is itself work that hasn't ended.
            await OuroReports.ReportAction("recipe-save", () => Task.FromResult(later.Task));
            OuroReports.StartActionReport("recipe-save");
            Assert.Empty(reports);
        }

        [Fact]
        public void Only_the_first_finish_counts()
        {
            var reports = PlugIn();
            var finish = OuroReports.StartActionReport("recipe-save", new("save-words", "long"));
            finish(OuroActionOutcome.Cancelled);
            finish(OuroActionOutcome.Worked);
            Assert.Equal(new OuroActionReport("recipe-save", OuroActionOutcome.Cancelled, 0, "save-words", "long"), Assert.Single(reports) with { Ms = 0 });
        }

#pragma warning disable CA1857 // These hand over names a build refuses, to see what an app that turned that off would send.
        [Theory]
        [InlineData("Grandma's soup"), InlineData("ari@example.com"), InlineData("555-0100"), InlineData("recipe-1234"), InlineData("https://example.com/r")]
        [InlineData("soupe-à-l-oignon"), InlineData("recipe-٣"), InlineData("recipe-save\n"), InlineData("save-"), InlineData("save--it"), InlineData(""), InlineData(null)]
        [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        public void Text_that_looks_typed_is_reported_as_other(string? typed)
        {
            var reports = PlugIn();
            using var said = new StringWriter();
            using var listener = new TextWriterTraceListener(said);
            Trace.Listeners.Add(listener);
            try
            {
                OuroReports.StartActionReport(typed!, new(typed!, typed!))(OuroActionOutcome.Worked);
            }
            finally
            {
                Trace.Listeners.Remove(listener);
            }
            Assert.Equal(new OuroActionReport("other", OuroActionOutcome.Worked, 0, "other", "other"), Assert.Single(reports) with { Ms = 0 });
            Assert.Contains("the experiment isn't a short code name", said.ToString());
            if (typed is { Length: > 5 }) Assert.DoesNotContain(typed, said.ToString());
        }

        [Theory]
        [InlineData("add_recipe"), InlineData("step-2"), InlineData("top-10"), InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
        public void An_Ouro_Actions_id_and_a_name_with_a_small_number_stay_as_they_are(string name)
        {
            var reports = PlugIn();
            OuroReports.ReportAction(name, () => { });
            Assert.Equal(name, Assert.Single(reports).Action);
        }
#pragma warning restore CA1857

        [Fact]
        public async Task A_plugged_in_function_that_fails_breaks_neither_the_action_nor_the_others()
        {
            stops.Add(OuroReports.OnActionReport((OuroActionReport _) => throw new InvalidOperationException("down")));
            stops.Add(OuroReports.OnActionReport((Action<OuroActionReport>)(_ => throw new InvalidOperationException("down"))));
            stops.Add(OuroReports.OnActionReport(async _ => { await Task.Yield(); throw new InvalidOperationException("down"); }));
            var reports = PlugIn();
            Assert.Equal("saved", await OuroReports.ReportAction("recipe-save", () => Task.FromResult("saved")));
            Assert.Equal(OuroActionOutcome.Worked, Assert.Single(reports).Outcome);
        }

        [Fact]
        public void Unplugging_stops_reports_at_once_even_for_an_action_under_way()
        {
            var reports = new List<OuroActionReport>();
            var stop = OuroReports.OnActionReport(reports.Add);
            var others = PlugIn();
            var finish = OuroReports.StartActionReport("recipe-save");
            stop();
            finish(OuroActionOutcome.Worked);
            Assert.Empty(reports);
            Assert.Single(others);
        }
    }
}
