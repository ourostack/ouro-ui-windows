// Ouro Shop's window, in code: the shopping list (a Card of Items with Badges, and one Button per declared action),
// then the gallery of every Button and Badge tone and variant, and of the fields and lists, and a card the agent
// composed, as Ouro's composed tree and as A2UI messages. What a person presses is what the agent doors list, because every action button comes from the generated
// catalog.
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Windows;
using OuroShop.Actions;

namespace OuroShop;

public sealed class MainWindow : Window
{
    private readonly OuroTextField name;
    private readonly OuroCard list;
    private readonly OuroBadge count = new() { Tone = OuroTone.Primary };
    private readonly StackPanel rows = Column(0);
    private readonly TextBlock status;
    private readonly TextBlock data = new() { TextWrapping = TextWrapping.Wrap };

    /// <param name="page">"list" (the default), "gallery", "fields", "nav", "lists", "overlays", "confirms", "forms", "chat", "tables", "updates", "updates-2", "updates-3", "updates-4", "updates-5", "updates-6", "composed" or "a2ui", each of which fits a 1024 x 768 screen, as CI runners have; or "cases", every spec case on one page that scrolls; or "behaviour", one of core's behaviour cases to replay; or "journey", a core journey's screen; or "sheet", a Sheet whose body scrolls, for the touch check; or "ring", a Ring that picks a size, for the turn check; or "ring-tab", the NVDA fixture with a preceding tab stop; or "confirmation", the notice after an update restarts the app; or "screen", the app's own screen drawn by OuroScreen, for the screen check.</param>
    public MainWindow(string page = "list")
    {
        Title = "Ouro Shop";
        AppWindow.Resize(new global::Windows.Graphics.SizeInt32(page is "screen-code" or "group-loading" ? 420 : 1000, 740));
        AppWindow.Move(new global::Windows.Graphics.PointInt32(0, 0));

        var heading = new TextBlock { Text = "Shopping list", Style = (Style)Application.Current.Resources["TitleTextBlockStyle"] };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);

        name = new OuroTextField { Label = "Item", Placeholder = "oat milk" };
        name.TextChanged += (_, _) => name.Error = "";
        AutomationProperties.SetAutomationId(name, "input.name");

        status = new TextBlock { Text = "Ready", TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(status, "status");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);

        var actions = Row(12);
        foreach (var action in OuroActions.Catalog.Actions)
        {
            var button = new OuroButton
            {
                Action = action,
                Runtime = App.Runtime,
                Tone = action.Consent == OuroConsent.PersonOnly ? OuroTone.Secondary : OuroTone.Primary,
                Variant = action.Consent == OuroConsent.PersonOnly ? OuroVariant.Soft : OuroVariant.Solid,
                Input = () => Input(action),
            };
            button.Ran += (_, outcome) => Ran(action, outcome);
            actions.Children.Add(button);
        }

        list = new OuroCard
        {
            Title = "This week",
            Action = count,
            Content = rows,
            Footer = Column(12, name, actions),
        };
        AutomationProperties.SetAutomationId(list, "card.list");
        Refresh();

        var buttons = Column(8);
        foreach (var variant in Enum.GetValues<OuroVariant>())
        {
            var row = Row(8);
            foreach (var tone in Enum.GetValues<OuroTone>())
            {
                var b = new OuroButton { Label = $"{tone} {variant}".ToLowerInvariant(), Tone = tone, Variant = variant };
                AutomationProperties.SetAutomationId(b, $"gallery.button.{tone}.{variant}".ToLowerInvariant());
                row.Children.Add(b);
            }
            buttons.Children.Add(row);
        }

        var badges = Column(8);
        foreach (var variant in new[] { OuroVariant.Solid, OuroVariant.Soft, OuroVariant.Outline })
        {
            var row = Row(8);
            foreach (var tone in Enum.GetValues<OuroTone>())
            {
                var b = new OuroBadge { Text = $"{tone} {variant}".ToLowerInvariant(), Tone = tone, Variant = variant };
                AutomationProperties.SetAutomationId(b, $"gallery.badge.{tone}.{variant}".ToLowerInvariant());
                row.Children.Add(b);
            }
            badges.Children.Add(row);
        }

        var gallery = new OuroCard { Title = "Gallery", Description = "Every Button and Badge tone and variant", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = Column(16, buttons, badges) };
        AutomationProperties.SetAutomationId(gallery, "card.gallery");

        var behind = OuroUI.Brush(OuroUI.HighContrast ? OuroUI.System(global::Windows.UI.ViewManagement.UIElementType.Window) : OuroUI.Argb(OuroUI.Theme.Colors(Application.Current.RequestedTheme == ApplicationTheme.Dark).Background));
        if (page is "ideas" or "ideas-shut" or "ideas-off")
        {
            Content = IdeasGallery.Page(behind, page);
            return;
        }
        if (page == "cases")
        {
            Content = SpecCases.Page(behind);
            return;
        }
        if (page == "journey")
        {
            Content = JourneyPage.Page(behind, App.Arg("--journey") ?? throw new ArgumentException("--page journey needs --journey <file>"));
            return;
        }
        if (page == "behaviour")
        {
            Content = BehaviourCases.Page(behind, App.Arg("--specs") ?? throw new ArgumentException("--page behaviour needs --specs <folder>"), App.Arg("--case") ?? throw new ArgumentException("--page behaviour needs --case <spec>/<case id>"));
            return;
        }
        if (page == "sheet")
        {
            Content = new Grid { Background = behind, Children = { ScrollingSheet(out var told, out var content), told, content } };
            return;
        }
        if (page is "screen" or "screen-plain")
        {
            Content = new Grid { Background = behind, Children = { Screen(plain: page == "screen-plain") } };
            return;
        }
        if (page is "screen-typing" or "screen-typing-silent")
        {
            Content = new Grid { Background = behind, Children = { ScreenTyping.Sample(answers: page == "screen-typing") } };
            return;
        }
        if (page == "screen-code")
        {
            Content = new Grid { Background = behind, Children = { ScreenTyping.CodeSample() } };
            return;
        }
        if (page == "group-loading")
        {
            Content = new Grid { Background = behind, Children = { ScreenTyping.LoadingSample() } };
            return;
        }
        if (page is "screen-footer" or "screen-first-run")
        {
            Content = new Grid { Background = behind, Children = { Footed(firstRun: page == "screen-first-run") } };
            return;
        }
        if (page == "screen-more")
        {
            Content = new Grid { Background = behind, Children = { MoreGallery.Page(App.Arg("--more") ?? "press", int.Parse(App.Arg("--orders") ?? "30")) } };
            return;
        }
        if (page == "screen-centered")
        {
            Content = new Grid { Background = behind, Children = { CenteredGallery.Page(arabic: App.Arg("--direction") == "rtl") } };
            return;
        }
        if (page == "screen-two-pages")
        {
            Content = new Grid { Background = behind, Children = { TwoPages(App.Arg("--fold")) } };
            return;
        }
        if (page == "screen-fades")
        {
            Content = new Grid { Background = behind, Children = { ScreenFades.Sample() } };
            return;
        }
        var root = page switch
        {
            "gallery" => Column(16, gallery, status),
            "fields" => Column(16, Fields(), status),
            "nav" => Column(16, Navigation(), status),
            "lists" => Column(16, Lists(), status),
            "overlays" => Column(16, Overlays(), status),
            "confirms" => Column(16, Confirms(), status),
            "forms" => Column(16, Forms(), status),
            "chat" => Column(16, Chat(), status),
            "tables" => Column(16, Tables(), status),
            "updates" or "updates-1" => Column(16, Updates(1), status),
            "updates-2" => Column(16, Updates(2), status),
            "updates-3" => Column(16, Updates(3), status),
            "updates-4" => Column(16, Updates(4), status),
            "updates-5" => Column(16, Updates(5), status),
            "updates-6" => Column(16, Updates(6), status),
            "confirmation" => Column(16, AfterRestart()),
            "composed" => Column(16, Composed(), status, data),
            "a2ui" => Column(16, A2UI(), status, data),
            "ring" => Column(16, Ring(), status),
            "ring-tab" => RingTab(status),
            _ => Column(16, heading, list, status),
        };
        root.Padding = new Thickness(32);
        var card = page is "composed" or "a2ui" or "tables" or "nav" || page.StartsWith("updates", StringComparison.Ordinal);
        root.MaxWidth = card ? double.PositiveInfinity : 900;
        root.HorizontalAlignment = card ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        var window = new Grid
        {
            Background = behind,
            Children = { new ScrollViewer { Content = root } },
        };
        if (page == "confirmation") window.Loaded += async (_, _) => await OuroUpdateConfirmation.AnnounceUpdatedAsync(window, "Tandem", "1.4");
        Content = window;
    }

    /// <summary>An App Action's launch: the door decodes it, the runtime runs it, the status line says what happened.</summary>
    public async void Launched(Uri uri)
    {
        if (OuroAppActionUri.Read(OuroActions.Catalog, uri) is not { } call)
        {
            Say("An agent asked for something Ouro Shop can't do, so nothing changed.");
            return;
        }
        await Task.Delay(300);
        var outcome = await App.Runtime.InvokeAsync(call);
        // The outcome's own words are written to the agent, so the person gets theirs here.
        Say($"An agent asked: {OuroActions.Catalog.Find(call.ActionId)!.Label}. " + outcome.State switch
        {
            OuroOutcomeState.Done => Done(call.ActionId, call.Input),
            OuroOutcomeState.Refused when outcome.Code == "person-only" => "Only you can do that, so nothing happened.",
            OuroOutcomeState.Declined => "You said no, so nothing happened.",
            OuroOutcomeState.Invalid => "What it sent doesn't fit, so nothing changed.",
            _ => "It couldn't be done, so nothing changed.",
        });
    }

    private JsonObject Input(OuroActionInfo action) => action.Id switch
    {
        "add_shopping_list_item" => new JsonObject { ["name"] = name.Text },
        "share_shopping_list" => new JsonObject { ["with"] = "sam@example.com" },
        _ => new JsonObject(),
    };

    /// <summary>A person's press: what it did, or what to fix beside the field it is about.</summary>
    private void Ran(OuroActionInfo action, OuroOutcome outcome)
    {
        if (outcome.State == OuroOutcomeState.Done)
        {
            Say(Done(action.Id, Input(action)));
            if (action.Id == "add_shopping_list_item") name.Text = "";
        }
        else if (action.Id == "add_shopping_list_item")
        {
            name.Error = string.IsNullOrWhiteSpace(name.Text) ? "Type what to add."
                : outcome.State == OuroOutcomeState.Invalid ? $"Use {action.InputSchema["properties"]!["name"]!["maxLength"]} characters or fewer."
                : outcome.Summary;
            Say($"Nothing was added. {name.Error}");
        }
        else
        {
            Say($"Nothing changed. {outcome.Summary}");
        }
    }

    /// <summary>What an action did, in words. The list shows a new item as soon as it is on it.</summary>
    private string Done(string action, JsonObject input)
    {
        Refresh();
        return action switch
        {
            "add_shopping_list_item" => $"Added {input["name"]!.GetValue<string>().Trim()}. {ShoppingHandler.Items.Count} things to pick up.",
            "share_shopping_list" => $"This is a sample, so nothing was sent to {input["with"]!.GetValue<string>()}.",
            _ => "This is a sample, so nothing was ordered.",
        };
    }

    /// <summary>Draws the items the list has gained: nothing takes one off.</summary>
    private void Refresh()
    {
        var items = ShoppingHandler.Items;
        foreach (var item in items.Skip(rows.Children.Count)) rows.Children.Add(Item(item));
        count.Text = $"{items.Count}";
        list.Description = $"{items.Count} things to pick up";
    }

    private void Say(string words)
    {
        status.Text = words;
        if (FrameworkElementAutomationPeer.FromElement(status) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    /// A card Ouro Shop's agent composed (Composed/card.json, an MCP tool result), drawn against the app's catalog. Its
    /// buttons run through the app's runtime at the person's door, as the list's own buttons do; the person-only one says
    /// where the person does it and sends nothing. Under it, two buttons stand in for the agent sending an update to the
    /// card (Composed/update.json) and one for a node the card lacks (Composed/update-missing.json); the line at the bottom
    /// shows the data model the fields write.
    /// </summary>
    private StackPanel Composed()
    {
        var surface = new OuroComposedSurface
        {
            OnPress = async (press, _) =>
            {
                var outcome = await App.Runtime.InvokeAsync(new OuroCall(press.Action, press.Input, OuroDoor.Person) { Caller = "person", Origin = press.Origin });
                Say($"{press.Label}{(press.Confirmed ? ", confirmed," : "")} pressed with {OuroJson.Write(press.Input)}: {outcome.State}");
            },
            OnHandoff = handoff => Say($"Handed off: {OuroActions.Catalog.Find(handoff.Action)?.Label ?? handoff.Action} is done {handoff.How}. Nothing was sent."),
        };
        AutomationProperties.SetAutomationId(surface, "composed.surface");
        AutomationProperties.SetAutomationId(data, "composed.data");
        surface.DataChanged += (_, model) => data.Text = OuroJson.Write(model);
        var catalog = OuroComposedCatalog.Load(Embedded("catalog.json"));
        var problems = surface.Show(catalog, OuroComposedResult.From(Embedded("card.json"))!);
        data.Text = problems.Count > 0 ? $"The agent's card doesn't validate: {string.Join("; ", problems)}" : OuroJson.Write(surface.Data);
        var updates = 0;
        OuroButton Agent(string label, string id, string file)
        {
            var b = new OuroButton { Label = label, Tone = OuroTone.Secondary, Variant = OuroVariant.Outline };
            AutomationProperties.SetAutomationId(b, id);
            b.Click += (_, _) =>
            {
                var refused = surface.Show(catalog, OuroComposedResult.From(Embedded(file))!);
                updates++;
                Say(refused.Count > 0 ? $"Update {updates} refused: {string.Join("; ", refused)}" : $"Update {updates} applied.");
            };
            return b;
        }
        var agent = Row(12);
        agent.Children.Add(Agent("Agent: update the card", "agent.update", "update.json"));
        agent.Children.Add(Agent("Agent: update a node the card lacks", "agent.missing", "update-missing.json"));
        return Column(16, surface, agent);
    }

    /// <summary>
    /// The same card as A2UI messages (Composed/card.a2ui.json, an MCP tool result's <c>structuredContent.a2ui</c>), drawn
    /// against the same catalog: core's A2UI adapter resolves them into the composed tree, so it looks and presses the same.
    /// Each press arrives as A2UI's action message, which the app runs through its runtime at the person's door; the status
    /// line says what the message carried.
    /// </summary>
    private StackPanel A2UI()
    {
        var surface = new OuroComposedSurface
        {
            OnA2UIAction = async (message, _) =>
            {
                var action = message["action"]!;
                var name = action["name"]!.GetValue<string>();
                var context = (JsonObject)action["context"]!.DeepClone();
                var source = action["sourceComponentId"]!.GetValue<string>();
                var consent = action["metadata"]!["extensions"]![OuroA2UI.ActionExtension]!;
                var outcome = await App.Runtime.InvokeAsync(new OuroCall(name, context, OuroDoor.Person) { Caller = "person", Origin = OuroA2UI.PressOrigin(message) });
                Say($"Sent A2UI action {name} from {source} with {OuroJson.Write(context)}, by {consent["by"]!.GetValue<string>()}{(consent["confirmed"] is not null ? ", confirmed" : "")}: {outcome.State}");
            },
            OnHandoff = handoff => Say($"Handed off: {OuroActions.Catalog.Find(handoff.Action)?.Label ?? handoff.Action} is done {handoff.How}. Nothing was sent."),
        };
        AutomationProperties.SetAutomationId(surface, "composed.surface");
        AutomationProperties.SetAutomationId(data, "composed.data");
        surface.DataChanged += (_, model) => data.Text = OuroJson.Write(model);
        var catalog = OuroComposedCatalog.Load(Embedded("catalog.json"));
        IReadOnlyList<OuroA2UIProblem> problems = OuroA2UI.TryReadToolResult(Embedded("card.a2ui.json"), out var messages)
            ? surface.ShowA2UI(catalog, messages)
            : new OuroA2UIProblem[] { new("VALIDATION_FAILED", "", "The tool result carries no structuredContent.a2ui.") };
        data.Text = problems.Count > 0 ? $"The agent's A2UI card doesn't validate: {string.Join("; ", problems)}" : OuroJson.Write(surface.Data);
        return Column(16, surface);
    }

    private static JsonNode Embedded(string name)
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream($"OuroShop.Composed.{name}")!;
        return JsonNode.Parse(stream)!;
    }

    /// <summary>The gallery's second page: TextField, Checkbox, Separator and DescriptionList, in core's spec cases.</summary>
    private static OuroCard Fields()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        var fields = Column(16,
            Id(new OuroTextField { Label = "Email", Type = OuroTextFieldType.Email, IsRequired = true, Description = "We send your recipes here.", Placeholder = "you@example.com" }, "gallery.text-field.email-with-description"),
            Id(new OuroTextField { Label = "Password", Type = OuroTextFieldType.Password, Text = "lemon-orzo" }, "gallery.text-field.password"),
            Id(new OuroTextField { Label = "Recipe title", Error = "Give the recipe a title." }, "gallery.text-field.with-error"),
            Id(new OuroTextField { Label = "Note", IsMultiline = true, Text = "Use the ripe lemons first." }, "gallery.text-field.note"));
        var choices = Column(4,
            Id(new OuroCheckbox { Label = "I agree to the terms", IsRequired = true }, "gallery.checkbox.terms"),
            Id(new OuroCheckbox { Label = "Whole basket", IsChecked = null }, "gallery.checkbox.mixed"),
            Id(new OuroCheckbox { Label = "Vegetarian", IsChecked = true, Description = "No meat or fish." }, "gallery.checkbox.checked"));
        var lines = Column(12,
            Id(new OuroSeparator { Label = "or" }, "gallery.separator.or"),
            Id(new OuroSeparator(), "gallery.separator.line"),
            Id(new OuroSeparator { Label = "New", Tone = OuroTone.Primary }, "gallery.separator.new"));
        var details = Id(new OuroDescriptionList { Items = new OuroDescriptionItem[] { new("Prep time", "20 minutes"), new("Serves", "6") } }, "gallery.descriptionlist.recipe");
        var tabs = Column(16,
            Id(new OuroTabs { Label = "Recipe sections", Value = "ingredients", Items = new OuroTabItem[] { new("ingredients", "Ingredients"), new("method", "Method") }, Content = new TextBlock { Text = "The ingredient list", Margin = new Thickness(0, 12, 0, 0) } }, "gallery.tabs.recipe-sections"),
            Id(new OuroTabs { Label = "Settings", Value = "profile", Vertical = true, Items = new OuroTabItem[] { new("profile", "Profile"), new("billing", "Billing", Disabled: true) }, Content = new TextBlock { Text = "Your profile", Margin = new Thickness(16, 0, 0, 0) } }, "gallery.tabs.vertical-with-disabled"));
        var grid = new Grid { ColumnSpacing = 32, MinWidth = 720, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() } };
        var tabBars = Column(16,
            Id(new OuroTabBar { Label = "Main", Current = "Recipes", Width = 320, Items = new OuroTabBarItem[] { new("Home", "\uE80F"), new("Recipes", "\uE8F1"), new("Shopping", "\uE719") }, Accessory = new("Search", "\uE721") }, "gallery.tab-bar.main-with-search"),
            Id(new OuroTabBar { Label = "Main", Current = "Home", Width = 320, Items = new OuroTabBarItem[] { new("Home", "\uE80F"), new("Settings", "\uE713") } }, "gallery.tab-bar.two-tabs"));
        var right = Column(16, choices, lines, details, tabs);
        Grid.SetColumn(right, 1);
        grid.Children.Add(Column(16, fields, tabBars));
        grid.Children.Add(right);
        return Id(new OuroCard { Title = "Fields and lists", Description = "TextField, Checkbox, Separator, DescriptionList, Tabs and TabBar", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = grid }, "card.fields");
    }

    /// <summary>The gallery's third page: Sidebar, open and as a rail, and PageHeader, in core's spec cases.</summary>
    private static OuroCard Navigation()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        var open = Id(new OuroSidebar
        {
            Label = "Main",
            Current = "Recipes",
            Header = new TextBlock { Text = "Spoonjoy", FontSize = 18, Margin = new Thickness(16, 0, 0, 0) },
            Sections = new OuroSidebarSection[]
            {
                new("", new OuroSidebarItem[] { new("Recipes", "\uE8F1"), new("Inbox", "\uE715", "12") }),
                new("Library", new OuroSidebarItem[] { new("Cookbooks", "\uE82D") }),
            },
        }, "gallery.sidebar.sections-and-badge");
        var rail = Id(new OuroSidebar
        {
            Label = "Main",
            Current = "Recipes",
            Collapsed = true,
            Header = new TextBlock { Text = "Spoonjoy", FontSize = 18 },
            Sections = new OuroSidebarSection[] { new("", new OuroSidebarItem[] { new("Recipes", "\uE8F1"), new("Cookbooks", "\uE82D") }) },
        }, "gallery.sidebar.collapsed-rail");
        var header = Id(new OuroPageHeader { Title = "Lemon orzo with peas", Eyebrow = "Weeknight", Description = "Bright, quick and made in one pot.", Actions = new[] { new OuroButton { Label = "Cook" } } }, "gallery.page-header.recipe");
        var row = Row(32);
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Children.Add(open);
        row.Children.Add(rail);
        // The header has the card's full width, so its action is beside the title.
        return Id(new OuroCard { Title = "Navigation", Description = "Sidebar, open and as a rail, and PageHeader", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = Column(24, header, row) }, "card.nav");
    }

    /// <summary>The gallery's lists page: ItemGroup, in core's spec cases.</summary>
    private static OuroCard Lists()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        OuroItem Row(string title) => new() { Title = title };
        var groups = Column(24,
            Id(new OuroItemGroup { Label = "Recipes", Items = new FrameworkElement[] { Row("Braised short ribs"), Row("Lemon orzo"), Row("Miso soup") } }, "gallery.item-group.divided-three-rows"),
            Id(new OuroItemGroup { Label = "Recipes", Empty = "No recipes yet" }, "gallery.item-group.empty-message"));
        TextBlock Words() => new() { Text = "Lunch plans", TextWrapping = TextWrapping.Wrap, IsTextScaleFactorEnabled = true };
        var swipes = Column(24,
            Id(new OuroSwipeActions { Label = "Lunch plans", Trailing = "Delete, Archive", Tone = OuroTone.Destructive, Content = Words() }, "gallery.swipe-actions.trailing-delete"),
            Id(new OuroSwipeActions { Label = "Lunch plans", ActionsLabel = "More for lunch", Leading = "Pin", Content = Words() }, "gallery.swipe-actions.named-actions-button"));
        OuroReorderableRow Step(string name) => new(name, name, new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, IsTextScaleFactorEnabled = true });
        var orders = Column(24,
            Id(new OuroReorderable { Label = "Playlist", Rows = new[] { Step("Intro"), Step("Verse"), Step("Chorus") } }, "gallery.reorderable.three-rows"),
            Id(new OuroReorderable { Label = "Playlist", DisabledReason = "Sorted by date", Rows = new[] { Step("Intro"), Step("Verse"), Step("Chorus") } }, "gallery.reorderable.locked"));
        var chats = Column(24,
            Id(new OuroConversationList
            {
                Label = "Conversations", SelectedId = "b",
                Rows = new[] { new OuroConversationRow("a", "Ari", "9:41", "Lunch at noon?", unread: true), new OuroConversationRow("b", "Sam", "Mon", "Notes from Monday") },
                RowMenu = _ => new MenuFlyout { Items = { new MenuFlyoutItem { Text = "Mute" } } },
            }, "gallery.conversation-list.unread-and-selected"),
            Id(new OuroConversationList { Label = "Conversations", Empty = "No conversations yet" }, "gallery.conversation-list.empty-list"));
        var both = new Grid { ColumnSpacing = 24, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition(), new ColumnDefinition() } };
        Grid.SetColumn(orders, 1);
        Grid.SetColumn(chats, 2);
        both.Children.Add(Column(24, groups, swipes));
        both.Children.Add(orders);
        both.Children.Add(chats);
        return Id(new OuroCard { Title = "Lists", Description = "ItemGroup, SwipeActions, Reorderable, ConversationList", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = both }, "card.lists");
    }

    /// <summary>The gallery's fourth page: Dialog and Sheet, already open and drawn in the page, in core's spec cases.</summary>
    private static OuroCard Overlays()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        var share = OuroActions.Catalog.Find("share_shopping_list");
        var left = Column(16, Id(new OuroDialog { Title = "Rename list", Description = "Pick a name your household will recognise.", PanelContent = new OuroTextField { Label = "List name", Text = "Weekly shop" }, Footer = new OuroButton { Label = "Save" } }, "gallery.dialog.rename"));
        var right = Column(16,
            Id(new OuroDialog { Title = "Recipe photo", HideTitle = true, CloseLabel = "Close photo", PanelContent = new TextBlock { Text = "A lemon tart.", TextWrapping = TextWrapping.Wrap } }, "gallery.dialog.hidden"),
            Id(new OuroSheet { Title = "Filters", Description = "Narrow the recipes.", Side = OuroSheetSide.Bottom, PanelContent = new OuroCheckbox { Label = "Vegetarian" } }, "gallery.sheet.filters"));
        Grid.SetColumn(right, 1);
        var panels = new Grid { ColumnSpacing = 16, MinWidth = 720, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, Children = { left, right } };
        return Id(new OuroCard { Title = "Overlays", Description = "Dialog and Sheet", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = panels }, "card.overlays");
    }

    /// <summary>A Sheet with plain words and a scrolling part that starts with buttons, which tools/sheet-touch.ps1 drags. Outside it are words that say what was pressed and why it closed, and a button that gives it other content.</summary>
    private static OuroSheet ScrollingSheet(out TextBlock told, out OuroButton content)
    {
        var words = new TextBlock { Text = "Drag these words down to dismiss.", TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(words, "sheet.touch.words");
        var add = new OuroButton { Label = "Add to plan" };
        AutomationProperties.SetAutomationId(add, "sheet.touch.button");
        var presses = 0;
        var pressed = told = new TextBlock { Text = "0 presses", VerticalAlignment = VerticalAlignment.Bottom };
        AutomationProperties.SetAutomationId(pressed, "sheet.touch.presses");
        // The help text names each one in turn, for telling which of two overlapping taps pressed.
        void Tell(string what)
        {
            pressed.Text = $"{++presses} presses";
            AutomationProperties.SetHelpText(pressed, $"{AutomationProperties.GetHelpText(pressed)} {what}");
        }
        add.Click += (_, _) => Tell("button");
        var other = new OuroButton { Label = "Add to list" };
        AutomationProperties.SetAutomationId(other, "sheet.touch.other");
        other.Click += (_, _) => Tell("other");
        var busy = new OuroButton { Label = "Saving", IsBusy = true };
        AutomationProperties.SetAutomationId(busy, "sheet.touch.busy");
        busy.Click += (_, _) => Tell("busy");
        var amount = new Slider { Width = 120, Maximum = 10 };
        AutomationProperties.SetName(amount, "Servings");
        AutomationProperties.SetAutomationId(amount, "sheet.touch.slider");
        // Handles its own touch, and tells how often a finger moved on it once the content had scrolled.
        var moves = 0;
        var own = new TextBlock { Text = "Draw here", ManipulationMode = ManipulationModes.None, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(own, "sheet.touch.own");
        AutomationProperties.SetHelpText(own, "0");
        own.PointerPressed += (_, e) => own.CapturePointer(e.Pointer);
        // Only says that it handled the press.
        var handles = new TextBlock { Text = "Hold here" };
        AutomationProperties.SetAutomationId(handles, "sheet.touch.handles");
        handles.PointerPressed += (_, e) => e.Handled = true;
        var lines = Column(12, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { add, other, busy, amount, own } });
        var inRow = new OuroButton { Label = "Save" };
        AutomationProperties.SetAutomationId(inRow, "sheet.touch.rowbutton");
        inRow.Click += (_, _) => Tell("rowbutton");
        var row = new OuroItem { Title = "Lemon orzo", Actions = inRow };
        AutomationProperties.SetAutomationId(row, "sheet.touch.row");
        row.Click += (_, _) => Tell("row");
        lines.Children.Add(row);
        for (var i = 1; i <= 30; i++)
        {
            var step = new TextBlock { Text = $"Step {i}: stir, and wait a minute." };
            AutomationProperties.SetAutomationId(step, $"sheet.touch.step{i}");
            lines.Children.Add(step);
        }
        var scroller = new ScrollViewer { Content = lines, Height = 200 };
        AutomationProperties.SetAutomationId(scroller, "sheet.touch.scroller");
        own.PointerMoved += (_, _) => AutomationProperties.SetHelpText(own, $"{(scroller.VerticalOffset > 0 ? ++moves : moves)}");
        var sheet = new OuroSheet { Title = "Method", Side = OuroSheetSide.Bottom, VerticalAlignment = VerticalAlignment.Top, PanelContent = Column(16, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { words, handles } }, scroller) };
        sheet.Closed += (_, reason) => pressed.Text += $", closed by {reason}";
        AutomationProperties.SetAutomationId(sheet, "sheet.touch");
        var all = sheet.PanelContent;
        object?[] contents = [new TextBlock { Text = "One line." }, null, new TextBlock { Text = "One line." }, all, null];
        var shown = 0;
        content = new OuroButton { Label = "Change content", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        AutomationProperties.SetAutomationId(content, "sheet.touch.content");
        content.Click += (_, _) => sheet.PanelContent = contents[shown++ % contents.Length];
        return sheet;
    }

    /// <summary>The gallery's fifth page: ConfirmDialog, asking about a declared action and about a step that can't be undone.</summary>
    private static OuroCard Confirms()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        var share = OuroActions.Catalog.Find("share_shopping_list");
        var left = Column(16,
            Id(new OuroConfirmDialog { Title = "Share your list?", ConfirmLabel = "Share", Action = share, Catalog = OuroActions.Catalog }, "gallery.confirm.share"));
        var right = Column(16, Id(new OuroConfirmDialog { Title = "Delete this recipe?", Description = "This can't be undone.", ConfirmLabel = "Delete", Tone = OuroTone.Destructive }, "gallery.confirm.delete"));
        Grid.SetColumn(right, 1);
        var panels = new Grid { ColumnSpacing = 16, MinWidth = 720, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, Children = { left, right } };
        return Id(new OuroCard { Title = "Confirmations", Description = "ConfirmDialog", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = panels }, "card.confirms");
    }

    /// <summary>Two columns side by side, so a tall page keeps every case on screen for the UI Automation dump.</summary>
    private static Grid Side(FrameworkElement left, FrameworkElement right)
    {
        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    /// <summary>The gallery's chat page: Message, in core's spec cases.</summary>
    private static OuroCard Chat()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        var messages = Column(12,
            Id(new OuroMessage { Author = "Ana", Time = "9:41", Text = "See you at noon." }, "gallery.message.received"),
            Id(new OuroMessage { Author = "You", Role = OuroMessageRole.User, Time = "9:42", Failed = true, Text = "On my way." }, "gallery.message.own-failed"),
            Id(new OuroMessage { Author = "Ouro", Role = OuroMessageRole.System, Text = "Ana joined the conversation." }, "gallery.message.system"));
        var bars = Column(12,
            Id(new OuroReactionBar { Reactions = "like: 👍 | Like | 3 | mine; heart: ❤️ | Love | 1" }, "gallery.reaction-bar.two-reactions"),
            Id(new OuroReactionBar { ShowMore = true, Reactions = "like: 👍 | Like | 2" }, "gallery.reaction-bar.with-add"),
            Id(new OuroReactionBar { IsEnabled = false, Reactions = "like: 👍 | Like | 2" }, "gallery.reaction-bar.disabled"));
        var lists = Column(12,
            Id(new OuroMessageList { Label = "Conversation with Ana", Messages = "a: Ana | 9:41 | See you at noon.; b: You | 9:42 | On my way. | mine" }, "gallery.message-list.two-messages"),
            Id(new OuroMessageList { Label = "Team chat", HasOlder = true, Messages = "a: Ana | 9:41 | Morning." }, "gallery.message-list.older-available"));
        var composers = Column(12,
            Id(new OuroComposer { Label = "Message Mia", Placeholder = "Write a message" }, "gallery.composer.empty"),
            Id(new OuroComposer { Label = "Reply in thread", Placeholder = "Write a reply", SendDisabledReason = "You're offline. Sending resumes when you reconnect." }, "gallery.composer.sending-off"),
            Id(new OuroComposer { Label = "Message Mia", Placeholder = "Write a message", Sending = true }, "gallery.composer.sending"));
        return Id(new OuroCard { Title = "Chat", Description = "Message, reaction bar, message list and composer", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = Side(Column(16, composers, bars), Column(16, messages, lists)) }, "card.chat");
    }

    /// <summary>The gallery's tables page: Table, in core's seven spec cases.</summary>
    private static OuroCard Tables()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        const string rows = "Braised short ribs | 4 h | 6; Herb salad | 10 min | 2";
        const string sortedRows = "Braised short ribs | 4 h | 6; Herb salad | 10 min | 2";
        const string cols = "Recipe, Time, Serves";
        var ids = new (OuroTable table, string id)[]
        {
            (new OuroTable { Caption = "Recipes", Columns = cols, Rows = rows }, "basic"),
            (new OuroTable { Caption = "Recipes", HideCaption = true, Columns = cols, Rows = rows }, "hidden-caption"),
            (new OuroTable { Caption = "Recipes", Columns = cols, Sortable = "Recipe, Serves", Rows = rows }, "sortable"),
            (new OuroTable { Caption = "Recipes", Columns = cols, Sortable = "Recipe, Serves", SortedBy = "Serves", SortDirection = OuroSortDirection.Descending, Rows = sortedRows }, "sorted"),
            (new OuroTable { Caption = "Recipes", Columns = cols, RowHref = true, Rows = rows }, "row-links"),
            (new OuroTable { Caption = "Recipes", Columns = cols }, "empty"),
            (new OuroTable { Caption = "Recipes", Columns = cols, Empty = "No recipes match." }, "empty-custom"),
        };
        var tables = new Grid { ColumnSpacing = 16, RowSpacing = 16, MinWidth = 800, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition(), new ColumnDefinition() }, RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } } };
        for (var i = 0; i < ids.Length; i++)
        {
            Grid.SetRow(ids[i].table, i / 3);
            Grid.SetColumn(ids[i].table, i % 3);
            tables.Children.Add(Id(ids[i].table, "gallery.table." + ids[i].id));
        }
        return Id(new OuroCard { Title = "Tables", Description = "Table", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = tables }, "card.tables");
    }

    /// <summary>What an updated app opens with: its page, and the notice over it.</summary>
    private static OuroCard AfterRestart()
    {
        var card = new OuroCard { Title = "After the restart", Description = "The app says once that it was updated", Variant = OuroFrame.Plain };
        AutomationProperties.SetAutomationId(card, "card.confirmation");
        return card;
    }

    /// <summary>The gallery's update page: UpdateSurface states and presentations, in core's spec cases.</summary>
    private static OuroCard Updates(int page)
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        OuroUpdateSurface Surface(string id, OuroUpdateState state, Action<OuroUpdateSurface> set)
        {
            var surface = new OuroUpdateSurface { State = state, AppName = "Tandem" };
            set(surface);
            return Id(surface, "gallery.update-surface." + id);
        }
        var cases = new (OuroUpdateSurface Surface, string Id)[]
        {
            (Surface("not-checked", OuroUpdateState.NotChecked, s => { s.Current = "1.3"; s.CheckPressed += (_, _) => { }; }), "not-checked"),
            (Surface("checking", OuroUpdateState.Checking, s => { s.Current = "1.3"; s.CheckPressed += (_, _) => { }; }), "checking"),
            (Surface("current", OuroUpdateState.Current, s => { s.Current = "1.4"; s.Channel = "Beta"; s.CheckedAt = "Checked 9:41 AM"; s.CheckPressed += (_, _) => { }; }), "current"),
            // Not a spec case: a banner with both a button and a bar.
            (Surface("prominent-checking", OuroUpdateState.Checking, s => { s.Presentation = OuroUpdatePresentation.Prominent; s.CheckPressed += (_, _) => { }; }), "prominent-checking"),
            (Surface("installing", OuroUpdateState.Installing, s => { s.Current = "1.3"; s.Version = "1.4"; s.Progress = 0.4; }), "installing"),
            (Surface("installing-unknown", OuroUpdateState.Installing, s => s.Message = "Downloading from the update server"), "installing-unknown"),
            (Surface("ready", OuroUpdateState.ReadyToRelaunch, s => { s.Current = "1.3"; s.Version = "1.4"; s.RelaunchPressed += (_, _) => { }; }), "ready"),
            (Surface("installed", OuroUpdateState.Installed, s => { s.Current = "1.4"; s.Version = "1.4"; s.WhatsNew = "Search finds a chat by what was said in it."; s.WhatsNewVersion = "1.4"; s.CheckPressed += (_, _) => { }; }), "installed"),
            (Surface("unavailable", OuroUpdateState.Unavailable, s => s.Message = "This copy came from the App Store, which updates it."), "unavailable"),
            (Surface("failed-check", OuroUpdateState.Failed, s => { s.Before = OuroUpdateBefore.Checking; s.Message = "You're offline."; s.CheckPressed += (_, _) => { }; }), "failed-check"),
            (Surface("failed-install", OuroUpdateState.Failed, s => { s.Before = OuroUpdateBefore.Installing; s.Version = "1.4"; s.CheckPressed += (_, _) => { }; }), "failed-install"),
            (Surface("failed-unknown", OuroUpdateState.Failed, s => s.CheckPressed += (_, _) => { }), "failed-unknown"),
            (Surface("go-back", OuroUpdateState.Current, s => { s.Current = "1.4"; s.BackVersion = "1.3"; s.CheckPressed += (_, _) => { }; s.GoBackPressed += (_, _) => { }; s.OpenReleasePressed += (_, _) => { }; }), "go-back"),
            (Surface("prominent-available", OuroUpdateState.UpdateAvailable, s => { s.Current = "1.3"; s.Version = "1.4"; s.WhatsNew = "Search finds a chat by what was said in it."; s.WhatsNewVersion = "1.4"; s.Presentation = OuroUpdatePresentation.Prominent; s.DownloadPressed += (_, _) => { }; }), "prominent-available"),
            (Surface("prominent-installing", OuroUpdateState.Installing, s => { s.Current = "1.3"; s.Version = "1.4"; s.Progress = 0.4; s.Presentation = OuroUpdatePresentation.Prominent; }), "prominent-installing"),
            (Surface("prominent-failed", OuroUpdateState.Failed, s => { s.Before = OuroUpdateBefore.Checking; s.Message = "You're offline."; s.Presentation = OuroUpdatePresentation.Prominent; s.CheckPressed += (_, _) => { }; }), "prominent-failed"),
            // Not a spec case: a window's surface in a host wider than it grows.
            (Surface("window", OuroUpdateState.Current, s => { s.Current = "1.4"; s.BackVersion = "1.3"; s.Presentation = OuroUpdatePresentation.Window; s.CheckPressed += (_, _) => { }; s.GoBackPressed += (_, _) => { }; s.OpenReleasePressed += (_, _) => { }; }), "window"),
            (Surface("available", OuroUpdateState.UpdateAvailable, s => { s.Current = "1.3"; s.Version = "1.4"; s.WhatsNew = "Search finds a chat by what was said in it."; s.WhatsNewVersion = "1.4"; s.DownloadPressed += (_, _) => { }; }), "available"),
        };
        // As many to a page as fit the window at large text; the window's surface has the whole width.
        string[] ids = page switch
        {
            1 => ["not-checked", "checking", "current", "prominent-checking"],
            2 => ["installing", "installing-unknown", "ready"],
            3 => ["unavailable", "failed-check", "failed-install", "failed-unknown"],
            4 => ["go-back", "prominent-available", "prominent-installing", "prominent-failed"],
            5 => ["window"],
            _ => ["available", "installed"],
        };
        var shown = ids.Select(id => cases.Single(c => c.Id == id)).ToArray();
        var grid = new Grid { ColumnSpacing = 24, RowSpacing = 24, MinWidth = 800, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() }, RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } } };
        for (var i = 0; i < shown.Length; i++)
        {
            Grid.SetColumn(shown[i].Surface, i % 2);
            Grid.SetColumnSpan(shown[i].Surface, page == 5 ? 2 : 1);
            Grid.SetRow(shown[i].Surface, i / 2);
            shown[i].Surface.VerticalAlignment = VerticalAlignment.Top;
            grid.Children.Add(shown[i].Surface);
        }
        return Id(new OuroCard { Title = $"Updates {page}", Description = "Update status, progress and presentations", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = grid }, $"card.updates-{page}");
    }

    /// <summary>The gallery's sixth page: Field, Select and Switch, in core's spec cases.</summary>
    private static OuroCard Forms()
    {
        T Id<T>(T e, string id) where T : FrameworkElement
        {
            AutomationProperties.SetAutomationId(e, id);
            return e;
        }
        var switches = Column(4,
            Id(new OuroSwitch { Label = "Wi-Fi", IsOn = true }, "gallery.switch.wifi"),
            Id(new OuroSwitch { Label = "Nightly backups", Description = "At 2 a.m.", IsRequired = true }, "gallery.switch.backups"));
        var courses = new[] { new OuroSelectOption("starter", "Starter"), new OuroSelectOption("main", "Main") };
        var selects = Column(12,
            Id(new OuroSelect { Label = "Course", Placeholder = "Choose a course", IsRequired = true, Options = courses }, "gallery.select.course"),
            Id(new OuroSelect { Label = "Course", Value = "main", Error = "Main is full.", Options = courses }, "gallery.select.chosen-with-error"));
        var fields = Column(12,
            new OuroField { Label = "Email", IsRequired = true, Description = "We never share it.", Content = Id(new TextBox(), "gallery.field.email") },
            new OuroField { Label = "Email", Error = "Enter an email address.", Content = Id(new TextBox(), "gallery.field.with-error") });
        return Id(new OuroCard { Title = "Forms", Description = "Field, select and switch", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = Column(16, fields, selects, switches) }, "card.forms");
    }

    // The normal gallery has only one tab stop. Give the NVDA fixture somewhere to Tab from.
    private static StackPanel RingTab(TextBlock status)
    {
        var start = new OuroButton { Label = "Start", HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(start, "start");
        return Column(16, start, Ring(), status);
    }

    /// <summary>The ring page: a Ring that picks a size, which tools/ring.ps1 turns by touch, by key and through UI Automation.</summary>
    private static OuroCard Ring()
    {
        var sizes = new[] { "XS", "S", "M", "L", "XL", "XXL" }.Select(s => new OuroRingItem(s.ToLowerInvariant(), s)).ToList();
        var ring = new OuroRing { Label = "Size", Items = sizes, Value = "m" };
        AutomationProperties.SetAutomationId(ring, "gallery.ring.size");
        var chosen = new TextBlock { Text = "Size M" };
        AutomationProperties.SetAutomationId(chosen, "gallery.ring.chosen");
        ring.Changed += (_, value) => chosen.Text = $"Size {sizes.First(s => s.Value == value).Label}";
        var card = new OuroCard { Title = "Ring", Description = "Turn it, tap a size, or use the arrow keys. A preview.", Variant = OuroFrame.Plain, Density = OuroDensity.Small, Content = Column(16, ring, chosen) };
        AutomationProperties.SetAutomationId(card, "card.ring");
        return card;
    }

    /// <summary>
    /// The screen page: a refreshable Screen.Page, with controls drawn by OuroScreen and no scrolling around that of its own.
    /// tools/screen.ps1 presses it by touch, key and UI Automation. Delayed answers let that script check that an in-flight
    /// refresh cannot start twice and that a row keeps its place when new content arrives.
    /// </summary>
    /// <param name="plain">A page that fits its window, in the theme's colours: it has no fill of its own and three rows.</param>
    private OuroScreen Screen(bool plain)
    {
        static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
            new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };
        var count = 3;
        var sent = false;
        var refreshing = false;
        var refreshes = 0;
        var said = "Nothing pressed yet.";
        var catalog = OuroScreenRules.Catalog();
        var shop = OuroComposedCatalog.Load(Embedded("catalog.json"));
        var holding = shop with { Components = new Dictionary<string, OuroComponentSpec>(shop.Components) { ["Screen.Button"] = OuroScreenRules.Components["Screen.Button"].Spec } };
        var agent = new OuroComposedSurface();
        var refused = agent.Show(holding, Node("card", "Card", new JsonObject(), Node("delete", "Screen.Button", new JsonObject { ["label"] = "Delete 3 photos" })));
        JsonObject Page(JsonNode[] children)
        {
            var props = new JsonObject
            {
                ["title"] = "Holiday photos", ["refreshable"] = true, ["refreshing"] = refreshing,
                ["refreshLabel"] = "Find new photos", ["refreshingLabel"] = "Finding new photos",
            };
            if (!plain) props["fill"] = "#6b3f1d";
            return Node("photos", "Screen.Page", props, children);
        }
        // New photos go in above the others, inside the same list, so a person halfway down has content added above them that isn't the page's own child.
        JsonNode Rows(int rows) => Node("rows", "Stack", new JsonObject(), [
            ..Enumerable.Range(1, refreshes).Reverse().Select(i => Node($"new-{i}", "Text", new JsonObject { ["text"] = "New photo added just now" })),
            ..Enumerable.Range(1, rows).Select(i => Node($"row-{i}", "Text", new JsonObject { ["text"] = $"Photo {i}: a bright day by the sea" })),
        ]);
        JsonObject Tree() => plain ? Page([Node("status", "Text", new JsonObject { ["text"] = said }), Rows(3)]) : Page([
            Node("count", "Text", new JsonObject { ["text"] = count > 0 ? $"{count} photos selected" : "No photos selected", ["tone"] = "muted" }),
            Node("actions", "Stack", new JsonObject { ["direction"] = "horizontal", ["gap"] = "small" },
                Node("send", "Screen.Button", new JsonObject { ["label"] = sent ? "Sent" : $"Send {count} photos", ["disabled"] = sent || count == 0 }),
                Node("all", "Screen.Button", new JsonObject { ["label"] = "Select all", ["tone"] = "secondary", ["variant"] = "outline" }),
                Node("delete", "Screen.Button", new JsonObject { ["label"] = count > 0 ? $"Delete {count} photos" : "Delete photos", ["tone"] = "destructive", ["variant"] = "soft", ["exact"] = true, ["disabled"] = count == 0 })),
            Node("status", "Text", new JsonObject { ["text"] = said }),
            Node("agent-refused", "Text", new JsonObject { ["text"] = $"An agent's card with a Screen.Button: {string.Join("; ", refused.Select(p => p.Message))}" }),
            Node("refresh-count", "Text", new JsonObject { ["text"] = $"{refreshes} refreshes" }),
            Rows(40),
        ]);
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        screen.OnEvent = async e =>
        {
            var how = e.Origin switch { OuroPressOrigin.Pointer => "pointer", OuroPressOrigin.Keyboard => "keyboard", OuroPressOrigin.AssistiveTechnology => "assistive technology", _ => "a program" };
            said = $"{(said == "Nothing pressed yet." ? "" : said + " ")}{e.Id} pressed, by {how}.";
            if (e.Id == "photos")
            {
                refreshes++;
                refreshing = true;
                screen.Show(catalog, Tree());
                await Task.Delay(1000);
                count++;
                refreshing = false;
            }
            else
            {
                await Task.Delay(1000);
                if (e.Id == "send") sent = true;
                else if (e.Id == "all") count = 5;
                else if (e.Id == "delete") count = 0;
            }
            screen.Show(catalog, Tree());
        };
        if (screen.Show(catalog, Tree()) is { Count: > 0 } problems) said = $"The screen doesn't validate: {string.Join("; ", problems)}";
        if (refused.Count == 0) said = "The agent's card unexpectedly accepted Screen.Button.";
        return screen;
    }

    /// <summary>The pages with a footer, which tools/footer.ps1 uses by touch, wheel and key: a long list that can be refreshed, and a step of a first run, which has no bar.</summary>
    private static OuroScreen Footed(bool firstRun)
    {
        static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
            new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };
        var said = "Nothing pressed yet.";
        var catalog = OuroScreenRules.Catalog();
        JsonObject Tree()
        {
            JsonNode[] rest = firstRun
                ?
                [
                    Node("heading", "Heading", new JsonObject { ["text"] = "One last thing", ["level"] = 1 }),
                    Node("why", "Text", new JsonObject { ["text"] = "Ouro Shop can remind you when something on your list is running out." }),
                    Node("status", "Text", new JsonObject { ["text"] = said, ["tone"] = "muted" }),
                ]
                :
                [
                    Node("status", "Text", new JsonObject { ["text"] = said }),
                    Node("more", "Screen.Button", new JsonObject { ["label"] = "Show done", ["tone"] = "secondary", ["variant"] = "outline" }),
                    .. Enumerable.Range(1, 20).Select(i => Node($"row-{i}", "Text", new JsonObject { ["text"] = $"Reminder {i}: buy more lemons" })),
                ];
            return Node("reminders", "Screen.Page", new JsonObject
            {
                ["title"] = "Reminders", ["hideTitle"] = firstRun, ["refreshable"] = !firstRun, ["footer"] = new JsonArray("go", "not-now", "later"),
            },
            [
                // Before the rest, so it is the page's footer that puts them at the bottom, not their place here.
                Node("go", "Screen.Button", new JsonObject { ["label"] = "Turn on reminders" }),
                Node("not-now", "Screen.Button", new JsonObject { ["label"] = "Not now", ["tone"] = "secondary", ["variant"] = "outline" }),
                Node("later", "Text", new JsonObject { ["text"] = "You can change this later in Settings.", ["tone"] = "muted" }),
                .. rest,
            ]);
        }
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        screen.OnEvent = e =>
        {
            said = $"{(said == "Nothing pressed yet." ? "" : said + " ")}{e.Id} {(e.Event == "refresh" ? "refreshed" : "pressed")}.";
            screen.Show(catalog, Tree());
            return Task.CompletedTask;
        };
        if (screen.Show(catalog, Tree()) is { Count: > 0 } problems) throw new InvalidOperationException($"The screen doesn't validate: {string.Join("; ", problems)}");
        return screen;
    }

    /// <summary>The list and a recipe as two pages, which tools/two-pages.ps1 takes pictures of with room for one, for two, and around a fold.</summary>
    private static OuroScreen TwoPages(string? fold)
    {
        static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
            new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };
        var said = "Nothing pressed yet.";
        var catalog = OuroScreenRules.Catalog();
        JsonObject Tree() => Node("both", "Screen.TwoPages", new JsonObject { ["main"] = "list" },
            Node("list", "Screen.Page", new JsonObject { ["title"] = "Shopping list", ["refreshable"] = true, ["footer"] = new JsonArray("add") },
            [
                Node("status", "Text", new JsonObject { ["text"] = said, ["tone"] = "muted" }),
                .. new[] { "Lemons", "Orzo", "Frozen peas", "Parmesan", "Mint", "Olive oil" }.Select((name, i) => Node($"item-{i}", "Text", new JsonObject { ["text"] = name })),
                Node("add", "Screen.Button", new JsonObject { ["label"] = "Add an item" }),
            ]),
            Node("recipe", "Screen.Page", new JsonObject { ["title"] = "Lemon orzo with peas" },
                Node("why", "Text", new JsonObject { ["text"] = "Bright, quick and made in one pot.", ["tone"] = "muted" }),
                Node("step-1", "Text", new JsonObject { ["text"] = "1. Toast the orzo in olive oil until it smells nutty." }),
                Node("step-2", "Text", new JsonObject { ["text"] = "2. Add hot water and simmer for eight minutes, stirring now and then." }),
                Node("step-3", "Text", new JsonObject { ["text"] = "3. Stir in the peas, the lemon and the cheese. Tear the mint over it." }),
                Node("cook", "Screen.Button", new JsonObject { ["label"] = "Start cooking", ["tone"] = "secondary", ["variant"] = "outline" })));
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        screen.OnEvent = e =>
        {
            said = $"{(said == "Nothing pressed yet." ? "" : said + " ")}{e.Id} {(e.Event == "refresh" ? "refreshed" : "pressed")}.";
            screen.Show(catalog, Tree());
            return Task.CompletedTask;
        };
        if (screen.Show(catalog, Tree()) is { Count: > 0 } problems) throw new InvalidOperationException($"The screen doesn't validate: {string.Join("; ", problems)}");
        // The machine CI runs on has no fold, and Windows says nothing about one.
        if (fold is not null)
            screen.SizeChanged += (_, size) =>
            {
                var middle = (fold == "upright" ? size.NewSize.Width : size.NewSize.Height) / 2;
                TwoPagesCheck.Fold(screen, new(fold == "upright", middle, middle, true));
            };
        return screen;
    }

    // The rows aren't pressable: this sample has nothing to open, and a row that can be pressed is inset for its highlight.
    private static OuroItem Item(ShoppingItem item)
    {
        var badge = item.Id switch
        {
            "item_1" => new OuroBadge { Text = "Vegan", Tone = OuroTone.Success, Variant = OuroVariant.Soft },
            "item_2" => new OuroBadge { Text = "12", Tone = OuroTone.Secondary },
            "item_3" => new OuroBadge { Text = "Low", Tone = OuroTone.Warning, Variant = OuroVariant.Outline },
            _ => null,
        };
        var row = new OuroItem { Title = item.Name, Description = item.Detail, MediaSize = OuroMediaSize.Icon, Media = new FontIcon { Glyph = "\uE719", FontSize = 18 }, Actions = badge };
        AutomationProperties.SetAutomationId(row, "item." + item.Id);
        return row;
    }

    private static StackPanel Row(double spacing) => new() { Orientation = Orientation.Horizontal, Spacing = spacing };

    private static StackPanel Column(double spacing, params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = spacing };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
}
