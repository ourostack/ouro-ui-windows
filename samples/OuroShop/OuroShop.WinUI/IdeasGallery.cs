using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class IdeasGallery
{
    internal static Window Proof(string output)
    {
        var service = new IdeasService();
        var ideas = new OuroIdeas { AppName = "Ouro Shop" };
        var root = new Grid { Children = { ideas } };
        var window = new Window { Content = root };
        root.Loaded += async (_, _) =>
        {
            var results = new Dictionary<string, bool>();
            try
            {
                results["no-config-no-entry"] = ideas.Visibility == Visibility.Collapsed;
                await ideas.OpenAsync();
                await ideas.RunAgentActionAsync("read");
                results["no-config-no-request"] = service.Loads == 0 && ideas.AgentRead()["available"]!.GetValue<bool>() == false;
                ideas.Service = service;
                await ideas.ReloadAsync();
                results["configured-visible"] = ideas.Visibility == Visibility.Visible;
                results["page-has-own-and-others"] = ideas.AgentRead()["ideas"]!.AsArray().Count == 5;
                results["agent-sees-privacy-before-send"] = ideas.AgentRead()["beforeSend"]!.GetValue<string>() == "Everyone can see your idea, without your name.";
                var question = ideas.AgentRead("aisles")["ideas"]!.AsArray()[0]!;
                results["agent-question-has-meaning"] = question["state"]!.GetValue<string>() == "asked"
                    && question["drawing"]!.GetValue<string>() == "A shopping list grouped by aisle.";
                var otherActions = ideas.AgentRead("recipes")["ideas"]!.AsArray()[0]!["actions"]!.AsArray();
                results["agent-other-actions-name-the-idea"] = new[] { "I want this", "Report this" }.All(label =>
                    otherActions.Any(action => action!["name"]!.GetValue<string>() == label + ": Add ingredients from a recipe"));
                var spotted = service.Saw.Count;
                var spot = ideas.Spot("recipes");
                results["spot-says-what-is-new"] = spot is TextBlock { Text: "New: Recipe ingredients" };
                results["creating-spot-marks-nothing-seen"] = service.Saw.Count == spotted;
                if (spot is not null)
                {
                    root.Children.Add(spot);
                    await Task.Delay(300);
                    results["visible-spot-is-seen"] = service.Saw.Contains(("new-feature", "in"));
                    root.Children.Remove(spot);
                    results["leaving-spot-retires-its-line"] = ideas.Spot("recipes") is null;
                }
                service.LoseNextSend = true;
                var failed = await ideas.RunAgentActionAsync("send", words: "Keep my recipes together");
                results["lost-reply-is-not-success"] = failed == OuroIdeasRules.Words["didNotSend"];
                var retried = await ideas.RunAgentActionAsync("send", words: "Keep my recipes together");
                results["same-agent-send-is-one-idea"] = retried == OuroIdeasRules.Words["sent"] && service.IdeasWithWords("Keep my recipes together") == 1;
                var sends = service.Sends;
                await ideas.RunAgentActionAsync("send", words: "Keep my recipes together");
                results["observed-agent-send-is-no-op"] = service.Sends == sends;
                await ideas.RunAgentActionAsync("answer", "aisles");
                results["question-answers-once"] = service.State("aisles") == "yes";
                await ideas.RunAgentActionAsync("answer", "aisles");
                results["stale-question-is-not-answered"] = service.Answers == 1;
                service.LoseNextSend = true;
                await ideas.RunAgentActionAsync("send", words: "An idea awaiting its reply");
                var retiredBefore = service.TakenDown.Count;
                var consequence = await ideas.RunAgentActionAsync("take-back");
                results["take-back-waits-for-confirmation"] = service.IdeasWithWords("Keep my recipes together") == 1;
                var choices = ideas.AgentRead()["actions"]!.AsArray().Select(action => action!.GetValue<string>()).ToArray();
                results["agent-confirmation-explains-the-consequence"] = consequence.Contains("everything you've sent")
                    && consequence.Contains("everything you said you want") && choices.Contains("take-back-confirm") && choices.Contains("keep");
                await ideas.RunAgentActionAsync("take-back-confirm");
                results["take-back-removes-own-and-wants"] = service.OwnCount == 0 && !service.HasWants;
                results["take-back-retires-ambiguous-sends"] = service.TakenDown.Count > retiredBefore;
                ideas.Service = null;
                results["removing-service-removes-entry"] = ideas.Visibility == Visibility.Collapsed;
            }
            catch (Exception error) { results["completed-without-exception"] = false; Console.Error.WriteLine(error); }
            File.WriteAllText(output, System.Text.Json.JsonSerializer.Serialize(results));
            Environment.Exit(results.Values.All(x => x) ? 0 : 1);
        };
        return window;
    }

    internal static FrameworkElement Page(Brush background, string mode)
    {
        var service = new IdeasService { Open = mode != "ideas-shut" };
        var ideas = new OuroIdeas
        {
            AppName = "Ouro Shop",
            ReadBy = new[] { "Example" },
            Service = mode == "ideas-off" ? null : service,
        };
        var scroll = new ScrollViewer
        {
            Content = new StackPanel
            {
                Padding = new Thickness(24),
                Spacing = 16,
                MaxWidth = 720,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Children = { ideas },
            },
        };
        AutomationProperties.SetAutomationId(scroll, "ideas.scroll");
        return new Grid { Background = background, Children = { scroll } };
    }

    internal sealed class IdeasService : IOuroIdeasService
    {
        private readonly JsonArray yours =
        [
            new JsonObject
            {
                ["id"] = "aisles", ["words"] = "Group my groceries by aisle", ["state"] = "asked", ["unseen"] = true,
                ["line"] = "Put vegetables, chilled food and pantry items together.",
                ["drawing"] = new JsonObject { ["screen"] = "aisles", ["says"] = "A shopping list grouped by aisle." },
            },
            new JsonObject { ["id"] = "sizes", ["words"] = "Remember the pack sizes I buy", ["state"] = "sent" },
        ];
        private readonly JsonArray others =
        [
            new JsonObject { ["id"] = "shared", ["words"] = "Share a list with my household", ["place"] = "building", ["wanted"] = true, ["count"] = 1200 },
            new JsonObject { ["id"] = "recipes", ["words"] = "Add ingredients from a recipe", ["place"] = "idea" },
            new JsonObject { ["id"] = "sorted", ["words"] = "Keep the most-used items first", ["place"] = "in", ["update"] = true },
        ];
        private readonly HashSet<string> retired = [];
        internal bool Open { get; set; } = true;
        internal int Loads, Sends, Answers;
        internal List<(string, string)> Saw { get; } = [];
        internal List<string> TakenDown { get; } = [];
        internal bool LoseNextSend;
        internal int OwnCount => yours.Count;
        internal bool HasWants => others.Any(x => x!["wanted"]?.GetValue<bool>() == true);
        internal int IdeasWithWords(string words) => yours.Count(x => x!["words"]!.GetValue<string>() == words);
        internal string? State(string id) => Find(yours, id)?["state"]?.GetValue<string>();
        public Task<JsonNode?> LoadAsync()
        {
            Loads++;
            return Task.FromResult<JsonNode?>(new JsonObject
            {
                ["open"] = Open, ["yours"] = yours.DeepClone(), ["others"] = others.DeepClone(), ["readBy"] = new JsonArray(),
                ["new"] = new JsonObject { ["id"] = "new-feature", ["spot"] = "recipes", ["name"] = "Recipe ingredients" },
            });
        }
        public Task SendAsync(OuroIdeaSubmission idea)
        {
            Sends++;
            if (retired.Contains(idea.Id)) throw new OuroIdeasRefusal("That idea was taken down.");
            if (!yours.Any(x => x!["id"]!.GetValue<string>() == idea.Id))
                yours.Add(new JsonObject { ["id"] = idea.Id, ["words"] = idea.Words, ["state"] = "sent" });
            if (LoseNextSend) { LoseNextSend = false; throw new IOException("The sample lost this reply."); }
            return Task.CompletedTask;
        }
        public Task ChangeAsync(string id, string words)
        {
            var idea = Find(yours, id);
            if (idea is null) { retired.Add(id); throw new OuroIdeasRefusal("That idea isn't here."); }
            if (idea["state"]!.GetValue<string>() is not ("sent" or "asked"))
                throw new OuroIdeasRefusal("Those words can't change now.");
            idea["words"] = words;
            return Task.CompletedTask;
        }
        public Task TakeDownAsync(string id)
        {
            TakenDown.Add(id);
            retired.Add(id);
            if (Find(yours, id) is { } idea) yours.Remove(idea);
            return Task.CompletedTask;
        }
        public Task AnswerAsync(string id)
        {
            var idea = Find(yours, id);
            if (idea?["state"]?.GetValue<string>() != "asked") throw new OuroIdeasRefusal("That question is no longer waiting.");
            Answers++;
            idea["state"] = "yes";
            return Task.CompletedTask;
        }
        public Task TakeBackAsync()
        {
            foreach (var idea in yours) retired.Add(idea!["id"]!.GetValue<string>());
            yours.Clear();
            foreach (var idea in others) idea!["wanted"] = false;
            return Task.CompletedTask;
        }
        public Task WantAsync(string id)
        {
            if (Find(others, id) is { } idea) idea["wanted"] = true;
            return Task.CompletedTask;
        }
        public Task ReportAsync(string id) => Task.CompletedTask;
        public Task SawAsync(string id, string given)
        {
            Saw.Add((id, given));
            if ((Find(yours, id) ?? Find(others, id)) is { } idea) idea["unseen"] = false;
            return Task.CompletedTask;
        }
        private static JsonNode? Find(JsonArray list, string id) => list.FirstOrDefault(x => x!["id"]!.GetValue<string>() == id);
    }
}
