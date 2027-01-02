// The page the keyboard and same-tree checks read (--page cases): every case of the spec of every component the kit ships, in
// core's own words, one under another. Each case sits in a group with the automation id case.<component>.<case>; a dialog, a sheet or a
// confirm dialog opens from its button, open.<component>.<case>, and carries the id itself. A slot the spec's focusOrder lists holds a button
// with the id slot.<slot>. The line at the top, case.events, says every event a control raised, so a check hears what the app hears; it is
// never empty, so a check that reads nothing there knows it didn't read the page (#128).
// Below the cases are the lists, panels and long contents a case has no room for, extra.<component>.<what>. tools/walk reads all of it.
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Text.Json.Nodes;
using Ouro.Actions;
using Ouro.UI.Windows;
using OuroShop.Actions;

namespace OuroShop;

/// <summary>One spec case: a group to UI Automation, so its tree reads by itself.</summary>
internal sealed partial class CaseFrame : UserControl
{
    public CaseFrame(string id, UIElement content)
    {
        IsTabStop = false;
        Content = content;
        AutomationProperties.SetAutomationId(this, id);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}

/// <summary>Every spec case on one page.</summary>
internal sealed class SpecCases
{
    private readonly Grid host = new();
    private readonly StackPanel page = new() { Spacing = 24, Padding = new Thickness(32), MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock events = new() { TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, Text = "0 page: no events yet" };
    private readonly List<string> heard = [];

    public static Grid Page(Brush background)
    {
        var cases = new SpecCases();
        cases.host.Background = background;
        cases.host.Children.Add(Id(new ScrollViewer { Content = cases.page, IsTabStop = false }, "cases.viewport"));
        return cases.host;
    }

    private SpecCases()
    {
        AutomationProperties.SetAutomationId(events, "case.events");
        page.Children.Add(events);
        page.Children.Add(Id(new OuroButton { Label = "Start" }, "start"));
        Buttons();
        Words();
        Pages();
        TwoPages();
        Centered();
        Fields();
        Navigation();
        Lists();
        Chat();
        Tables();
        UpdateSurfaces();
        Panels();
        // Under everything, so the last case has a stop after it as well as before it.
        page.Children.Add(Id(new OuroButton { Label = "End" }, "end"));
    }

    private static T Id<T>(T e, string id) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(e, id);
        return e;
    }

    /// <summary>Writes an event on the events line: its number, the case it came from and what it carried.</summary>
    private void Hear(string at, string what)
    {
        heard.Add($"{heard.Count + 1} {at}: {what}");
        events.Text = string.Join("\n", heard.TakeLast(12));
    }

    /// <summary>What the app puts in a slot the spec's focusOrder lists: one button.</summary>
    private static OuroButton Slot(string slot, string words) => Id(new OuroButton { Label = words, Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left }, $"slot.{slot}");

    private static TextBlock Text(string words) => new() { Text = words, TextWrapping = TextWrapping.Wrap };

    private void Case(string component, string id, UIElement control) => page.Children.Add(new CaseFrame($"case.{component}.{id}", control));

    private void Extra(string component, string id, UIElement control) => page.Children.Add(new CaseFrame($"extra.{component}.{id}", control));

    private void Buttons()
    {
        OuroButton Button(string id, OuroButton b)
        {
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Click += (_, _) => Hear($"button.{id}", "press");
            return b;
        }
        Case("button", "action-write", Button("action-write", new() { Action = OuroActions.Catalog.Find("add_shopping_list_item"), Tone = OuroTone.Primary }));
        Case("button", "action-person-only", Button("action-person-only", new() { Action = OuroActions.Catalog.Find("place_grocery_order"), Tone = OuroTone.Secondary, Variant = OuroVariant.Soft }));
        Case("button", "destructive-outline", Button("destructive-outline", new() { Label = "Delete list", Tone = OuroTone.Destructive, Variant = OuroVariant.Outline }));
        // Its action is running: a screen reader can still put focus on it, hears it is unavailable, and can't press it.
        Extra("button", "busy", Button("busy", new() { Label = "Save changes", IsBusy = true }));
    }

    private void Words()
    {
        Case("badge", "soft-success", new OuroBadge { Text = "Vegan", Tone = OuroTone.Success, Variant = OuroVariant.Soft, HorizontalAlignment = HorizontalAlignment.Left });
        Case("badge", "solid-count", new OuroBadge { Text = "3", Tone = OuroTone.Destructive, HorizontalAlignment = HorizontalAlignment.Left });
        var pantry = new StackPanel { Spacing = 8, Children = { Text("Flour, rice, black beans."), Slot("content", "See everything") } };
        Case("card", "titled-with-action", new OuroCard { Title = "Pantry", Description = "What you have on hand", Action = new OuroButton { Label = "Edit", Tone = OuroTone.Secondary, Variant = OuroVariant.Outline }, Content = pantry });
        Case("page-header", "recipe", new OuroPageHeader { Title = "Lemon orzo with peas", Eyebrow = "Weeknight", Description = "Bright, quick and made in one pot.", Actions = new[] { new OuroButton { Label = "Cook" } } });
        Case("separator", "or", new OuroSeparator { Label = "or" });
        Case("description-list", "recipe", new OuroDescriptionList { Items = new OuroDescriptionItem[] { new("Prep time", "20 minutes"), new("Serves", "6") } });
        var ribs = new OuroItem { Title = "Braised short ribs", Description = "3 hours, serves six", MediaSize = OuroMediaSize.Icon, Media = new FontIcon { Glyph = "\uECAD", FontSize = 18 }, Actions = new OuroBadge { Text = "New" } };
        ribs.Click += (_, _) => Hear("item.pressable-with-badge", "press");
        Case("item", "pressable-with-badge", ribs);
        Case("item", "static-row", new OuroItem { Title = "Lemon orzo", Description = "25 minutes" });
        var acting = new OuroButton { Label = "Cook" };
        acting.Click += (_, _) => Hear("item.actions", "action");
        var soup = new OuroItem { Title = "Miso soup", Actions = acting };
        soup.Click += (_, _) => Hear("item.actions", "press");
        Extra("item", "actions", soup);
        OuroItem Row(string title) => new() { Title = title };
        Case("item-group", "divided-three-rows", new OuroItemGroup { Label = "Recipes", Items = new FrameworkElement[] { Row("Braised short ribs"), Row("Lemon orzo"), Row("Miso soup") } });
        var changes = new OuroItemGroup { Label = "A list that changes" };
        OuroItem Acting(string title, Func<OuroItem, IEnumerable<FrameworkElement>> press)
        {
            var row = Row(title);
            row.Click += (_, _) => changes.Items = press(row).ToArray();
            return row;
        }

        changes.Items = new FrameworkElement[]
        {
            Acting("Add a recipe", _ => changes.Items.Append(Acting("Untitled recipe", _ => changes.Items))), Acting("Move to the top", row => changes.Items.Where(i => i != row).Prepend(row)),
            Acting("Remove this row", row => changes.Items.Where(i => i != row)), Acting("Miso soup", _ => changes.Items),
        };
        Extra("item-group", "changes", changes);
        Case("item-group", "empty-message", new OuroItemGroup { Label = "Recipes", Empty = "No recipes yet" });
        Case("item-group", "loading", new OuroItemGroup { Label = "Recipes", Empty = "No recipes yet", IsLoading = true });
    }

    private void Pages()
    {
        static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
            new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };

        OuroScreen Make(string id, string title, bool refreshable, bool refreshing, string? fill, string layout, string? refreshLabel, JsonNode[] content, string[]? footer = null, bool hideTitle = false)
        {
            var catalog = OuroScreenRules.Catalog();
            var screen = new OuroScreen { Width = 600, Height = 300 };
            var busy = refreshing;
            JsonObject Tree()
            {
                var props = new JsonObject
                {
                    ["title"] = title,
                    ["refreshable"] = refreshable,
                    ["refreshing"] = busy,
                    ["layout"] = layout,
                };
                if (hideTitle) props["hideTitle"] = true;
                if (footer is not null) props["footer"] = new JsonArray([.. footer.Select(f => (JsonNode)f)]);
                if (fill is not null) props["fill"] = fill;
                if (refreshLabel is not null) props["refreshLabel"] = refreshLabel;
                return Node(id, "Screen.Page", props, [..content.Select(n => n.DeepClone())]);
            }
            screen.OnEvent = async e =>
            {
                Hear($"page.{id}", e.Event);
                if (e.Id != id || e.Event != "refresh") return;
                busy = true;
                screen.Show(catalog, Tree());
                await Task.Delay(100);
                busy = false;
                screen.Show(catalog, Tree());
            };
            screen.Show(catalog, Tree());
            return screen;
        }

        Case("page", "plain", Make("plain", "Settings", false, false, null, "inset", null, [
            Node("words", "Text", new JsonObject { ["text"] = "Dark at night" }),
            Node("content", "Screen.Button", new JsonObject { ["label"] = "Open settings" })]));
        Case("page", "button-keeps-its-width", Make("button-keeps-its-width", "Album", false, false, null, "inset", null, [
            Node("content", "Screen.Button", new JsonObject { ["label"] = "Share" })]));
        Case("page", "own-colour-refreshable", Make("own-colour-refreshable", "The Toilet", true, false, "#6b3f1d", "edge", "Look for new ones", [
            Node("maya", "Text", new JsonObject { ["text"] = "Maya" }),
            Node("leo", "Text", new JsonObject { ["text"] = "Leo" }),
            Node("content", "Screen.Button", new JsonObject { ["label"] = "See photos" })]));
        Case("page", "refreshing", Make("refreshing", "Orders", true, true, null, "inset", null, [
            Node("lemons", "Text", new JsonObject { ["text"] = "Lemons" }),
            Node("content", "Screen.Button", new JsonObject { ["label"] = "Open orders" })]));
        // A page the app answers: more adds to it once, and what it names is shown again each time it is asked for.
        OuroScreen Answers(string id, JsonObject props, JsonNode[] content, JsonNode[]? adds = null, string shows = "")
        {
            var catalog = OuroScreenRules.Catalog();
            var screen = new OuroScreen { Width = 600, Height = 300 };
            var rows = content.ToList();
            void Draw() => screen.Show(catalog, Node(id, "Screen.Page", (JsonObject)props.DeepClone(), [.. rows.Select(r => r.DeepClone())]));
            screen.OnEvent = async e =>
            {
                Hear($"page.{id}", e.Event);
                if (e.Event is "press" or "submit" && shows.Length > 0) props["show"] = shows;
                if (e.Event == "shown") props.Remove("show");
                if (e.Event == "more")
                {
                    props["more"] = "loading";
                    Draw();
                    await Task.Delay(100);
                    rows.AddRange(adds ?? []);
                    adds = null;
                    props["more"] = "press";
                }
                Draw();
            };
            Draw();
            return screen;
        }
        JsonObject Line(string id, string words) => Node(id, "Text", new JsonObject { ["text"] = words });
        JsonObject Button(string id, string label) => Node(id, "Screen.Button", new JsonObject { ["label"] = label });

        Case("page", "more-to-press-for", Answers("more-to-press-for", new() { ["title"] = "Orders", ["more"] = "press" },
            [Line("lemons", "Lemons"), Button("content", "Open lemons")], adds: [Line("limes", "Limes"), Button("limes-open", "Open limes")]));
        Case("page", "loading-more", Answers("loading-more", new() { ["title"] = "Orders", ["more"] = "loading", ["moreLabel"] = "Older orders", ["loadingMoreLabel"] = "Looking for older orders" },
            [Line("lemons", "Lemons"), Button("content", "Open lemons")]));
        Case("page", "shows-one", Answers("shows-one", new() { ["title"] = "Orders", ["layout"] = "edge", ["show"] = "limes" },
            [Line("lemons", "Lemons"), Line("limes", "Limes"), Button("content", "Find limes")], shows: "limes"));
        Case("page", "footer-stays", Make("footer-stays", "Flavour of the week", false, false, null, "inset", null, [
            Node("lemon", "Text", new JsonObject { ["text"] = "Lemon" }),
            Node("lime", "Text", new JsonObject { ["text"] = "Lime" }),
            Node("mint", "Text", new JsonObject { ["text"] = "Mint" }),
            Node("content", "Screen.Button", new JsonObject { ["label"] = "Choose mint" }),
            Node("footer", "Screen.Button", new JsonObject { ["label"] = "Order" })], footer: ["footer"]));
        Case("page", "no-bar-with-footer", Make("no-bar-with-footer", "Reminders", false, false, null, "inset", null, [
            Node("heading", "Heading", new JsonObject { ["text"] = "One last thing", ["level"] = 1 }),
            Node("content", "Screen.Button", new JsonObject { ["label"] = "Set it up" }),
            Node("footer", "Screen.Button", new JsonObject { ["label"] = "Not now", ["tone"] = "secondary", ["variant"] = "outline" }),
            Node("note", "Text", new JsonObject { ["text"] = "You can do it later in Settings" })], footer: ["footer", "note"], hideTitle: true));
        Case("page", "footer-after-more", Answers("footer-after-more", new() { ["title"] = "Orders", ["more"] = "press", ["footer"] = new JsonArray("footer") },
            [Line("lemons", "Lemons"), Button("content", "Open lemons"), Button("footer", "New order")]));
        Extra("page", "shows-while-typing", Answers("shows-while-typing", new() { ["title"] = "Orders" },
            [Node("find", "Screen.TextField", new JsonObject { ["label"] = "Find an order" }), Line("limes", "Limes")], shows: "limes"));
        Extra("page", "scrolling", Make("scrolling", "Long page", false, false, null, "inset", null,
            [..Enumerable.Range(1, 20).Select(i => Node($"long-{i}", "Text", new JsonObject { ["text"] = $"Long page row {i}" }))]));
    }

    private void TwoPages()
    {
        static JsonObject Page(string id, string title, string button) => new()
        {
            ["id"] = id, ["component"] = "Screen.Page", ["props"] = new JsonObject { ["title"] = title },
            ["children"] = new JsonArray(new JsonObject { ["id"] = $"{id}-button", ["component"] = "Screen.Button", ["props"] = new JsonObject { ["label"] = button }, ["children"] = new JsonArray() }),
        };
        // In the room each case's words give it, as far as this page is wide.
        void Both(string id, string main, string? top, double width, double height, OuroFold? fold)
        {
            var screen = new OuroScreen { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left };
            var props = new JsonObject { ["main"] = main };
            if (top is not null) props["top"] = top;
            screen.Show(OuroScreenRules.Catalog(), new JsonObject
            {
                ["id"] = "both", ["component"] = "Screen.TwoPages", ["props"] = props,
                ["children"] = new JsonArray(Page("wheel", "Drop", "Drop it"), Page("feed", "The Toilet", "Share")),
            });
            if (fold is not null) screen.Loaded += (_, _) => TwoPagesCheck.Fold(screen, fold);
            Case("two-pages", id, screen);
        }
        Both("one-page", "wheel", null, 390, 300, null);
        Both("side-by-side", "wheel", null, 620, 300, new(true, 310, 310, false));
        Both("above-and-below", "wheel", "feed", 620, 600, new(false, 300, 300, true));
        Both("second-is-main", "feed", null, 620, 300, new(true, 310, 310, false));
    }

    private void Centered()
    {
        // As wide as the phone the cases' words are about.
        void Group(string id, JsonObject props, params JsonNode[] held)
        {
            var screen = CenteredGallery.Screen();
            (screen.Width, screen.HorizontalAlignment) = (320, HorizontalAlignment.Left);
            if (id == "read-from-the-right") (screen.FlowDirection, screen.Language) = (FlowDirection.RightToLeft, "ar");
            if (screen.Show(CenteredGallery.Catalog, CenteredGallery.Node("intro", "Screen.Centered", props, held)) is { Count: > 0 } problems) throw new InvalidOperationException(string.Join("; ", problems));
            Case("centered", id, screen);
        }
        var question = "How would you like to be reminded to cook dinner?";
        Group("welcome", new(), CenteredGallery.Hand("A waving hand"), CenteredGallery.Title("Welcome"), CenteredGallery.Words("words", "Cook with what you have."), CenteredGallery.Later("Not now"));
        Group("title-on-two-lines", new(), CenteredGallery.Title(question));
        Group("largest-text", new(), CenteredGallery.Title(question), CenteredGallery.Words("words", "You can change this later in Settings."), CenteredGallery.Later("Not now"));
        Group("read-from-the-right", new(), CenteredGallery.Title("أهلاً بك في المطبخ"), CenteredGallery.Words("words", "اطبخ بما لديك في البيت."), CenteredGallery.Later("ليس الآن"));
        Group("close-together", new() { ["gap"] = "small" }, CenteredGallery.Title("Welcome"), CenteredGallery.Words("words", "Cook with what you have."));
    }

    private void Fields()
    {
        OuroTextField Field(string id, OuroTextField f)
        {
            f.TextChanged += (_, text) => Hear($"text-field.{id}", $"change {text}");
            f.Submitted += (_, text) => Hear($"text-field.{id}", $"submit {text}");
            return f;
        }
        Case("text-field", "email-with-description", Field("email-with-description", new() { Label = "Email", Type = OuroTextFieldType.Email, IsRequired = true, Description = "We send your recipes here." }));
        Case("text-field", "password", Field("password", new() { Label = "Password", Type = OuroTextFieldType.Password, Text = "lemon-orzo" }));
        Case("text-field", "with-error", Field("with-error", new() { Label = "Recipe title", Error = "Give the recipe a title." }));
        OuroOtpField Code(string id, OuroOtpField f)
        {
            f.TextChanged += (_, text) => Hear($"otp-field.{id}", $"change {text}");
            f.GotFocus += (_, _) => Hear($"otp-field.{id}", "press");
            return f;
        }
        Case("otp-field", "sent-to-a-phone", Code("sent-to-a-phone", new() { Label = "Six-digit code", Description = "We texted it to (555) 010-0123." }));
        Case("otp-field", "wrong-code", Code("wrong-code", new() { Label = "Six-digit code", Value = "123456", Error = "That code isn't right." }));
        Case("otp-field", "required", Code("required", new() { Label = "Sign-in code", IsRequired = true }));
        Case("otp-field", "being-checked", Code("being-checked", new() { Label = "Six-digit code", Value = "123456", IsEnabled = false }));
        Extra("text-field", "clearable", Field("clearable", new() { Label = "Search recipes", Type = OuroTextFieldType.Search, Text = "orzo", IsClearable = true }));
        OuroCheckbox Check(string id, OuroCheckbox c)
        {
            c.Checked += (_, _) => Hear($"checkbox.{id}", "change checked");
            c.Unchecked += (_, _) => Hear($"checkbox.{id}", "change unchecked");
            return c;
        }
        Case("checkbox", "terms", Check("terms", new() { Label = "I agree to the terms", IsRequired = true }));
        Case("checkbox", "mixed", Check("mixed", new() { Label = "Whole basket", IsChecked = null }));
        OuroSwitch Turn(string id, OuroSwitch s)
        {
            s.Checked += (_, _) => Hear($"switch.{id}", "change on");
            s.Unchecked += (_, _) => Hear($"switch.{id}", "change off");
            return s;
        }
        Case("switch", "wifi", Turn("wifi", new() { Label = "Wi-Fi", IsOn = true }));
        Case("switch", "backups", Turn("backups", new() { Label = "Nightly backups", Description = "At 2 a.m.", IsRequired = true }));
        var courses = new[] { new OuroSelectOption("starter", "Starter"), new OuroSelectOption("main", "Main") };
        OuroSelect Choose(string id, OuroSelect s)
        {
            s.Options = courses;
            s.Changed += (_, value) => Hear($"select.{id}", $"change {value}");
            return s;
        }
        Case("select", "course", Choose("course", new() { Label = "Course", Placeholder = "Choose a course", IsRequired = true }));
        Case("select", "chosen-with-error", Choose("chosen-with-error", new() { Label = "Course", Value = "main", Error = "Main is full." }));
        Case("field", "email", new OuroField { Label = "Email", IsRequired = true, Description = "We never share it.", Content = new TextBox() });
        Case("field", "with-error", new OuroField { Label = "Email", Error = "Enter an email address.", Content = new TextBox() });
    }

    private void Navigation()
    {
        OuroTabs Tabs(string id, OuroTabs t)
        {
            t.Pressed += (_, value) => Hear($"tabs.{id}", $"press {value}");
            t.Changed += (_, value) => Hear($"tabs.{id}", $"change {value}");
            return t;
        }
        Case("tabs", "recipe-sections", Tabs("recipe-sections", new() { Label = "Recipe", Value = "ingredients", Items = new OuroTabItem[] { new("ingredients", "Ingredients"), new("method", "Method") }, Content = Slot("panel", "The ingredient list") }));
        Case("tabs", "vertical-with-disabled", Tabs("vertical-with-disabled", new() { Label = "Settings", Value = "profile", Vertical = true, Items = new OuroTabItem[] { new("profile", "Profile"), new("billing", "Billing", Disabled: true) } }));
        Extra("tabs", "vertical", Tabs("vertical", new() { Label = "Account", Value = "profile", Vertical = true, Items = new OuroTabItem[] { new("profile", "Profile"), new("billing", "Billing", Disabled: true), new("privacy", "Privacy") } }));
        OuroTabBar Bar(string id, OuroTabBar b)
        {
            b.Width = 320;
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Pressed += (_, label) => Hear($"tab-bar.{id}", $"press {label}");
            return b;
        }
        Case("tab-bar", "main-with-search", Bar("main-with-search", new() { Label = "Main", Current = "Recipes", Items = new OuroTabBarItem[] { new("Home", "\uE80F"), new("Recipes", "\uE8F1"), new("Shopping", "\uE719") }, Accessory = new("Search", "\uE721") }));
        Case("tab-bar", "two-tabs", Bar("two-tabs", new() { Label = "Main", Current = "Home", Items = new OuroTabBarItem[] { new("Home", "\uE80F"), new("Settings", "\uE713") } }));
        OuroSidebar Side(string id, OuroSidebar s)
        {
            s.HorizontalAlignment = HorizontalAlignment.Left;
            s.Pressed += (_, label) => Hear($"sidebar.{id}", $"press {label}");
            return s;
        }
        Case("sidebar", "sections-and-badge", Side("sections-and-badge", new()
        {
            Label = "Main", Current = "Recipes", Header = Slot("header", "Spoonjoy"),
            Sections = new OuroSidebarSection[] { new("", new OuroSidebarItem[] { new("Recipes", "\uE8F1"), new("Inbox", "\uE715", "12") }), new("Library", new OuroSidebarItem[] { new("Cookbooks", "\uE82D") }) },
        }));
        Case("sidebar", "collapsed-rail", Side("collapsed-rail", new()
        {
            Label = "Main", Current = "Recipes", Collapsed = true,
            Sections = new OuroSidebarSection[] { new("", new OuroSidebarItem[] { new("Recipes", "\uE8F1"), new("Cookbooks", "\uE82D") }) },
        }));
        Extra("sidebar", "group", Side("group", new()
        {
            Label = "Kitchen", Current = "Pantry",
            Sections = new OuroSidebarSection[] { new("", new OuroSidebarItem[] { new("Pantry", "\uE8F1"), new("Shopping", "\uE719", Children: new OuroSidebarItem[] { new("This week"), new("Next week") }) }) },
        }));
    }

    private void Lists()
    {
        OuroSwipeActions Swipe(string id, OuroSwipeActions s)
        {
            s.MenuOpened += (_, _) => Hear($"swipe-actions.{id}", "menu");
            s.ActionInvoked += (_, action) => Hear($"swipe-actions.{id}", $"action {action}");
            return s;
        }
        // Row content as wide as the row that says when it was pressed, which a swipe across it must not do.
        OuroButton Pressed(string id)
        {
            var b = Slot("content", "Lunch plans");
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Click += (_, _) => Hear($"swipe-actions.{id}", "pressed");
            return b;
        }
        Case("swipe-actions", "trailing-delete", Swipe("trailing-delete", new() { Label = "Lunch plans", Trailing = "Delete, Archive", Tone = OuroTone.Destructive, Content = Slot("content", "Lunch plans") }));
        Case("swipe-actions", "named-actions-button", Swipe("named-actions-button", new() { Label = "Lunch plans", ActionsLabel = "More for lunch", Leading = "Pin", Content = Slot("content", "Lunch plans") }));
        // The two actions are wider than 60% of the row, so it rests open past where a release runs the first.
        Extra("swipe-actions", "narrow", Swipe("narrow", new() { Label = "Lunch plans", Trailing = "Delete, Archive", Tone = OuroTone.Destructive, Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Content = Pressed("narrow") }));
        // Three actions wider than the row, which keeps part of itself in view.
        Extra("swipe-actions", "crowded", Swipe("crowded", new() { Label = "Lunch plans", Trailing = "Delete, Archive, Remind me later", Tone = OuroTone.Destructive, Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Content = Pressed("crowded") }));
        Extra("swipe-actions", "right-to-left", Swipe("right-to-left", new() { Label = "Lunch plans", Trailing = "Delete, Archive", Tone = OuroTone.Destructive, FlowDirection = FlowDirection.RightToLeft, Content = Slot("content", "Lunch plans") }));
        // One set of rows for the keyboard to remove from, and one for a finger.
        foreach (var (id, names) in new[] { ("removed", new[] { "Lentil soup", "Pea risotto", "Plum tart" }), ("swiped-away", new[] { "Bean stew", "Corn bread", "Date cake" }) })
        {
            var gone = new StackPanel();
            foreach (var name in names)
            {
                var row = Swipe(id, new() { Label = name, Trailing = "Delete", Tone = OuroTone.Destructive, Content = Text(name) });
                row.ActionInvoked += (_, _) => gone.Children.Remove(row);
                gone.Children.Add(row);
            }
            Extra("swipe-actions", id, gone);
        }
        OuroReorderableRow Step(string name) => new(name, name, Text(name));
        OuroReorderable Order(string id, OuroReorderable r)
        {
            r.Rows = new[] { Step("Intro"), Step("Verse"), Step("Chorus") };
            r.Reordered += (_, e) => Hear($"reorderable.{id}", $"reorder {string.Join(", ", e.Order)}");
            return r;
        }
        Case("reorderable", "three-rows", Order("three-rows", new() { Label = "Playlist" }));
        Case("reorderable", "locked", Order("locked", new() { Label = "Playlist", Disabled = true, DisabledReason = "Sorted by date" }));
        OuroConversationList Chats(string id, OuroConversationList l)
        {
            l.Selected += (_, row) => Hear($"conversation-list.{id}", $"select {row}");
            l.SectionOpenChanged += (_, e) => Hear($"conversation-list.{id}", $"sectionOpenChange {e.Id} {(e.Open ? "open" : "closed")}");
            l.MoreRequested += (_, row) => Hear($"conversation-list.{id}", $"menu {row}");
            l.RowMenu = row =>
            {
                var menu = new MenuFlyout();
                var mute = new MenuFlyoutItem { Text = "Mute" };
                mute.Click += (_, _) => Hear($"conversation-list.{id}", $"mute {row}");
                var delete = new MenuFlyoutItem { Text = "Delete" };
                delete.Click += (_, _) => l.Rows = l.Rows.Where(r => r.Id != row).ToList();
                menu.Items.Add(mute);
                menu.Items.Add(delete);
                return menu;
            };
            return l;
        }
        Case("conversation-list", "unread-and-selected", Chats("unread-and-selected", new()
        {
            Label = "Conversations", SelectedId = "b",
            Rows = new[] { new OuroConversationRow("a", "Ari", "9:41", "Lunch at noon?", unread: true), new OuroConversationRow("b", "Sam", "Mon", "Notes from Monday") },
        }));
        Case("conversation-list", "empty-list", new OuroConversationList { Label = "Conversations", Empty = "No conversations yet" });
        Extra("conversation-list", "sections", Chats("sections", new()
        {
            Label = "Work", SelectedId = "2",
            Rows = new[] { new OuroConversationRow("1", "Mia", "Tue", "The oven is fixed"), new OuroConversationRow("2", "Noor", "Tue", "See you there"), new OuroConversationRow("3", "Theo", "Mon", "Two crates of lemons"), OuroConversationRow.Section("old", "Older"), new OuroConversationRow("4", "Ines", "May", "Thanks") },
        }));
        // An app that gives no menu.
        var plain = new OuroConversationList { Label = "Suppliers", Rows = new[] { new OuroConversationRow("1", "Rosa", "Tue", "Lemons on Friday", unread: true), new OuroConversationRow("2", "Otto", "Mon", "Invoice sent") } };
        plain.Selected += (_, row) => Hear("conversation-list.no-menu", $"select {row}");
        Extra("conversation-list", "no-menu", plain);
        // Long enough that the first row is out of reach while the last one shows.
        Extra("conversation-list", "long", Chats("long", new()
        {
            Label = "Everyone", SelectedId = "1", Height = 320,
            Rows = Enumerable.Range(1, 500).Select(n => new OuroConversationRow($"{n}", $"Guest {n}", "Mon", "See you there")).ToList(),
        }));
    }

    private void Chat()
    {
        Case("message", "received", new OuroMessage { Author = "Ana", Time = "9:41", Text = "See you at noon." });
        Case("message", "own-failed", new OuroMessage { Author = "You", Role = OuroMessageRole.User, Time = "9:42", Failed = true, Text = "On my way." });
        Case("message", "system", new OuroMessage { Author = "Ouro", Role = OuroMessageRole.System, Text = "Ana joined the conversation." });
        // As an app does, a press adds or takes away the person's own reaction.
        OuroReactionBar Bar(string id, OuroReactionBar b, Func<string, string>? pressed = null)
        {
            b.React += (_, reaction) =>
            {
                Hear($"reaction-bar.{id}", $"react {reaction}");
                if (pressed is not null) b.Reactions = pressed(b.Reactions);
            };
            b.More += (_, _) => Hear($"reaction-bar.{id}", "more");
            return b;
        }
        static string Mine(string now) => now.Contains("Love | 1") ? now.Replace("Love | 1", "Love | 2 | mine") : now.Replace("Love | 2 | mine", "Love | 1");
        Case("reaction-bar", "two-reactions", Bar("two-reactions", new() { Reactions = "like: 👍 | Like | 3 | mine; heart: ❤️ | Love | 1" }, Mine));
        Case("reaction-bar", "with-add", Bar("with-add", new() { ShowMore = true, Reactions = "like: 👍 | Like | 2" }));
        Case("reaction-bar", "disabled", Bar("disabled", new() { IsEnabled = false, Reactions = "like: 👍 | Like | 2" }));
        Case("message-list", "two-messages", new OuroMessageList { Label = "Conversation with Ana", Messages = "a: Ana | 9:41 | See you at noon.; b: You | 9:42 | On my way. | mine" });
        var older = new OuroMessageList { Label = "Team chat", HasOlder = true, Messages = "a: Ana | 9:41 | Morning." };
        older.LoadOlder += (_, _) => Hear("message-list.older-available", "loadOlder");
        Case("message-list", "older-available", older);
        var lines = Enumerable.Range(1, 2000).Select(i => $"m{i}: Guest | 9:{i % 60:00} | Message {i}.{string.Concat(Enumerable.Repeat(" More words to wrap.", i % 7 * 2))}{(i % 2 == 0 ? " | mine" : "")}");
        var log = new OuroMessageList { Label = "Long chat", Messages = string.Join("; ", lines), Height = 240 };
        Extra("message-list", "long", log);
        var history = new OuroMessageList { Label = "Conversation history", HasOlder = true, Messages = string.Join("; ", lines), Height = 240 };
        var loads = 0;
        history.LoadOlder += (_, _) =>
        {
            loads++;
            Hear("message-list.prepend", "loadOlder");
            var olderLines = Enumerable.Range(1, 100).Select(i => $"load{loads}-{i}: Guest | 8:00 | Load {loads}, message {i}.");
            history.Messages = string.Join("; ", olderLines) + "; " + history.Messages;
            Hear("message-list.prepend", "historyUpdated");
        };
        Extra("message-list", "prepend", history);
        // Its buttons stand in for what other people and the app do. Its own names, as the walk looks past a case for a button it doesn't find there.
        var said = Enumerable.Range(1, 30).Select(i => $"m{i}: Guest | 9:{i:00} | Message {i}.").ToList();
        var live = new OuroMessageList { Label = "Live chat", JumpLabel = "Jump to live", OlderLabel = "Load older live messages", HasOlder = true, Messages = string.Join("; ", said), Height = 240 };
        live.NewMessage += (_, words) => Hear("message-list.arriving", $"newMessage {words}");
        OuroButton Stand(string label, Action does)
        {
            var b = new OuroButton { Label = label, Variant = OuroVariant.Outline };
            b.Click += (_, _) => does();
            return b;
        }
        var arrived = 0;
        Extra("message-list", "arriving", new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        Stand("Bo writes", () => { said.Add($"bo{++arrived}: Bo | 9:59 | New {arrived}."); live.Messages = string.Join("; ", said); }),
                        Stand("Message 30 grows", () => { said[29] += string.Concat(Enumerable.Repeat(" More words to wrap.", 12)); live.Messages = string.Join("; ", said); }),
                        Stand("No older messages", () => live.HasOlder = false),
                    },
                },
                live,
            },
        });
        OuroComposer Write(string id, OuroComposer c)
        {
            c.Send += (_, text) =>
            {
                Hear($"composer.{id}", $"send {text.Replace("\r", "/")}");
                c.Value = "";
            };
            c.ValueChange += (_, text) => Hear($"composer.{id}", $"valueChange {text.Replace("\r", "/")}");
            return c;
        }
        Case("composer", "empty", Write("empty", new() { Label = "Message Mia", Placeholder = "Write a message" }));
        Case("composer", "sending-off", Write("sending-off", new() { Label = "Reply in thread", SendDisabledReason = "You're offline. Sending resumes when you reconnect." }));
        Case("composer", "sending", Write("sending", new() { Label = "Message Mia", Sending = true }));
        Extra("composer", "modenter", Write("modenter", new() { Label = "Long message", SendOn = "modenter" }));
        // An app that sends takes a moment: the button is busy and then not, and the person who pressed it keeps their place.
        var slow = new OuroComposer { Label = "Slow message", Value = "hello" };
        slow.Send += async (_, text) =>
        {
            slow.Sending = true;
            await Task.Delay(1500);
            slow.Sending = false;
            Hear("composer.slow", $"sent {text}");
        };
        Extra("composer", "slow", slow);
    }

    private void Tables()
    {
        const string cols = "Recipe, Time, Serves", rows = "Braised short ribs | 4 h | 6; Herb salad | 10 min | 2; Rye bread | 18 h | 8";
        OuroTable Table(string id, OuroTable t)
        {
            t.Caption = "Recipes";
            t.Columns = cols;
            t.Sorted += (column, direction) => Hear($"table.{id}", $"sort {column} {direction.ToString().ToLowerInvariant()}");
            t.RowPressed += row => Hear($"table.{id}", $"press {row}");
            Case("table", id, t);
            return t;
        }
        Table("basic", new() { Rows = rows });
        Table("hidden-caption", new() { HideCaption = true, Rows = rows });
        Table("sortable", new() { Sortable = "Recipe, Serves", Rows = rows });
        Table("sorted", new() { Sortable = "Recipe, Serves", SortedBy = "Serves", SortDirection = OuroSortDirection.Descending, Rows = "Rye bread | 18 h | 8; Braised short ribs | 4 h | 6; Herb salad | 10 min | 2" });
        Table("row-links", new() { RowHref = true, Rows = rows });
        Table("empty", new());
        Table("empty-custom", new() { Empty = "No recipes match." });
    }

    private void UpdateSurfaces()
    {
        OuroUpdateSurface Surface(string id, OuroUpdateState state)
        {
            var surface = new OuroUpdateSurface { State = state, AppName = "Tandem" };
            AutomationProperties.SetAutomationId(surface, $"gallery.update-surface.{id}");
            return surface;
        }
        void Check(OuroUpdateSurface surface, string id) => surface.CheckPressed += (_, _) => Hear($"update-surface.{id}", "check");
        void Download(OuroUpdateSurface surface, string id) => surface.DownloadPressed += (_, _) => Hear($"update-surface.{id}", "download");
        void Relaunch(OuroUpdateSurface surface, string id) => surface.RelaunchPressed += (_, _) => Hear($"update-surface.{id}", "relaunch");

        var notChecked = Surface("not-checked", OuroUpdateState.NotChecked);
        notChecked.Current = "1.3";
        Check(notChecked, "not-checked");
        Case("update-surface", "not-checked", notChecked);

        var checking = Surface("checking", OuroUpdateState.Checking);
        checking.Current = "1.3";
        Check(checking, "checking");
        Case("update-surface", "checking", checking);

        var current = Surface("current", OuroUpdateState.Current);
        current.Current = "1.4";
        current.Channel = "Beta";
        current.CheckedAt = "Checked 9:41 AM";
        Check(current, "current");
        Case("update-surface", "current", current);

        var available = Surface("available", OuroUpdateState.UpdateAvailable);
        available.Current = "1.3";
        available.Version = "1.4";
        available.WhatsNew = "Search finds a chat by what was said in it.";
        available.WhatsNewVersion = "1.4";
        Download(available, "available");
        Case("update-surface", "available", available);

        var installing = Surface("installing", OuroUpdateState.Installing);
        installing.Current = "1.3";
        installing.Version = "1.4";
        installing.Progress = 0.4;
        Case("update-surface", "installing", installing);

        var installingUnknown = Surface("installing-unknown", OuroUpdateState.Installing);
        installingUnknown.Message = "Downloading from the update server";
        Case("update-surface", "installing-unknown", installingUnknown);

        var ready = Surface("ready", OuroUpdateState.ReadyToRelaunch);
        ready.Current = "1.3";
        ready.Version = "1.4";
        Relaunch(ready, "ready");
        Case("update-surface", "ready", ready);

        var installed = Surface("installed", OuroUpdateState.Installed);
        installed.Current = "1.4";
        installed.Version = "1.4";
        installed.WhatsNew = "Search finds a chat by what was said in it.";
        installed.WhatsNewVersion = "1.4";
        Check(installed, "installed");
        Case("update-surface", "installed", installed);

        var unavailable = Surface("unavailable", OuroUpdateState.Unavailable);
        unavailable.Message = "This copy came from the App Store, which updates it.";
        Case("update-surface", "unavailable", unavailable);

        var failedCheck = Surface("failed-check", OuroUpdateState.Failed);
        failedCheck.Before = OuroUpdateBefore.Checking;
        failedCheck.Message = "You're offline.";
        Check(failedCheck, "failed-check");
        Case("update-surface", "failed-check", failedCheck);

        var failedInstall = Surface("failed-install", OuroUpdateState.Failed);
        failedInstall.Before = OuroUpdateBefore.Installing;
        failedInstall.Version = "1.4";
        Check(failedInstall, "failed-install");
        Case("update-surface", "failed-install", failedInstall);

        var failedUnknown = Surface("failed-unknown", OuroUpdateState.Failed);
        Check(failedUnknown, "failed-unknown");
        Case("update-surface", "failed-unknown", failedUnknown);

        var goBack = Surface("go-back", OuroUpdateState.Current);
        goBack.Current = "1.4";
        goBack.BackVersion = "1.3";
        Check(goBack, "go-back");
        goBack.GoBackPressed += (_, _) => Hear("update-surface.go-back", "goBack");
        goBack.OpenReleasePressed += (_, _) => Hear("update-surface.go-back", "openRelease");
        Case("update-surface", "go-back", goBack);

        var prominentAvailable = Surface("prominent-available", OuroUpdateState.UpdateAvailable);
        prominentAvailable.Current = "1.3";
        prominentAvailable.Version = "1.4";
        prominentAvailable.WhatsNew = "Search finds a chat by what was said in it.";
        prominentAvailable.WhatsNewVersion = "1.4";
        prominentAvailable.Presentation = OuroUpdatePresentation.Prominent;
        Download(prominentAvailable, "prominent-available");
        Case("update-surface", "prominent-available", prominentAvailable);

        var prominentInstalling = Surface("prominent-installing", OuroUpdateState.Installing);
        prominentInstalling.Current = "1.3";
        prominentInstalling.Version = "1.4";
        prominentInstalling.Progress = 0.4;
        prominentInstalling.Presentation = OuroUpdatePresentation.Prominent;
        Case("update-surface", "prominent-installing", prominentInstalling);

        var prominentFailed = Surface("prominent-failed", OuroUpdateState.Failed);
        prominentFailed.Before = OuroUpdateBefore.Checking;
        prominentFailed.Message = "You're offline.";
        prominentFailed.Presentation = OuroUpdatePresentation.Prominent;
        Check(prominentFailed, "prominent-failed");
        Case("update-surface", "prominent-failed", prominentFailed);

        var toChecking = new OuroUpdateSurface { AppName = "Tandem" };
        AutomationProperties.SetAutomationId(toChecking, "gallery.update-surface.focus-while-checking");
        toChecking.CheckPressed += (_, _) =>
        {
            Hear("update-surface.focus-while-checking", "check");
            toChecking.State = OuroUpdateState.Checking;
        };
        Extra("update-surface", "focus-while-checking", toChecking);

        // The check ends while its button has focus: the button stays, says what it now does, and keeps focus.
        var checkEnds = new OuroUpdateSurface { AppName = "Tandem" };
        AutomationProperties.SetAutomationId(checkEnds, "gallery.update-surface.focus-after-checking");
        checkEnds.CheckPressed += async (_, _) =>
        {
            checkEnds.State = OuroUpdateState.Checking;
            await Task.Delay(500);
            checkEnds.Version = "1.4";
            checkEnds.State = OuroUpdateState.UpdateAvailable;
            Hear("update-surface.focus-after-checking", "found");
        };
        checkEnds.DownloadPressed += (_, _) => Hear("update-surface.focus-after-checking", "download");
        Extra("update-surface", "focus-after-checking", checkEnds);

        var confirmation = new OuroButton { Label = "Show update confirmation" };
        confirmation.Click += async (_, _) =>
        {
            if (await OuroUpdateConfirmation.AnnounceUpdatedAsync(host, "Tandem", "1.4"))
                Hear("update-surface.confirmation", "shown");
        };
        Extra("update-surface", "confirmation", confirmation);

        var toButton = new OuroUpdateSurface
        {
            State = OuroUpdateState.UpdateAvailable,
            AppName = "Tandem",
            Current = "1.3",
            Version = "1.4",
        };
        AutomationProperties.SetAutomationId(toButton, "gallery.update-surface.focus-to-button");
        toButton.DownloadPressed += (_, _) =>
        {
            Hear("update-surface.focus-to-button", "download");
            toButton.State = OuroUpdateState.ReadyToRelaunch;
        };
        toButton.RelaunchPressed += (_, _) => Hear("update-surface.focus-to-button", "relaunch");
        Extra("update-surface", "focus-to-button", toButton);

        // The button goes because its version does, with no change of state.
        var wentBack = new OuroUpdateSurface { State = OuroUpdateState.Current, AppName = "Tandem", Current = "1.4", BackVersion = "1.3" };
        AutomationProperties.SetAutomationId(wentBack, "gallery.update-surface.focus-after-going-back");
        wentBack.CheckPressed += (_, _) => Hear("update-surface.focus-after-going-back", "check");
        wentBack.GoBackPressed += (_, _) =>
        {
            wentBack.BackVersion = "";
            Hear("update-surface.focus-after-going-back", "goBack");
        };
        Extra("update-surface", "focus-after-going-back", wentBack);

        // The app swaps the focused button's handler for another: the button never goes, so focus stays on it.
        var swapped = new OuroUpdateSurface { State = OuroUpdateState.Current, AppName = "Tandem", Current = "1.4", BackVersion = "1.3" };
        AutomationProperties.SetAutomationId(swapped, "gallery.update-surface.focus-after-swapping");
        swapped.GoBackPressed += (_, _) => { };
        void Swap(object? sender, EventArgs e)
        {
            swapped.CheckPressed -= Swap;
            swapped.CheckPressed += Swap;
            Hear("update-surface.focus-after-swapping", "swapped");
        }
        swapped.CheckPressed += Swap;
        Extra("update-surface", "focus-after-swapping", swapped);

        var toSurface = new OuroUpdateSurface
        {
            State = OuroUpdateState.ReadyToRelaunch,
            AppName = "Tandem",
            Current = "1.3",
            Version = "1.4",
        };
        AutomationProperties.SetAutomationId(toSurface, "gallery.update-surface.focus-to-surface");
        toSurface.RelaunchPressed += (_, _) =>
        {
            Hear("update-surface.focus-to-surface", "relaunch");
            toSurface.State = OuroUpdateState.Installing;
        };
        Extra("update-surface", "focus-to-surface", toSurface);

        var noFocusSurface = new OuroUpdateSurface
        {
            State = OuroUpdateState.NotChecked,
            AppName = "Tandem",
            Current = "1.3",
        };
        AutomationProperties.SetAutomationId(noFocusSurface, "gallery.update-surface.no-focus-steal");
        noFocusSurface.DownloadPressed += (_, _) => Hear("update-surface.no-focus-steal", "download");

        var noFocusTrigger = Id(new OuroButton { Label = "Change update state" }, "gallery.update-surface.no-focus-steal-trigger");
        noFocusTrigger.Click += (_, _) =>
        {
            // The state first and its version after it: what is announced still names the version.
            noFocusSurface.State = noFocusSurface.State == OuroUpdateState.NotChecked ? OuroUpdateState.UpdateAvailable : OuroUpdateState.Installed;
            noFocusSurface.Version = "1.4";
            Hear("update-surface.no-focus-steal", "changed");
        };
        Extra("update-surface", "no-focus-steal", new StackPanel
        {
            Spacing = 12,
            Children = { noFocusSurface, noFocusTrigger },
        });
    }

    /// <summary>A button that opens a panel over the page, as an app does.</summary>
    private OuroButton Opener(string words, string id, Func<OuroPanel> make)
    {
        var button = Id(new OuroButton { Label = words, Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left }, $"open.{id}");
        button.Click += (_, _) =>
        {
            var panel = Id(make(), $"case.{id}");
            panel.Closed += (_, reason) => Hear(id, $"close {reason}");
            if (panel is OuroConfirmDialog confirm) confirm.Confirmed += (_, _) =>
            {
                Hear(id, "confirm");
                confirm.Close(OuroCloseReason.Button);
            };
            OuroOverlay.Show(host, panel);
        };
        return button;
    }

    private void Panels()
    {
        void Open(string id, string words, Func<OuroPanel> make) => page.Children.Add(Opener(words, id, make));
        Open("dialog.edit-recipe", "Open the edit dialog", () => new OuroDialog { Title = "Edit recipe", Description = "Change the name or steps.", CloseLabel = "Close", PanelContent = Slot("content", "Name field"), Footer = Slot("footer", "Save") });
        Open("dialog.hidden-title", "Open the filters dialog", () => new OuroDialog { Title = "Filters", HideTitle = true });
        Open("sheet.save-to-cookbook", "Open the cookbook sheet", () => new OuroSheet { Title = "Save to cookbook", Side = OuroSheetSide.Bottom, PanelContent = Slot("content", "Cookbook list"), Footer = Slot("footer", "Save") });
        Open("sheet.scrolling-cookbooks", "Open the long cookbook sheet", () => Cookbooks.Sheet("Choose a cookbook", "Apple, Apricot, Berry, Bread, Cake, Citrus, Dinner, Lunch, Pasta, Salad, Soup, Supper"));
        Open("dialog.grows", "Open the dialog that grows", () =>
        {
            var steps = new StackPanel { Spacing = 8 };
            var more = new OuroButton { Label = "Show steps", Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left };
            more.Click += (_, _) => { for (var i = 1; i <= 8; i++) steps.Children.Add(Text($"Step {i}")); };
            steps.Children.Add(more);
            return new OuroDialog { Title = "Recipe", PanelContent = steps, Footer = Slot("footer", "Save") };
        });
        Open("sheet.beside-page", "Open the preview sheet", () => new OuroSheet { Title = "Preview", Side = OuroSheetSide.Right, Modal = false });
        Open("sheet.leaves", "Open the sheet that closes when left", () => new OuroSheet { Title = "Notes", Side = OuroSheetSide.Right, Modal = false, CloseOnOutsidePress = true });
        Open("confirm-dialog.delete-recipe", "Delete the recipe", () => new OuroConfirmDialog { Title = "Delete recipe?", Description = "This can't be undone.", ConfirmLabel = "Delete", Tone = OuroTone.Destructive });
        Open("confirm-dialog.deleting", "Deleting the recipe", () => new OuroConfirmDialog { Title = "Delete recipe?", ConfirmLabel = "Delete", Tone = OuroTone.Destructive, IsBusy = true });
        Open("confirm-dialog.consequential-action", "Share the list", () => new OuroConfirmDialog { Title = "Share list?", Action = OuroActions.Catalog.Find("share_shopping_list"), Catalog = OuroActions.Catalog, ConfirmLabel = "Share" });

        // Rows whose panel takes the row away, so the button that opened it is gone when it closes.
        void Rows(string component, Func<Action, OuroPanel> make)
        {
            var rows = new StackPanel { Spacing = 8 };
            foreach (var name in new[] { "First", "Second", "Third" })
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Text(name) } };
                row.Children.Add(Opener($"Remove {name.ToLowerInvariant()} by {component}", $"{component}.removes-{name.ToLowerInvariant()}", () => make(() => rows.Children.Remove(row))));
                rows.Children.Add(row);
            }
            Extra(component, "removes", rows);
        }
        Rows("dialog", remove => { var d = new OuroDialog { Title = "Remove it" }; d.Footer = Removes(d, remove); return d; });
        Rows("sheet", remove => { var s = new OuroSheet { Title = "Remove it" }; s.Footer = Removes(s, remove); return s; });
        Rows("confirm-dialog", remove => { var c = new OuroConfirmDialog { Title = "Remove it?", ConfirmLabel = "Remove", Tone = OuroTone.Destructive }; c.Confirmed += (_, _) => remove(); return c; });
    }

    private static OuroButton Removes(OuroPanel panel, Action remove)
    {
        var button = new OuroButton { Label = "Remove", Tone = OuroTone.Destructive };
        button.Click += (_, _) => { remove(); panel.Close(OuroCloseReason.Button); };
        return button;
    }
}
