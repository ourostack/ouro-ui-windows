// Typing on an app's own screen (Screen.TextField). --page screen-typing is the one tools/typing.ps1 types in with a real keyboard
// and a Japanese input method; its app takes a second to answer. --page screen-typing-silent never answers. --typing FILE checks on
// real controls what a script outside the app can't time, writes what happened and leaves.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class ScreenTyping
{
    private static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog();

    private static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
        new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };

    private static JsonObject Field(string id, string label, string text = "", string edit = "0", Action<JsonObject>? more = null)
    {
        var props = new JsonObject { ["label"] = label, ["text"] = text, ["edit"] = edit };
        more?.Invoke(props);
        return Node(id, "Screen.TextField", props);
    }

    private static JsonObject Button(string id, string label) => Node(id, "Screen.Button", new JsonObject { ["label"] = label });
    private static JsonObject Code(string text = "", string edit = "0", string error = "") => Node("code", "Screen.OtpField",
        new JsonObject { ["label"] = "Six-digit code", ["text"] = text, ["edit"] = edit, ["error"] = error, ["description"] = "From your message.", ["required"] = true });

    private static string Edit(OuroScreenEvent e) => e.Value!["edit"]!.GetValue<long>().ToString(CultureInfo.InvariantCulture);

    private static string Said(OuroScreenEvent e) => e.Event == "change" ? $"{e.Id} says {e.Value!["text"]!.GetValue<string>()} at {Edit(e)}" : $"{e.Id} {e.Event}";

    /// <summary>A form that sends an order, and under it what the app heard.</summary>
    /// <param name="answers">Whether the app answers each event, a second later.</param>
    public static StackPanel Sample(bool answers)
    {
        var fields = new Dictionary<string, (string Text, string Edit)> { ["to"] = ("maya@", "4"), ["note"] = ("", "0"), ["code"] = ("LEMON", "0") };
        JsonObject One(string id, string label, Action<JsonObject>? more = null) => Field(id, label, fields[id].Text, fields[id].Edit, more);
        JsonObject Tree() => Node("order", "Card", new JsonObject(),
            Node("title", "Heading", new JsonObject { ["text"] = "Send lemons" }),
            One("to", "Phone number or email", p => { p["type"] = "email"; p["required"] = true; p["clearable"] = true; p["description"] = "We tell them when it is on its way."; }),
            One("note", "Note", p => p["placeholder"] = "Happy birthday!"),
            One("code", "Voucher", p => { if (fields["code"].Text == "LEMON") p["error"] = "This voucher has been used."; }),
            Button("send", "Send"));
        var heard = new TextBlock { Text = "Nothing yet.", TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(heard, "gallery.typing.heard");
        // Whether Windows is composing a word in the note, so that a check knows its input method is really there.
        var composed = new TextBlock { Text = "0 words composed" };
        AutomationProperties.SetAutomationId(composed, "gallery.typing.composed");
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        screen.OnEvent = async e =>
        {
            heard.Text = $"{(heard.Text == "Nothing yet." ? "" : heard.Text + "; ")}{Said(e)}";
            if (!answers) return;
            await Task.Delay(1000);
            if (e.Event == "change") fields[e.Id] = (e.Value!["text"]!.GetValue<string>(), Edit(e));
            screen.Show(Catalog, Tree());
        };
        screen.Loaded += async (_, _) =>
        {
            await ScreenFades.Until(() => ScreenFades.Box(screen, "note") is not null);
            var (words, now) = (0, false);
            void Tell() => composed.Text = $"{words} words composed{(now ? ", and one is being composed" : "")}";
            if (ScreenFades.Box(screen, "note") is not { } note) return;
            note.TextCompositionStarted += (_, _) => { now = true; Tell(); };
            note.TextCompositionEnded += (_, _) => { now = false; words++; Tell(); };
        };
        if (screen.Show(Catalog, Tree()) is { Count: > 0 } problems) heard.Text = $"The screen doesn't validate: {string.Join("; ", problems)}";
        return new StackPanel { Spacing = 16, Padding = new Thickness(16), Children = { screen, heard, composed } };
    }

    /// <summary>Check a sign-in code without a submit tap; a rejected code is cleared in place.</summary>
    public static OuroScreen CodeSample()
    {
        var (text, edit, error, status) = ("", "0", "", "");
        JsonObject Tree() => Node("sign-in", "Screen.Page", new JsonObject { ["title"] = "Sign in" },
            [Code(text, edit, error), .. (status.Length > 0 ? new[] { Node("code-status", "Text", new JsonObject { ["text"] = status }) } : Array.Empty<JsonObject>())]);
        var screen = new OuroScreen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        screen.OnEvent = e =>
        {
            text = e.Value!["text"]!.GetValue<string>();
            edit = Edit(e);
            error = text == "123456" ? "That code isn't right. Try another." : "";
            status = text.Length == 6 && error.Length == 0 ? "Code checked." : "";
            if (error.Length > 0) text = "";
            screen.Show(Catalog, Tree());
            return Task.CompletedTask;
        };
        var problems = screen.Show(Catalog, Tree());
        if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));
        return screen;
    }

    public static OuroScreen LoadingSample()
    {
        var catalog = OuroScreenRules.Catalog(JsonNode.Parse("""
            {"App.LoadingGroup":{"description":"The first recipes are on their way.","namedBy":"label",
            "props":{"label":{"description":"The list's name.","type":{"kind":"string"},"required":true}},"events":{}}}
            """)!.AsObject());
        var screen = new OuroScreen();
        screen.Parts["App.LoadingGroup"] = part => new OuroItemGroup { Label = part.Node["props"]!["label"]!.GetValue<string>(), IsLoading = true };
        var problems = screen.Show(catalog, Node("recipes", "Screen.Page", new JsonObject { ["title"] = "Recipes" },
            Node("loading-group", "App.LoadingGroup", new JsonObject { ["label"] = "Your recipes" })));
        if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));
        return screen;
    }

    /// <summary>Checks typing in a window of its own.</summary>
    public static Window Start(string path)
    {
        var window = new Window { Title = "Ouro Shop: typing", Content = new Grid() };
        window.Activated += Once;
        return window;

        async void Once(object sender, WindowActivatedEventArgs e)
        {
            window.Activated -= Once;
            var results = new List<object>();
            var failed = new List<string>();
            var place = (Grid)window.Content;
            foreach (var (why, check) in Checks)
            {
                try
                {
                    var wrong = new List<string>();
                    var heard = new List<string>();
                    var screen = await ScreenFades.Fresh(place);
                    screen.OnEvent = told => { heard.Add(Said(told)); return Task.CompletedTask; };
                    await check(new(place, screen, heard, (right, what) => { if (!right) wrong.Add(what); }));
                    results.Add(new { why, heard, wrong });
                    failed.AddRange(wrong.Select(w => $"{why}: {w}. The app heard: {string.Join("; ", heard)}"));
                }
                catch (Exception error) { failed.Add($"{why}: {error}"); }
            }
            File.WriteAllText(path, JsonSerializer.Serialize(new { failed, results }, new JsonSerializerOptions { WriteIndented = true }));
            Application.Current.Exit();
        }
    }

    private sealed record Try(Grid Place, OuroScreen Screen, List<string> Heard, Action<bool, string> Check)
    {
        public async Task<TextBox> Show(JsonObject tree, string id = "to")
        {
            var problems = Screen.Show(Catalog, tree);
            Check(problems.Count == 0, string.Join("; ", problems));
            await ScreenFades.Until(() => ScreenFades.Box(Screen, id) is { IsLoaded: true });
            return ScreenFades.Box(Screen, id)!;
        }

        public void HeardIs(params string[] want) => Check(Heard.SequenceEqual(want), $"the app should have heard: {string.Join("; ", want)}");
    }

    private static JsonObject Form(JsonObject field, string id = "form") => Node(id, "Card", new JsonObject(), field, Button("send", "Send"));

    private static JsonObject Page(string id, bool fadesIn, params JsonNode[] children) => Node(id, "Screen.Page", new JsonObject { ["title"] = id, ["fadesIn"] = fadesIn }, children);

    private static readonly (string Why, Func<Try, Task> Check)[] Checks =
    [
        ("The first rows replace loading outlines without moving the label, and rows win over loading", async t =>
        {
            var group = new OuroItemGroup { Label = "Recipes", Empty = "No recipes yet", IsLoading = true };
            t.Place.Children.Clear();
            t.Place.Children.Add(group);
            await ScreenFades.Until(() => group.IsLoaded && group.ActualHeight > 0);
            var peer = FrameworkElementAutomationPeer.CreatePeerForElement(group);
            t.Check(peer.GetAutomationControlType() == AutomationControlType.Group, "a loading list wasn't a group");
            t.Check(peer.GetChildren().Count(p => p.GetName() == "Loading") == 1, "a loading list didn't expose Loading exactly once");
            var heading = ScreenFades.All<TextBlock>(group).First(b => b.Text == "Recipes");
            var before = heading.TransformToVisual(group).TransformPoint(new global::Windows.Foundation.Point());
            var height = heading.ActualHeight;
            var item = new OuroItem { Title = "Lemon orzo" };
            item.Click += (_, _) => { };
            group.Items = new FrameworkElement[] { item };
            await Task.Delay(100);
            var after = heading.TransformToVisual(group).TransformPoint(new global::Windows.Foundation.Point());
            t.Check(Math.Abs(before.X - after.X) <= 1 && Math.Abs(before.Y - after.Y) <= 1 && Math.Abs(height - heading.ActualHeight) <= 1, "the list's label moved when the first row arrived");
            t.Check(peer.GetAutomationControlType() == AutomationControlType.List, "rows didn't replace loading");
            t.Check(peer.GetChildren().Count(p => p.GetAutomationControlType() == AutomationControlType.ListItem && p.GetName() == "Lemon orzo") == 1, "the first row wasn't exposed");
            t.Check(!peer.GetChildren().Any(p => p.GetName() == "Loading"), "Loading stayed after rows arrived");
            t.Check(AutomationProperties.GetItemStatus(group).Contains("animating=false", StringComparison.Ordinal), "loading kept animating after rows arrived");
            group.Items = [];
            group.LoadingLabel = "Finding recipes";
            await Task.Delay(100);
            t.Check(peer.GetChildren().Count(p => p.GetName() == "Finding recipes") == 1, "the supplied loading label wasn't spoken once");
            group.IsLoading = false;
            t.Check(peer.GetAutomationControlType() == AutomationControlType.Text, "the empty message didn't replace loading");
        }),
        ("Native code editing normalizes decimal digits without a second change", async t =>
        {
            var box = await t.Show(Form(Code()), "code");
            box.Text = "\uFF11\u0662\u0969";
            await ScreenFades.Until(() => box.Text == "123" && t.Heard.Count > 0);
            t.Check(box.Text == "123", $"the decimal digits stayed {box.Text}");
            t.HeardIs("code says 123 at 1");
            await Task.Delay(600);
            t.HeardIs("code says 123 at 1");
        }),
        ("A native text replacement sends one full code at once, with no submit or completion event", async t =>
        {
            var box = await t.Show(Form(Code()), "code");
            box.Text = "654321";
            await ScreenFades.Until(() => t.Heard.Count > 0);
            t.HeardIs("code says 654321 at 1");
            box.Text += "9";
            await Task.Delay(600);
            t.Check(box.Text == "654321", $"a seventh digit changed the code to {box.Text}");
            t.HeardIs("code says 654321 at 1");
        }),
        ("A full native replacement changes a wrong code once, keeping its name and invalid state", async t =>
        {
            var box = await t.Show(Form(Code("123456", "6", "That code isn't right.")), "code");
            box.Focus(FocusState.Programmatic);
            box.Select(6, 0);
            box.Text = "654321";
            await ScreenFades.Until(() => box.Text == "654321" && t.Heard.Count > 0);
            t.Check(box.Text == "654321", $"the code is {box.Text}");
            await Task.Delay(600);
            t.HeardIs("code says 654321 at 7");
            t.Check(AutomationProperties.GetName(box) == "Six-digit code, required", $"the code is named {AutomationProperties.GetName(box)}");
            t.Check(!AutomationProperties.GetIsDataValidForForm(box), "the wrong code wasn't marked invalid");
        }),
        ("The app clears a wrong code only with its latest edit, without an echo or losing focus", async t =>
        {
            var box = await t.Show(Form(Code()), "code");
            box.Focus(FocusState.Programmatic);
            box.Text = "123456";
            await ScreenFades.Until(() => t.Heard.Count > 0);
            await t.Show(Form(Code("", "0", "That code isn't right.")), "code");
            t.Check(box.Text == "123456", $"an old answer cleared it: {box.Text}");
            await t.Show(Form(Code("", "1", "That code isn't right.")), "code");
            t.Check(box.Text == "", $"a matching answer didn't clear it: {box.Text}");
            t.Check(ScreenFades.Focused(t.Place) == "screen.code", $"focus moved to {ScreenFades.Focused(t.Place)}");
            await Task.Delay(600);
            t.HeardIs("code says 123456 at 1");
            box.Text = "654321";
            await ScreenFades.Until(() => t.Heard.Count > 1);
            t.HeardIs("code says 123456 at 1", "code says 654321 at 2");
        }),
        ("Part of a code pauses, goes before a press, and goes when it leaves", async t =>
        {
            var box = await t.Show(Form(Code()), "code");
            box.Text = "12";
            await Task.Delay(100);
            t.HeardIs();
            await ScreenFades.Until(() => t.Heard.Count > 0);
            await t.Show(Form(Code("12", "1")), "code");
            box.Text = "123";
            ScreenFades.Press(ScreenFades.Buttons(t.Screen).First());
            await ScreenFades.Until(() => t.Heard.Count > 2);
            t.HeardIs("code says 12 at 1", "code says 123 at 2", "send press");
            box.Text = "1234";
            t.Screen.Show(Catalog, Form(Field("other", "Other")));
            await ScreenFades.Until(() => t.Heard.Count > 3);
            t.HeardIs("code says 12 at 1", "code says 123 at 2", "send press", "code says 1234 at 3");
        }),
        ("A pause sends one change, with all that was typed", async t =>
        {
            var box = await t.Show(Form(Field("to", "To", "ma", "4")));
            box.Text = "may";
            box.Text = "maya";
            await Task.Delay(100);
            t.HeardIs();
            await ScreenFades.Until(() => t.Heard.Count > 0);
            await Task.Delay(600);
            t.HeardIs("to says maya at 6");
        }),
        ("A press right after typing comes after the change", async t =>
        {
            var box = await t.Show(Form(Field("to", "To")));
            box.Text = "maya";
            ScreenFades.Press(ScreenFades.Buttons(t.Screen).First());
            await ScreenFades.Until(() => t.Heard.Count > 1);
            t.HeardIs("to says maya at 1", "send press");
        }),
        ("An answer to older typing is left, and the answer to the latest is shown with the caret still at the end", async t =>
        {
            var box = await t.Show(Form(Field("to", "To")));
            box.Focus(FocusState.Programmatic);
            box.Text = "may";
            box.Text = "maya";
            box.Select(4, 0);
            await t.Show(Form(Field("to", "To", "MAY", "1")));
            t.Check(box.Text == "maya", $"it showed {box.Text}");
            await t.Show(Form(Field("to", "To", "maya@example.com", "2")));
            t.Check(box.Text == "maya@example.com" && box.SelectionStart == 16, $"it showed {box.Text} with the caret at {box.SelectionStart}");
            t.Check(ScreenFades.Focused(t.Place) == "screen.to", $"focus is on {ScreenFades.Focused(t.Place)}");
        }),
        ("A field that leaves sends what was typed, after the app's own call is over", async t =>
        {
            var box = await t.Show(Form(Field("to", "To")));
            box.Text = "maya";
            t.Screen.Show(Catalog, Form(Field("other", "Other")));
            t.HeardIs();
            await ScreenFades.Until(() => t.Heard.Count > 0);
            await Task.Delay(600);
            t.HeardIs("to says maya at 1");
        }),
        ("A field that comes back before the app has heard it keeps what was typed, and its number", async t =>
        {
            var box = await t.Show(Form(Field("to", "To")));
            box.Text = "maya";
            t.Screen.Show(Catalog, Form(Field("other", "Other")));
            box = await t.Show(Form(Field("to", "To")));
            t.Check(box.Text == "maya", $"it came back with {box.Text}");
            await ScreenFades.Until(() => t.Heard.Count > 0);
            box.Text = "maya@";
            await ScreenFades.Until(() => t.Heard.Count > 1);
            t.HeardIs("to says maya at 1", "to says maya@ at 2");
        }),
        ("A screen that leaves sends what was typed", async t =>
        {
            var box = await t.Show(Form(Field("to", "To")));
            box.Text = "maya";
            t.Place.Children.Clear();
            await ScreenFades.Until(() => t.Heard.Count > 0);
            await Task.Delay(600);
            t.HeardIs("to says maya at 1");
        }),
        ("The same field on the next page keeps what was typed while one page fades in over the other", async t =>
        {
            var old = await t.Show(Page("one", false, Field("to", "To")));
            old.Text = "maya";
            t.Screen.Show(Catalog, Page("two", true, Field("to", "To")));
            await ScreenFades.Until(() => ScreenFades.Box(t.Screen, "to") is { IsLoaded: true } now && now != old);
            var box = ScreenFades.Box(t.Screen, "to")!;
            t.Check(box != old && box.Text == "maya", $"the next page's field holds {box.Text}");
            box.Text = "maya@";
            await ScreenFades.Until(() => t.Heard.Count > 0);
            t.HeardIs("to says maya@ at 2");
        }),
        ("An answer on two lines is no edit of the person's", async t =>
        {
            var box = await t.Show(Form(Field("to", "To", "one\ntwo", "3")));
            await Task.Delay(600);
            t.HeardIs();
            box.Text = "three";
            await ScreenFades.Until(() => t.Heard.Count > 0);
            t.HeardIs("to says three at 4");
        }),
        ("SendTyped sends it before the app's own Back, and sends it again to an app that hasn't answered", async t =>
        {
            var box = await t.Show(Form(Field("to", "To")));
            box.Text = "maya";
            await t.Screen.SendTyped();
            t.HeardIs("to says maya at 1");
            await t.Screen.SendTyped();
            t.HeardIs("to says maya at 1", "to says maya at 1");
            await t.Show(Form(Field("to", "To", "maya", "1")));
            await t.Screen.SendTyped();
            t.HeardIs("to says maya at 1", "to says maya at 1");
        }),
        ("Its name is its label, or the @label, and says required, and an error makes it invalid", async t =>
        {
            var box = await t.Show(Form(Field("to", "To", more: p => p["required"] = true)));
            t.Check(AutomationProperties.GetName(box) == "To, required", $"it is named {AutomationProperties.GetName(box)}");
            await t.Show(Form(Field("to", "To", more: p => { p["required"] = true; p["@label"] = "To, for the lemons"; })));
            t.Check(AutomationProperties.GetName(box) == "To, for the lemons, required", $"with an @label it is named {AutomationProperties.GetName(box)}");
            await t.Show(Form(Field("to", "To")));
            t.Check(AutomationProperties.GetName(box) == "To", $"afterwards it is named {AutomationProperties.GetName(box)}");
            t.Check(AutomationProperties.GetIsDataValidForForm(box), "without an error it says it is invalid");
            await t.Show(Form(Field("to", "To", more: p => p["error"] = "Maya has moved.")));
            t.Check(!AutomationProperties.GetIsDataValidForForm(box), "with an error it doesn't say it is invalid");
        }),
        ("A password is typed in its own box, and is sent like any other text", async t =>
        {
            t.Screen.Show(Catalog, Form(Field("secret", "Password", more: p => p["type"] = "password")));
            await ScreenFades.Until(() => ScreenFades.All<PasswordBox>(t.Screen).Any(b => b.IsLoaded));
            ScreenFades.All<PasswordBox>(t.Screen).First().Password = "lemon";
            ScreenFades.Press(ScreenFades.Buttons(t.Screen).First());
            await ScreenFades.Until(() => t.Heard.Count > 1);
            t.HeardIs("secret says lemon at 1", "send press");
        }),
    ];
}
