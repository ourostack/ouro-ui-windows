using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using Windows.System;

namespace Ouro.UI.Windows;

/// <summary>
/// An optional, app-owned idea board. All service calls, pictures and navigation belong to the app.
/// With no Service it has no visible or accessible entry and makes no requests.
/// </summary>
public sealed partial class OuroIdeas : UserControl
{
    private readonly StackPanel root = new() { Spacing = 16 };
    private readonly OuroItem entry = new() { Title = "Got an idea?" };
    private readonly StackPanel board = new() { Spacing = 16 };
    private readonly OuroTextField paper = new() { Label = "Your idea", IsMultiline = true };
    private readonly TextBlock notice = Text("");
    private readonly TextBlock disclosure = Text("");
    private readonly TextBlock pictureLine = Text("");
    private readonly StackPanel paperArea = new() { Spacing = 12 };
    private readonly StackPanel sections = new() { Spacing = 16 };
    private readonly StackPanel detail = new() { Spacing = 12 };
    private readonly StackPanel confirmation = new() { Spacing = 8 };
    private readonly OuroButton send = new() { Label = "Send", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly OuroButton back = new() { Label = "Not now", Variant = OuroVariant.Plain };
    private readonly HashSet<string> seen = [];
    private readonly HashSet<string> failedSeen = [];
    private readonly Dictionary<string, OuroIdeasDraft> agentSends = [];
    private readonly Dictionary<string, string> agentChanges = [];
    private IOuroIdeasService? service;
    private OuroIdeasDraft draft = new(), waiting = new();
    private OuroIdeasPage? page;
    private string? opened;
    private bool showing, busy, refreshing, paperFocused, selectingPicture;
    private int generation;

    public OuroIdeas()
    {
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(this, "Got an idea?");
        AutomationProperties.SetAutomationId(this, "ideas");
        AutomationProperties.SetAutomationId(entry, "ideas.entry");
        AutomationProperties.SetAutomationId(paper, "ideas.paper");
        AutomationProperties.SetAutomationId(send, "ideas.send");
        AutomationProperties.SetAutomationId(notice, "ideas.notice");
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        notice.Visibility = Visibility.Collapsed;
        notice.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
        {
            notice.Visibility = notice.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (notice.IsLoaded && notice.Text.Length > 0)
                FrameworkElementAutomationPeer.CreatePeerForElement(notice)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        });
        entry.Click += async (_, _) => await OpenAsync();
        back.Click += (_, _) => Close();
        paper.TextChanged += (_, words) =>
        {
            if (refreshing) return;
            draft.Words = words;
            RefreshPaper();
            FillSections();
        };
        paper.GotFocus += (_, _) => paperFocused = true;
        paper.LostFocus += (_, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                paperFocused = OuroFocus.Within(paperArea);
                RefreshPaper();
            });
        };
        send.Click += async (_, _) => await SendAsync();
        var pictures = Button("Add a picture", async () => await PickPictureAsync(), "ideas.picture");
        var remove = Button("Take the picture off", () =>
        {
            draft.Picture = null;
            RefreshPaper();
            return Task.CompletedTask;
        }, "ideas.remove-picture");
        pictureLine.Tag = (pictures, remove);
        paperArea.Children.Add(paper);
        paperArea.Children.Add(pictures);
        paperArea.Children.Add(remove);
        paperArea.Children.Add(pictureLine);
        paperArea.Children.Add(disclosure);
        paperArea.Children.Add(send);
        board.Children.Add(back);
        board.Children.Add(new OuroPageHeader { Title = "Got an idea?" });
        board.Children.Add(notice);
        board.Children.Add(paperArea);
        board.Children.Add(detail);
        board.Children.Add(sections);
        board.Children.Add(confirmation);
        root.Children.Add(entry);
        root.Children.Add(board);
        Content = root;
        KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape) return;
            if (confirmation.Children.Count > 0) { confirmation.Children.Clear(); FocusId("ideas.take-back"); }
            else if (opened is not null) { opened = null; Refresh(); FocusId("ideas.paper"); }
            else if (showing) Close();
            e.Handled = true;
        };
        Loaded += async (_, _) => { if (service is not null && page is null) await ReloadAsync(); };
        OuroUI.Follow(this, Paint);
        Refresh();
    }

    public string AppName { get; set; } = "";
    public bool EveryoneCanSee { get; set; } = true;
    public IReadOnlyList<string> ReadBy { get; set; } = Array.Empty<string>();
    public string Device { get; set; } = "computer";
    public Func<Task<OuroIdeaPicture?>>? PickPicture { get; set; }
    public Func<string, Task<ReadOnlyMemory<byte>?>>? Drawing { get; set; }
    public Func<string, Task>? Navigate { get; set; }

    public IOuroIdeasService? Service
    {
        get => service;
        set
        {
            if (ReferenceEquals(service, value)) return;
            generation++;
            service = value;
            page = null;
            draft = new();
            waiting = new();
            seen.Clear();
            failedSeen.Clear();
            agentSends.Clear();
            agentChanges.Clear();
            confirmation.Children.Clear();
            opened = null;
            showing = busy = selectingPicture = false;
            notice.Text = "";
            Refresh();
            if (IsLoaded && service is not null) _ = ReloadAsync();
        }
    }

    /// <summary>Loads only from the configured app service, retaining the last good page on a malformed reply.</summary>
    public async Task ReloadAsync()
    {
        if (service is not { } target || busy) return;
        var turn = generation;
        busy = true;
        foreach (var key in failedSeen) seen.Remove(key);
        failedSeen.Clear();
        RefreshPaper();
        try
        {
            var raw = await target.LoadAsync();
            if (turn != generation) return;
            var next = OuroIdeasRules.ReadPage(raw);
            page = next;
            draft.Observe(next.Yours.Select(x => (x.Id, x.Words ?? "")));
            waiting.Observe(next.Yours.Select(x => (x.Id, x.Words ?? "")));
            foreach (var paper in agentSends.Values) paper.Observe(next.Yours.Select(x => (x.Id, x.Words ?? "")));
            foreach (var (id, changed) in agentChanges.ToArray())
                if (next.Yours.Any(x => x.Id == id && x.Words == changed)) { ForgetAgentSend(id); agentChanges.Remove(id); }
            foreach (var words in agentSends.Where(x => x.Value.WasObserved && !next.Yours.Any(y => y.Id == x.Value.LastSubmissionId))
                .Select(x => x.Key).ToArray()) agentSends.Remove(words);
            notice.Text = "";
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (turn == generation) notice.Text = "This didn't load. Check your connection.";
        }
        finally
        {
            if (turn == generation) { busy = false; Refresh(); }
        }
    }

    public async Task OpenAsync()
    {
        if (service is null) return;
        showing = true;
        string? focusIdea = null;
        if (page is null) await ReloadAsync();
        if (draft.IsEditing || draft.HasContent) opened = null;
        else if (page is not null)
        {
            var news = OuroIdeasRules.NewsFor(page);
            opened = news?.Asked?.Id;
            focusIdea = news?.Arrived?.Id ?? page.Yours.FirstOrDefault(x => x.Unseen)?.Id
                ?? page.Others.FirstOrDefault(x => x.Wanted && x.Unseen)?.Id;
            var spot = news?.Arrived?.Id is { } id
                ? page.Yours.FirstOrDefault(x => x.Id == id)?.Spot ?? page.Others.FirstOrDefault(x => x.Id == id)?.Spot
                : null;
            var needsUpdate = news?.Arrived is OuroIdeaMine { Update: true } or OuroIdeaOther { Update: true };
            if (spot is not null && Navigate is not null && !needsUpdate)
            {
                await RunAsync(() => Navigate(spot));
                return;
            }
        }
        Refresh();
        FocusId(opened is not null ? "ideas.detail-back" : focusIdea is not null ? "ideas.open." + focusIdea : "ideas.paper");
        if (opened is not null) AnnounceQuestion();
    }

    public void Close()
    {
        showing = false;
        opened = null;
        confirmation.Children.Clear();
        RestorePaperIfEmpty();
        Refresh();
        entry.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The line at an app's actual destination. Put it at that spot; it stays until removed and is
    /// acknowledged only when it is on screen. Calling this method alone marks nothing seen.
    /// </summary>
    public FrameworkElement? Spot(string spot)
    {
        if (service is null || page is null) return null;
        var mine = page.Yours.FirstOrDefault(x => x.State == "in" && !x.Update && x.Spot == spot);
        var wanted = page.Others.FirstOrDefault(x => x.Place == "in" && !x.Update && x.Wanted && x.Spot == spot);
        var made = page.New?.Spot == spot ? page.New : null;
        if (mine is null && wanted is null && made is not null && seen.Contains(made.Id + "\nin")) return null;
        var id = mine?.Id ?? wanted?.Id ?? made?.Id;
        if (id is null) return null;
        var words = mine is not null ? mine.Answer ?? "It's in: " + mine.Words
            : wanted is not null ? "You wanted this too" : "New: " + made!.Name;
        var line = Text(words);
        OuroUI.Follow(line, () => line.Foreground = OuroUI.Brush(OuroUI.SurfacePaint(line).Text));
        TrackSeen(line, id, mine?.Given ?? "in", atSpot: true);
        return line;
    }

    /// <summary>A sanitized, app-local snapshot. An app may expose it through its existing agent door.</summary>
    public JsonObject AgentRead(string? id = null)
    {
        var result = new JsonObject { ["available"] = service is not null, ["busy"] = busy || draft.Busy };
        if (service is null) return result;
        result["open"] = page?.Open;
        result["beforeSend"] = OuroIdeasRules.BeforeSend(EveryoneCanSee, page?.ReadBy ?? ReadBy);
        result["problem"] = draft.Problem ?? (notice.Text.Length > 0 ? notice.Text : null);
        result["draft"] = draft.Words;
        result["actions"] = Strings(new[] { "read" }.Concat(page?.Open == true ? ["send"] : Array.Empty<string>())
            .Concat(page?.Yours.Count > 0 ? ["take-back"] : Array.Empty<string>())
            .Concat(confirmation.Children.Count > 0 ? ["take-back-confirm", "keep"] : Array.Empty<string>()));
        var ideas = new JsonArray();
        if (page is not null)
        {
            foreach (var idea in page.Yours.Where(x => id is null || x.Id == id))
                ideas.Add(new JsonObject { ["id"] = idea.Id, ["words"] = idea.Words, ["state"] = idea.State,
                    ["answer"] = OuroIdeasRules.ComeBack(idea), ["line"] = id is null ? null : idea.Line,
                    ["drawing"] = id is null ? null : idea.Drawing?.Says,
                    ["actions"] = AgentActions(new[] { "take-down" }.Concat(idea.CanChange ? ["change"] : Array.Empty<string>())
                        .Concat(idea.State == "asked" ? ["answer"] : Array.Empty<string>())
                        .Concat(idea.Spot is not null && Navigate is not null && !idea.Update ? ["show"] : Array.Empty<string>()), idea) });
            foreach (var idea in page.Others.Where(x => (id is null || x.Id == id) && (x.Place != "no" || x.Wanted)))
                ideas.Add(new JsonObject { ["id"] = idea.Id, ["words"] = idea.Words ?? "An idea", ["state"] = idea.Place,
                    ["answer"] = id is not null && !(idea.Place == "in" && idea.Update) ? idea.Answer ?? OuroIdeasRules.Status(idea) : OuroIdeasRules.Status(idea),
                    ["line"] = id is null ? null : idea.Line, ["drawing"] = id is null ? null : idea.Drawing?.Says,
                    ["actions"] = AgentActions((idea.CanReport ? new[] { "report" } : [])
                        .Concat(!idea.Wanted && idea.Place is "idea" or "building" ? ["want"] : Array.Empty<string>())
                        .Concat(idea.Spot is not null && Navigate is not null && !idea.Update ? ["show"] : Array.Empty<string>()), idea) });
        }
        result["ideas"] = ideas;
        return result;
    }

    /// <summary>One state-checked action path for both the person and the app's agent integration.</summary>
    public async Task<string> RunAgentActionAsync(string action, string? id = null, string? words = null)
    {
        if (service is null) return "There is no idea board in this app.";
        if (busy || draft.Busy) return "An idea action is still going through. Read the board again when it finishes.";
        if (action == "keep")
        {
            if (confirmation.Children.Count == 0) return "There isn't a take-back waiting for confirmation. Read the board.";
            confirmation.Children.Clear();
            return "Kept your ideas.";
        }
        if (action == "read") { await ReloadAsync(); return notice.Text.Length > 0 ? notice.Text : "Read the ideas."; }
        if (action == "change" && words is not null)
        {
            if (page?.Yours.FirstOrDefault(x => x.Id == id && x.CanChange) is not { } mine)
                return "Those words can't change now. Read the board again.";
            if (string.IsNullOrWhiteSpace(words)) return "Write your idea, then send it.";
            agentChanges[mine.Id] = words;
            if (!await RunAsync(async () =>
            {
                try { await service.ChangeAsync(mine.Id, words); }
                catch (OuroIdeasRefusal) { agentChanges.Remove(mine.Id); throw; }
            })) return notice.Text;
            agentChanges.Remove(mine.Id);
            ForgetAgentSend(mine.Id);
            await ReloadAsync();
            return "Changed your words.";
        }
        if (action == "send")
        {
            if (words is null || string.IsNullOrWhiteSpace(words)) return "Write your idea, then send it.";
            if (page?.Open != true) return "We're behind, so this is shut for now.";
            if (!agentSends.TryGetValue(words, out var agentPaper))
                agentSends[words] = agentPaper = new OuroIdeasDraft { Words = words };
            if (!agentPaper.HasContent) return "That idea was already sent.";
            var turn = generation;
            busy = true;
            bool sent;
            try { sent = await agentPaper.SendAsync(service, true); }
            finally { if (turn == generation) { busy = false; RefreshPaper(); } }
            if (turn != generation) return "The app changed its idea service. Read the board again.";
            if (agentPaper.IsRefusal) agentSends.Remove(words);
            if (sent) await ReloadAsync();
            return sent ? "Sent. You'll usually get an answer in a few minutes." : agentPaper.Problem!;
        }
        return await ActAsync(action, id);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new IdeasPeer(this);

    private async Task<bool> SendAsync()
    {
        if (service is null || busy || !draft.CanSend(page?.Open == true)) return false;
        var current = draft;
        var turn = generation;
        var task = current.SendAsync(service, page?.Open == true);
        RefreshPaper();
        var sent = await task;
        if (turn != generation) return false;
        if (sent && current.IsEditing && !current.HasContent) { draft = waiting; waiting = new(); }
        if (sent && current.EditingId is { } changedId) ForgetAgentSend(changedId);
        notice.Text = sent ? "Sent. You'll usually get an answer in a few minutes." : current.Problem ?? "";
        Refresh();
        if (sent) await ReloadAsync();
        return sent;
    }

    private async Task PickPictureAsync()
    {
        if (PickPicture is null || selectingPicture) return;
        var current = draft;
        var turn = generation;
        selectingPicture = true;
        RefreshPaper();
        try
        {
            var picture = await PickPicture();
            if (turn == generation && picture is not null) current.Picture = picture;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (turn == generation) notice.Text = "That picture didn't open. Try another.";
        }
        finally { if (turn == generation) { selectingPicture = false; RefreshPaper(); } }
    }

    private async Task<string> ActAsync(string action, string? id)
    {
        if (busy || draft.Busy) return "An idea action is still going through. Try again when it finishes.";
        if (service is not { } target || page is null) return "Read the ideas, then try again.";
        var mine = page.Yours.FirstOrDefault(x => x.Id == id);
        var other = page.Others.FirstOrDefault(x => x.Id == id && (x.Place != "no" || x.Wanted));
        if (action == "take-back" && page.Yours.Count > 0)
        {
            ShowConfirmation();
            return "This takes down everything you've sent, and everything you said you want. Confirm with take-back-confirm or keep them.";
        }
        if (action == "take-back-confirm" && confirmation.Children.Count > 0 && page.Yours.Count > 0)
        {
            if (!await RunAsync(async () =>
            {
                var pending = new[] { draft, waiting }.Concat(agentSends.Values).Select(x => x.PendingSubmissionId).OfType<string>().Distinct().ToArray();
                foreach (var pendingId in pending)
                {
                    try { await target.TakeDownAsync(pendingId); }
                    catch (OuroIdeasRefusal) { /* Take-back still removes the person's contributions in one service operation. */ }
                }
                await target.TakeBackAsync();
            })) return notice.Text;
            draft = new(); waiting = new(); agentSends.Clear(); agentChanges.Clear(); confirmation.Children.Clear(); opened = null;
        }
        else if (action == "change" && mine?.CanChange == true)
        {
            if (draft.IsEditing) return "Finish changing these words, or leave them as they were, before changing another idea.";
            waiting = draft; draft = OuroIdeasDraft.Edit(mine.Id, mine.Words ?? ""); opened = null;
            Refresh(); FocusId("ideas.paper");
            return "Your words are ready to change. Send the new words or leave it as it was.";
        }
        else if (action == "answer" && mine?.State == "asked")
        {
            if (!await RunAsync(() => target.AnswerAsync(mine.Id))) return notice.Text;
        }
        else if (action == "take-down" && mine is not null)
        {
            if (!await RunAsync(() => target.TakeDownAsync(mine.Id))) return notice.Text;
            ForgetAgentSend(mine.Id);
            opened = null;
        }
        else if (action == "want" && other is { Wanted: false, Place: "idea" or "building" })
        {
            if (!await RunAsync(() => target.WantAsync(other.Id))) return notice.Text;
        }
        else if (action == "report" && other?.CanReport == true)
        {
            if (!await RunAsync(() => target.ReportAsync(other.Id))) return notice.Text;
        }
        else if (action == "show" && (mine?.Spot ?? other?.Spot) is { } spot && Navigate is not null)
        {
            if (!await RunAsync(() => Navigate(spot))) return notice.Text;
        }
        else if (action != "take-back-confirm") return "That action isn't available on this idea. Read the board and choose an available action.";
        else return "Ask to take back your ideas first, then confirm or keep them.";
        await ReloadAsync();
        return "That went through.";
    }

    private async Task<bool> RunAsync(Func<Task> action)
    {
        if (busy) return false;
        var turn = generation;
        busy = true;
        RefreshPaper();
        try { await action(); return turn == generation; }
        catch (OuroIdeasRefusal refusal) { if (turn == generation) notice.Text = refusal.Message; return false; }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (turn == generation) notice.Text = "That didn't go through. Check your connection and try again.";
            return false;
        }
        finally { if (turn == generation) { busy = false; RefreshPaper(); } }
    }

    private void Refresh()
    {
        var focus = new OuroFocus(XamlRoot);
        Visibility = service is null ? Visibility.Collapsed : Visibility.Visible;
        entry.Visibility = showing ? Visibility.Collapsed : Visibility.Visible;
        board.Visibility = showing ? Visibility.Visible : Visibility.Collapsed;
        RefreshEntry();
        RefreshPaper();
        FillSections();
        FillDetail();
        Paint();
        OuroUI.Report(this, "", "ideas", ("configured", service is not null), ("open", showing),
            ("busy", busy || draft.Busy), ("ideas", page is null ? 0 : page.Yours.Count + page.Others.Count));
        focus.Return();
    }

    private void RefreshPaper()
    {
        refreshing = true;
        paper.Text = draft.Words;
        refreshing = false;
        var canSend = draft.CanSend(page?.Open == true);
        var sending = draft.Busy || busy;
        if (!sending && !canSend && OuroFocus.Within(send))
        {
            OuroFocus.First(paper)?.Focus(FocusState.Programmatic);
            paperFocused = true;
        }
        send.IsBusy = sending;
        send.IsEnabled = sending || canSend;
        paper.Error = draft.Problem ?? "";
        paperArea.Visibility = opened is null && (page?.Open == true || draft.HasContent || draft.IsEditing || paperFocused)
            ? Visibility.Visible : Visibility.Collapsed;
        disclosure.Text = OuroIdeasRules.BeforeSend(EveryoneCanSee, page?.ReadBy ?? ReadBy);
        pictureLine.Text = draft.Picture is null ? "" : "Added. Only we see it.";
        pictureLine.Visibility = draft.Picture is null ? Visibility.Collapsed : Visibility.Visible;
        var (add, remove) = ((OuroButton, OuroButton))pictureLine.Tag;
        add.Visibility = PickPicture is null ? Visibility.Collapsed : Visibility.Visible;
        add.IsEnabled = !busy && !draft.Busy;
        add.IsBusy = selectingPicture;
        remove.Visibility = draft.Picture is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FillSections()
    {
        sections.Children.Clear();
        if (!showing || opened is not null) return;
        if (notice.Text.Length > 0 || page is null)
            sections.Children.Add(Button("Try again", ReloadAsync, "ideas.retry"));
        if (page is null) return;
        if (!page.Open) sections.Children.Add(Text("We're behind, so this is shut for now."));
        if (draft.IsEditing)
            sections.Children.Add(Button("Leave it as it was", () =>
            {
                draft = waiting; waiting = new(); Refresh(); FocusId("ideas.paper"); return Task.CompletedTask;
            }, "ideas.leave-edit"));
        var parts = OuroIdeasRules.SectionsFor(page, page.Others, draft.Words);
        AddSection("Yours", parts.Waiting.Concat(parts.Arrived).Select(x => x.Id).ToArray());
        AddSection("New in " + AppName, parts.IsNew.Select(x => x.Id).ToArray());
        AddSection("Being built", parts.Building.Select(x => x.Id).ToArray());
        AddSection("Ideas", parts.Ideas.Select(x => x.Id).ToArray());
        if (parts.IsCut) sections.Children.Add(Text("Start writing to find the rest."));
        if (page.Yours.Count > 0)
            sections.Children.Add(Button("Take back my ideas", () => { ShowConfirmation(); return Task.CompletedTask; }, "ideas.take-back"));
    }

    private void AddSection(string title, IReadOnlyList<string> ids)
    {
        if (ids.Count == 0 || page is null) return;
        sections.Children.Add(new OuroPageHeader { Title = title, Level = OuroHeadingLevel.H2 });
        foreach (var id in ids)
        {
            var mine = page.Yours.FirstOrDefault(x => x.Id == id);
            var other = page.Others.FirstOrDefault(x => x.Id == id);
            var words = mine?.Words ?? other?.Words ?? "An idea";
            var row = new StackPanel { Spacing = 8 };
            var ideaWords = Text(words);
            ideaWords.IsTextSelectionEnabled = false;
            row.Children.Add(ideaWords);
            var line = mine is not null ? OuroIdeasRules.ComeBack(mine) : other is not null ? OuroIdeasRules.Status(other) : null;
            if (mine?.State == "asked" && line is null) line = "We like it! Is this what you meant?";
            if (!string.IsNullOrEmpty(line))
            {
                var answer = Text(line);
                answer.IsTextSelectionEnabled = false;
                row.Children.Add(answer);
            }
            var expand = new OuroIdeaRow(new OuroCard { Content = row }, () =>
            {
                opened = id; Refresh(); FocusId("ideas.detail-back"); AnnounceQuestion();
            });
            AutomationProperties.SetName(expand, OuroIdeasRules.NameFor(mine?.State == "asked" ? "Is this what you meant?" : "An idea", words));
            AutomationProperties.SetAutomationId(expand, "ideas.open." + id);
            sections.Children.Add(expand);
            if (mine?.Unseen == true && mine.State != "asked") TrackSeen(row, id, mine.Given);
            else if (other?.Unseen == true) TrackSeen(row, id, other.Place);
        }
    }

    private void FillDetail()
    {
        detail.Children.Clear();
        if (opened is null || page is null) return;
        var mine = page.Yours.FirstOrDefault(x => x.Id == opened);
        var other = page.Others.FirstOrDefault(x => x.Id == opened && (x.Place != "no" || x.Wanted));
        if (mine is null && other is null) { opened = null; FillSections(); return; }
        var words = mine?.Words ?? other?.Words ?? "An idea";
        detail.Children.Add(Button("See the other ideas", () =>
        {
            opened = null; Refresh(); FocusId("ideas.paper"); return Task.CompletedTask;
        }, "ideas.detail-back"));
        FrameworkElement meaning = Text(words);
        detail.Children.Add(meaning);
        if (mine?.State == "asked") detail.Children.Add(new OuroPageHeader { Title = "Is this what you meant?", Level = OuroHeadingLevel.H2 });
        var line = mine is not null ? OuroIdeasRules.ComeBack(mine)
            : other is { Place: "in", Update: true } ? OuroIdeasRules.Status(other)
            : other!.Answer ?? OuroIdeasRules.Status(other);
        if (!string.IsNullOrEmpty(line)) detail.Children.Add(Text(line));
        if ((mine?.Line ?? other?.Line) is { } about) { meaning = Text(about); detail.Children.Add(meaning); }
        var drawing = mine?.Drawing ?? other?.Drawing;
        if (drawing is not null)
        {
            var drawingArea = new Grid { MinHeight = Drawing is null ? 0 : 200 };
            drawingArea.Children.Add(Text(drawing.Says));
            detail.Children.Add(drawingArea);
            meaning = drawingArea;
            if (Drawing is not null) _ = DrawAsync(drawingArea, drawing.Screen, drawing.Says, generation, opened);
        }
        void Action(string label, string action)
        {
            var button = Button(label, async () => { notice.Text = await ActAsync(action, mine?.Id ?? other!.Id); Refresh(); }, "ideas." + action);
            AutomationProperties.SetName(button, OuroIdeasRules.NameFor(label, words));
            detail.Children.Add(button);
        }
        if (mine?.State == "asked") Action("Yes, that!", "answer");
        if (mine?.CanChange == true) Action("Change my words", "change");
        if (mine is not null) Action("Take it down", "take-down");
        if (other is { Wanted: false, Place: "idea" or "building" })
            Action(other.Place == "building" ? "Tell me when it's in" : "I want this", "want");
        if (other?.CanReport == true) Action("Report this", "report");
        if ((mine?.Spot ?? other?.Spot) is not null && Navigate is not null && !(mine?.Update ?? other?.Update ?? false))
            Action("Show me", "show");
        if (mine?.Unseen == true) TrackSeen(meaning, mine.Id, mine.Given);
        if (other?.Unseen == true) TrackSeen(meaning, other.Id, other.Place);
    }

    private async Task DrawAsync(Grid area, string name, string says, int turn, string? id)
    {
        try
        {
            var bytes = Drawing is null ? null : await Drawing(name);
            if (turn != generation || opened != id || bytes is null) return;
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes.Value.ToArray());
                await writer.StoreAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            if (turn != generation || opened != id) return;
            var image = new Image { Source = bitmap, Stretch = Stretch.Uniform, MaxHeight = 200 };
            AutomationProperties.SetName(image, says);
            if (area.Children.FirstOrDefault() is TextBlock fallback)
            {
                fallback.Opacity = 0;
                AutomationProperties.SetAccessibilityView(fallback, AccessibilityView.Raw);
            }
            area.Children.Add(image);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (turn == generation && opened == id) AutomationProperties.SetHelpText(area, "That picture didn't open. Try another.");
        }
    }

    private void ShowConfirmation()
    {
        confirmation.Children.Clear();
        confirmation.Children.Add(Text("This takes down everything you've sent, and everything you said you want."));
        confirmation.Children.Add(Button("Take them back", async () =>
        {
            notice.Text = await ActAsync("take-back-confirm", null); Refresh(); FocusId("ideas.paper");
        }, "ideas.take-back-confirm"));
        confirmation.Children.Add(Button("Keep them", () =>
        {
            confirmation.Children.Clear(); FocusId("ideas.take-back"); return Task.CompletedTask;
        }, "ideas.keep"));
        FocusId("ideas.keep");
    }

    private void TrackSeen(FrameworkElement element, string id, string given, bool atSpot = false)
    {
        var turn = generation;
        element.EffectiveViewportChanged += (sender, e) =>
        {
            var key = id + "\n" + given;
            if (turn != generation || !showing && !atSpot || service is null || seen.Contains(key) ||
                e.EffectiveViewport.Width <= 0 || e.EffectiveViewport.Height <= 0) return;
            seen.Add(key);
            _ = SawAsync(service, id, given, key, turn);
        };
    }

    private async Task SawAsync(IOuroIdeasService target, string id, string given, string key, int turn)
    {
        try
        {
            await target.SawAsync(id, given);
            if (turn != generation || page is null) return;
            page = page with
            {
                Yours = page.Yours.Select(x => x.Id == id && x.Given == given ? x with { Unseen = false } : x).ToArray(),
                Others = page.Others.Select(x => x.Id == id && x.Place == given ? x with { Unseen = false } : x).ToArray(),
            };
            RefreshEntry();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (turn == generation)
            {
                notice.Text = error is OuroIdeasRefusal ? error.Message : "That didn't go through. Check your connection and try again.";
                // Retry on an explicit refresh, not on every layout frame.
                // A manual reload permits another attempt, without a layout-driven retry loop.
                failedSeen.Add(key);
            }
        }
    }

    private void RestorePaperIfEmpty()
    {
        if (!draft.IsEditing || draft.HasContent) return;
        draft = waiting;
        waiting = new();
    }

    private void Paint()
    {
        void Apply(DependencyObject node)
        {
            if (node is OuroIdeaRow row && row.Content is DependencyObject body) { Apply(body); return; }
            if (node is OuroCard card)
            {
                if (card.Content is DependencyObject content) Apply(content);
                return;
            }
            if (node is Control) return;
            if (node is TextBlock text) text.Foreground = OuroUI.Brush(OuroUI.SurfacePaint(text).Text);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Apply(VisualTreeHelper.GetChild(node, i));
        }
        Apply(root);
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    private static JsonArray Strings(IEnumerable<string> words) => new(words.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
    private static JsonArray AgentActions(IEnumerable<string> actions, OuroIdea idea) => new(actions.Select(action =>
    {
        var title = action switch
        {
            "take-down" => "Take it down", "change" => "Change my words", "answer" => "Yes, that!",
            "report" => "Report this", "show" => "Show me",
            _ => idea is OuroIdeaOther { Place: "building" } ? "Tell me when it's in" : "I want this",
        };
        var name = idea is OuroIdeaMine mine ? OuroIdeasRules.NameFor(title, mine)
            : OuroIdeasRules.NameFor(title, (OuroIdeaOther)idea);
        return (JsonNode?)new JsonObject { ["action"] = action, ["name"] = name };
    }).ToArray());
    private static OuroButton Button(string label, Func<Task> action, string id)
    {
        var button = new OuroButton { Label = label, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => await action();
        return button;
    }

    private void FocusId(string id) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        Control? Find(DependencyObject node)
        {
            if (node is Control control && AutomationProperties.GetAutomationId(control) == id) return control;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                if (Find(VisualTreeHelper.GetChild(node, i)) is { } match) return match;
            return null;
        }
        if (Find(root) is { } found) OuroFocus.First(found)?.Focus(FocusState.Programmatic);
    });

    private void ForgetAgentSend(string id)
    {
        foreach (var words in agentSends.Where(x => x.Value.LastSubmissionId == id).Select(x => x.Key).ToArray())
            agentSends.Remove(words);
    }

    private void RefreshEntry()
    {
        entry.Description = OuroIdeasRules.NewsFor(page)?.Says ?? "";
        entry.Actions = page is not null && (page.Yours.Any(x => x.Unseen) || page.Others.Any(x => x.Wanted && x.Unseen))
            ? new OuroBadge { Text = "New" } : null;
    }

    private void AnnounceQuestion()
    {
        if (page?.Yours.FirstOrDefault(x => x.Id == opened && x.State == "asked") is not { } question) return;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => FrameworkElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent,
            "Is this what you meant? " + (question.Drawing?.Says ?? question.Line ?? question.Words), "ouro-ideas-question"));
    }
}

internal sealed class IdeasPeer(OuroIdeas owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
    protected override string GetClassNameCore() => nameof(OuroIdeas);
}

internal sealed partial class OuroIdeaRow : UserControl
{
    private readonly Action open;

    internal OuroIdeaRow(FrameworkElement content, Action open)
    {
        this.open = open;
        Content = content;
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        Tapped += (_, e) => { Open(); e.Handled = true; };
    }

    internal void Open() { if (IsEnabled) open(); }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Enter or VirtualKey.Space) { Open(); e.Handled = true; }
        else base.OnKeyDown(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new IdeaRowPeer(this);
}

internal sealed class IdeaRowPeer(OuroIdeaRow owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
    protected override string GetClassNameCore() => "Idea";
    protected override bool IsKeyboardFocusableCore() => true;
    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);
    public void Invoke() => owner.Open();
}
