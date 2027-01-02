<!-- ourostack:brand:start -->
<p align="center">
  <a href="https://github.com/ourostack"><img src="https://raw.githubusercontent.com/ourostack/.github/main/brand/headers/ouro-ui-windows.webp" alt="Ouro basking on a cabin windowsill while a small robot swings open one pane of the window and a person at the desk points at it" width="100%"></a>
</p>
<!-- ourostack:brand:end -->

# Ouro UI for Windows

Ouro HX and Ouro AX for Windows, part of [Ouro UI](https://ui.ouroboros.bot/).

Ouro UI's native kit for Windows: core's components as WinUI 3 controls, and the agent doors (Windows App Actions and an MCP server for the On-device Agent Registry), all generated from [ouro-ui-core](https://github.com/ourostack/ouro-ui-core)'s one `defineAction` declaration.

**Status:** [the newest release](https://github.com/ourostack/ouro-ui-windows/releases/latest) has twenty-eight components (Button, Badge, Card, Item, Checkbox, Switch, Select, Field, TextField, Separator, DescriptionList, Tabs, TabBar, Sidebar, ItemGroup, SwipeActions, Reorderable, ConversationList, Dialog, Sheet, ConfirmDialog, Message, ReactionBar, MessageList, Composer, Table, PageHeader, UpdateSurface), a preview of a twenty-ninth, Ring, the agent side, and agent cards drawn natively, as Ouro's composed tree or as A2UI messages. The plan is in [the decision record](https://github.com/ourostack/ouro-ui-core/blob/main/docs/decisions/2026-11-14-native-kits.md)'s "Windows v0.1.0" section.

## Agent cards

An agent can put a card on a person's screen: a recipe, a shopping list, a form with buttons. Windows draws two formats with one control, `OuroComposedSurface`, and both are limited to your catalog: every button is one of your declared actions, with its label, consent class and confirm sheet taken from the catalog, never from the agent.

| Format | Where it is in an MCP tool result | Draw it |
| --- | --- | --- |
| Ouro's composed tree, the source of truth | `structuredContent.ouro` (core's `mcpAppTreeResult`), or `structuredContent.ouro.update` for a change to the card shown (`mcpAppTreeUpdateResult`) | `surface.Show(catalog, OuroComposedResult.From(toolResult)!)` |
| [A2UI](https://a2ui.org/) v1.0 messages (`createSurface`, `updateComponents`, `updateDataModel`, `deleteSurface`) | `structuredContent.a2ui.messages` (core's A2UI `mcpAppToolResult`) | `OuroA2UI.TryReadToolResult(toolResult, out var messages)`, then `surface.ShowA2UI(catalog, messages)` |

One catalog serves both: once you've [declared your actions](#declare-your-actions), `node ouro/ouro-a2ui-catalog.mts catalog my.actions.mts catalog.json` generates it. A2UI is an adapter onto Ouro's tree, as on web and Apple ([core's decision](https://github.com/ourostack/ouro-ui-core/blob/main/docs/decisions/2026-11-14-composed-ui-own-tree.md)): `OuroA2UI` (in `Ouro.Actions`) is core's `a2ui.mts` in C#. It validates the messages, resolves them into the composed tree and its data model, and the tree must then pass the same checks as one the agent sends itself.

```csharp
var catalog = OuroComposedCatalog.Load(JsonNode.Parse(File.ReadAllText("catalog.json")));
var surface = new OuroComposedSurface
{
    OnPress = (press, _) => runtime.InvokeAsync(new OuroCall(press.Action, press.Input, OuroDoor.Person) { Caller = "person", Origin = press.Origin }),
    // A card that came as A2UI sends each press as A2UI's action message instead.
    OnA2UIAction = (message, _) => runtime.InvokeAsync(new OuroCall(message["action"]!["name"]!.GetValue<string>(), (JsonObject)message["action"]!["context"]!.DeepClone(), OuroDoor.Person) { Caller = "person", Origin = OuroA2UI.PressOrigin(message) }),
    OnHandoff = handoff => OpenScreenFor(handoff.Action),
};
if (OuroA2UI.TryReadToolResult(toolResult, out var messages))
    agent.Tell(surface.ShowA2UI(catalog, messages));   // empty, or A2UI's validation errors, for the agent to correct
else
    agent.Tell(surface.Show(catalog, OuroComposedResult.From(toolResult)!));
```

A tree or a message stream that fails the checks shows one short alert, "This card can't be shown", in place of the card, and returns the problems. A2UI's come in A2UI's own error format (`VALIDATION_FAILED` and the rest, with a JSON pointer into the stream), word for word as core writes them. CI runs core's 21 A2UI conformance cases and Ouro Shop's card in both formats (How it's checked, below).

What's still missing:

- **One A2UI surface per control.** `ShowA2UI` draws the first surface the messages leave, or the one you name; a stream that makes several needs one `OuroComposedSurface` each.
- **The whole stream each time.** Pass every message so far, again as more arrive. While the surface is the one the same `createSurface` made, what the person entered stays.
- **No A2UI functions, themes or other catalogs.** As in core: `callRendererFunction` and `agentFunctionResponse` are refused (agents act through their own doors), a `theme` is refused (your HX theme styles the card), and `catalogId` must be your app's catalog, so A2UI's basic catalog isn't drawn.
- **Only `@accessibility.label` is read aloud.** `description` and `hidden` are checked but not drawn, as in core's resolver.
- **Core's limits.** A surface's tree may go at most 24 components deep, resolve to at most 5,000 nodes, and copy at most a million characters out of its data (`OuroA2UI.MaxDepth`, `MaxNodes`, `MaxSize`). A stream names children by id, so without them a long chain could exhaust the stack, or shared children and templates multiply a large data model past what memory holds. A stream, a tree or an update may nest at most 256 lists and objects deep, and so may the data model its writes leave (`OuroComposed.MaxNesting`). Past any of them it is refused like any other. .NET's own JSON reader throws past 64, so read what an agent sends with `OuroJson.Read`, which reads deep enough for the refusal to say where.
- **Names are checked in the data too.** Every label, image description, choice and `@accessibility.label` must be one a person can read and say (core's accessible-name rule, `OuroAccessibleName`), including one bound to the data model, as the stream leaves it.
- **Two edges differ from JavaScript.** A component id's letters are checked by Unicode category, so a rare letter .NET and a browser's engine classify differently could pass on one and fail on the other. A data write past the end of a list writes nothing here; in JavaScript it leaves a gap.

## An app's own screen (a preview)

`OuroScreen` draws one of your app's own screens from Ouro's composed tree, as `OuroComposedSurface` draws an agent's card. It is a preview, as core's [screen components](https://github.com/ourostack/ouro-ui-core/blob/main/docs/decisions/2026-12-29-screen-components.md) are: it may change without notice until an app has shipped with it on iPhone, Android and the web. Today it draws HX's components that only show things, `Screen.Button` (Ouro HX's button, with every prop of core's `button.spec.json` but `action`, plus `exact`), `Screen.TextField`, `Screen.OtpField`, `Screen.Page`, `Screen.TwoPages` and your own `App.` parts, each made by the control you give it in `Parts`.

```csharp
var catalog = OuroScreenRules.Catalog(myParts);       // your App. parts, checked; null for none
var screen = new OuroScreen();
screen.Parts["App.Wheel"] = part => new Wheel(part); // part.Send("pick", value) says what a person did
screen.OnEvent = async e =>                          // only what counts, one at a time
{
    if (e.Id == "send") screen.Show(catalog, await SendAsync());
};
var problems = screen.Show(catalog, tree);           // empty, or why the last good tree stays
```

- **A tree with problems isn't drawn.** The last good one stays and `Show` returns why. So does a tree with an `App.` part that has no control in `Parts`.
- **Each event is checked before the app gets it.** A press by pointer, touch, keyboard or screen reader (UI Automation's Invoke) is one `press` event, with how it arrived in `Origin`. Events wait their turn: each is checked when the app has answered the one before, against the newest tree and the one on the screen when the person acted, both just as the app sent them (`OuroScreenRules.EventProblems`). One that doesn't count does nothing: a second tap on a button the app has since disabled, or a tap on an `exact` "Delete 3 photos" that now says 5.
- **Parts are kept by id.** When a new tree arrives, a node whose id is still there keeps its control, its focus and its place, even when it moves.
- **`Screen.TextField` never waits for the app.** It shows what a person types at once and numbers each edit. The app gets `change` with the `text` and its `edit` after a pause of 400 ms, when the field or the screen leaves, when the window is minimised, and before any other event, so a press always comes after what was typed. Send both back in the next tree: the field takes a tree's `text` only when its `edit` is the latest one, so a slow answer never overwrites newer typing, and never while a word is half composed, as in Japanese. Enter is `submit`. Before your own Back, a link or closing the window, which the screen can't see, call `await screen.SendTyped()`.
- **`Screen.OtpField` checks a full code without another tap.** Its `text` is up to six ASCII digits, with the same `edit` and change-flushing rules. A full code sends `change` immediately; there is no submit or completion event. A whole code pasted into the native `OuroOtpField` replaces the old one, and a seventh digit changes nothing. Clear a rejected code with empty `text` and its latest `edit`. Windows supports typing, paste and the native Value pattern, but does not offer SMS codes. Ouro Shop's `--page screen-code` shows the flow.
- **`Screen.Page` is the root.** It holds the title and a single scrolling area, with the theme's margins and gaps by default. When refreshable, its button, pull gesture, Ctrl+R and F5 send one `refresh` event. While the host answers it announces `refreshingLabel`, keeps the content usable and refuses another refresh; new content preserves the visible row's place.
- **A page's `footer` stays at the bottom.** It names the children that do, from the top down: `Screen.Button`s and short `Text`s, such as the page's main button. They stay there while the rest scrolls and when everything fits, and sit on a docked touch keyboard. When very large text or a short window would leave less than half the height for the rest, they come after it and scroll with it.
- **A page can have `more` to get at its end.** Say `"press"` for a "Show more" button under what the page holds (`moreLabel`), or `"near"` and the page also asks by itself when less than one screen is left, once for each last row. Both send one `more` event. Answer it with `"loading"` until the rows are in, and the button shows a spinner and says `loadingMoreLabel`; then send the rows with what is true now, and leave `more` out when there is no more. Nothing a person can see moves. When the focus was on the button, it goes to the first new thing that can be used.
- **A page can `show` one of its parts**, such as an order a notification opened. Name its id, and the page scrolls it to the middle, marks it with a line for two and a half seconds and gives it the focus, or only says it when the person is typing. It never fights a person who scrolls on the way. Then it sends `shown` with the `part`; leave `show` out of the next tree, and it can be shown again later.
- **`hideTitle` leaves out the bar**, for a step of an app's first run. A screen reader still hears the title as the page's name.
- **`Screen.TwoPages` shows two pages at once where there is room.** Its two children are `Screen.Page`s, and `main` names the one that shows when there is room for one. They sit side by side from 768 wide and 480 high, or on each side of a fold, and `top` names the one that goes above a fold. A page without room keeps its text, its scroll place and what it has loaded; the keyboard and a screen reader skip it. Focus that was on it goes to the other page's title, and back when it returns. The main page is always read first. Windows doesn't say where a fold is, so until it does two pages on a foldable are laid out by the window's size alone.
- **`Screen.Centered` puts part of a page in the middle**, such as the picture, title and words that open a welcome page. Each of its children that keeps its own width is in the middle, and so is every line of a heading or a text, which is at most 560 wide until the text size is large. Only its own children: a card in it fills the width, and the words in that card start where they always do. It is no stop for a screen reader.
- **A page can fade in over the one before.** Set `"fadesIn": true` on the new root, such as the first page after a sign-up. It fades in over the old one in 300 ms, and from the first moment only it can be pressed, scrolled, reached by key or found by a screen reader, whose focus goes to its title once; on a page with `hideTitle`, to its level 1 heading, or else to the page itself. A press that began on the old page does nothing. A page that comes back before it has gone is as it was; after that it starts afresh. With Windows' animations off the new page is simply there.
- **An agent's card can't hold one.** Every check that takes an agent's catalog refuses a name with a dot in it, so `OuroComposedSurface` never draws `Screen.Button`, even in an app that draws it on its own screens. A screen's catalog is an `OuroScreenCatalog`, which nothing that takes an agent's catalog takes.
- `OuroScreenRules` (in `Ouro.Actions`) is core's `screen.mts` in C#, and passes every case in core's `screens.cases.json`; `Screen.Page` also has its own cases in `screens-page.cases.json`, and the fades in `screens-fades.cases.json`. Ouro Shop's `--page screen` is the gallery's screen; CI presses it by touch, by key and through UI Automation (`tools/screen.ps1`), types on `--page screen-typing` with a real keyboard and a Japanese input method (`tools/typing.ps1`), and replays the fades on real controls (`tools/fades.ps1`). Of core's 17, 3 wait for parts this kit doesn't draw yet; `ScreenFades.cs` names them. `--page screen-footer` and `--page screen-first-run` have a footer, which CI uses by touch, wheel and key (`tools/footer.ps1`). `--page screen-two-pages` has two pages, with `--fold upright` or `--fold across` for a pretend fold through the middle of the window; CI replays core's rooms and changes on real pages and takes the gallery's pictures (`tools/two-pages.ps1`). `--page screen-centered` is a welcome page with its opening in the middle, in Arabic with `--direction rtl`; CI measures core's centred layouts on real controls, every line of words included (`tools/centered.ps1`). `--page screen-more` is a long page of orders with more to get, or asks by itself with `--more near`; CI gets more and brings a row into view there by touch, wheel and key (`tools/more.ps1`).

## Got an idea?

`OuroIdeas` is an optional native board for an app's own service, following core's
[idea-board rules](https://github.com/ourostack/ouro-ui-core/blob/main/standard/hx/ideas.md).
Put it once in the app's existing settings or menu, inside the page's scrolling content:

```csharp
var ideas = new OuroIdeas
{
    AppName = "My app",
    EveryoneCanSee = true,
    ReadBy = new[] { "Company whose AI reads ideas" },
    Service = myIdeasService, // implements IOuroIdeasService
};
```

Without `Service`, no row or accessibility node appears and no request is made. The kit has no service,
storage, telemetry, picture downloader or other network client. `LoadAsync` returns the app's JSON page;
the board drops unknown fields (including names of senders) and keeps the last good page on a malformed reply.
The page's `readBy`, including an empty list, overrides `ReadBy` in the disclosure before Send.

The app implements the calls on `IOuroIdeasService`. A repeated send id must return the original idea;
taking down an unknown id must retire a late send; changing an unknown id must refuse and retire it.
Throw `OuroIdeasRefusal` only for a definite refusal with a reason safe to show. Any other exception means the
call may have arrived: the paper and its identity stay available for a safe retry. `PickPicture`, `Drawing`
and `Navigate` are optional app callbacks. Pictures are app-supplied bytes, never addresses opened from the page.
At a real navigation destination, insert `ideas.Spot(spotName)` when it returns a view. Its line stays until
the app leaves that place, and the service is told it was seen only when that view is on screen.

An app can connect `AgentRead()` and `RunAgentActionAsync(action, id, words)` to its existing agent door.
Actions are `read`, `send`, `change`, `answer`, `want`, `report`, `take-down`, `show`, `take-back` and
`take-back-confirm` and `keep`; taking back everything requires the separate confirmation. The board does not register
another door or grant permission to an agent. The app must apply its existing consent and person-only rules.
The snapshot contains only the parsed page, not arbitrary fields from the service.

Ouro Shop has `--page ideas`, `--page ideas-shut` and `--page ideas-off`. The pure C# rule runs every
vendored core case in `IdeasTests`; `IdeasDraftTests` covers ambiguous sends, edits and pictures.
Hosted Windows CI runs the native keyboard and agent scenarios in `tools/ideas.ps1`.

## What's here

| Package | What it is |
| --- | --- |
| `Ouro.Actions` (`src/Ouro.Actions`, plain .NET) | The runtime every door goes through: input checked against the schema, idempotency keys, an audit of every call, a yes from the person before a consequential action an agent prepared, and core's typed refusal for a person-only action at every agent door. Also the App Action URI reader, the MCP server, Ouro's composed tree (`OuroComposed`: core's `composed.mts` in C#, which validates an agent's tree against the app's catalog) and the A2UI adapter (`OuroA2UI`: core's `a2ui.mts` in C#), the screen parts' rules (`OuroScreenRules`: core's `screen.mts` in C#, a preview), and [reports of what somebody did and whether it worked](#know-whether-it-worked) (`OuroReports`). |
| `Ouro.UI.Windows` (`src/Ouro.UI.Windows`, WinUI 3) | `OuroComposedSurface`, which draws an agent's card, as a composed tree or as A2UI messages; `OuroScreen`, a preview, which draws an app's own screen from the same tree; and `OuroButton`, `OuroBadge`, `OuroCard`, `OuroItem`, `OuroCheckbox`, `OuroSwitch`, `OuroSelect`, `OuroField`, `OuroTextField`, `OuroSeparator`, `OuroDescriptionList`, `OuroTabs`, `OuroTabBar`, `OuroSidebar`, `OuroItemGroup`, `OuroSwipeActions`, `OuroReorderable`, `OuroConversationList`, `OuroDialog`, `OuroSheet`, `OuroConfirmDialog`, `OuroMessage`, `OuroReactionBar` and `OuroMessageList`, `OuroComposer`, `OuroTable`, `OuroPageHeader`, `OuroUpdateSurface`, from core's specs (`vendor/core/components`) and tokens, and `OuroRing`, a preview, from core's Turn rule. Each follows light and dark mode, a Windows contrast theme, the text size and the animation setting. An `OuroButton` with an `Action` runs it through `Ouro.Actions`. |
| Ouro Shop (`samples/OuroShop`) | A shopping list whose buttons people press and agents call, with a gallery of every tone and variant, and of the fields, lists and update states (`--page updates`), and a card its agent composed (`--page composed`), and the same card arriving as A2UI messages (`--page a2ui`). The MSIX registers its App Actions and its MCP server. |

A touch drag toward a Sheet's edge dismisses it; `Closed` reports `OuroCloseReason.Drag`. A drag can start on words, and on what a finger only taps: a button (busy or disabled ones too), a link button, a checkbox, a radio button, a tab, a sidebar row, a reaction, an `OuroSwitch` or an `OuroItem`, none of which it presses. It can't start on text a person can select or that has a link in it, on something in a row that handles its own touch, or on any other control, such as a text field, a slider, an `OuroSelect` or a `ListView`'s row. A Dialog's or Sheet's content scrolls when it is taller than the room its title and footer leave. In a short window at a large text size they can leave almost none, and the whole panel then scrolls, title and buttons too. It opens at its title, with focus on the panel itself unless it sits beside the page. Content that scrolls does so until it has nothing left to show that way; the next drag then moves the Sheet. Mouse and pen do not drag the Sheet; Close and Escape still work.

## Use it

Your app needs .NET 10 and Windows 10 version 2004 (build 19041) or later. In an empty folder, these three files start a WinUI 3 app with no installer package. It builds once it has its window, [below](#put-a-button-on-a-window). In an app you already have, `TargetFramework` has to be this one or a later Windows version, or `dotnet add package` says the package isn't compatible.

```xml
<!-- HelloOuro.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows10.0.26100.0</TargetFramework>
    <TargetPlatformMinVersion>10.0.19041.0</TargetPlatformMinVersion>
    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
    <UseWinUI>true</UseWinUI>
    <WindowsPackageType>None</WindowsPackageType>
    <EnableMsixTooling>true</EnableMsixTooling>
    <WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
```

`EnableMsixTooling` puts your app's resources in what you publish. Without it, the app still runs from `dotnet build`, but the published one crashes when it opens.

```xml
<!-- App.xaml -->
<Application
    x:Class="HelloOuro.App"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Application.Resources>
        <XamlControlsResources xmlns="using:Microsoft.UI.Xaml.Controls" />
    </Application.Resources>
</Application>
```

```csharp
// App.xaml.cs
using Microsoft.UI.Xaml;

namespace HelloOuro;

public partial class App : Application
{
    private Window? window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new MainWindow();
        window.Activate();
    }
}
```

Then add the package, which needs no account and no token:

```sh
dotnet add package Ouro.UI.Windows
```

`Ouro.UI.Windows` brings `Ouro.Actions` with it; add [`Ouro.Actions`](https://www.nuget.org/packages/Ouro.Actions) alone for the action runtime and MCP server without WinUI.

Each release since v0.12.1 is on [nuget.org](https://www.nuget.org/packages/Ouro.UI.Windows). The same packages go to GitHub Packages (`https://nuget.pkg.github.com/ourostack/index.json`, which needs a token with `read:packages` even for public packages, and holds every release before v0.12.1) and are attached to each [release](https://github.com/ourostack/ouro-ui-windows/releases), for a local feed.

From v0.4.1 on, [the release workflow](.github/workflows/release.yml) gives each file it attaches a GitHub build attestation, so you can check that a package was built from its tag: `gh attestation verify Ouro.UI.Windows.0.4.1.nupkg --repo ourostack/ouro-ui-windows`.

### Declare your actions

An action is something a person can press and an agent can ask for, declared once. Put this beside your project file:

```ts
// my.actions.mts
import { defineAction, defineActions, field } from "./ouro/ouro-actions.mts";

export const addShoppingListItem = defineAction({
  id: "add_shopping_list_item",
  consent: "write",
  label: "Add to list",
  description: "Add an item to your shopping list.",
  agent: "Add one item to the person's shopping list. Give the name as the person said it.",
  input: {
    name: field.string({ label: "Item", description: "What to buy, such as \"oat milk\"." }),
  },
  output: {},
});

export default defineActions("shopping", [addShoppingListItem]);

/** Your app's URI scheme, the name of its MCP server if it ships one, its version, and the namespace of the generated C#. */
export const windows = { scheme: "hello-ouro", server: "HelloOuro.Mcp", version: "1.0.0", namespace: "HelloOuro.Actions" };
```

Then generate the Windows files, which needs [Node.js](https://nodejs.org) 22.18 or later:

```sh
dotnet build -t:OuroActions
```

It copies the generator from the package to `ouro/`, where your actions file imports it from, and writes four files to `Generated/`: `OuroActions.g.cs` (the catalog, which your next build compiles), `app-actions.json` (App Actions), `mcpb.manifest.json` (the MCP bundle for the Agent Registry) and `doors.json` (which door carries which action, and why not). Commit both folders, and run it again when you change an action or update the package. If the folder has more than one actions file, name yours with `-p:OuroActionsFile=my.actions.mts`. If your project has `TargetFrameworks`, name one of them with `-f`.

In your CI, `node ouro/ouro-actions-windows.mts check my.actions.mts Generated` fails when the generated files are out of date. It compares them byte for byte, so keep Git on Windows from changing their line endings, with this line in a `.gitattributes` file beside your project file:

```gitattributes
Generated/* -text
```

Every door runs your one handler. Its input already matches the declaration, except that a required text can still be empty, so check for that yourself. The message you throw is what the person reads. An agent reads it after the action's id:

```csharp
// ShoppingHandler.cs
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace HelloOuro;

public static class ShoppingHandler
{
    public static List<string> Items { get; } = [];

    public static Task<JsonObject> Handle(OuroActionInfo action, JsonObject input, CancellationToken cancellation)
    {
        switch (action.Id)
        {
            case "add_shopping_list_item":
                var name = input["name"]!.GetValue<string>().Trim();
                if (name == "") throw new ArgumentException("Give the item a name, such as oat milk.");
                Items.Add(name);
                return Task.FromResult(new JsonObject());
            default:
                throw new ArgumentException($"{action.Id}: the handler has no case for it.");
        }
    }
}
```

### Put a button on a window

```xml
<!-- MainWindow.xaml -->
<Window
    x:Class="HelloOuro.MainWindow"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:ouro="using:Ouro.UI.Windows"
    Title="Hello Ouro">
    <StackPanel Padding="32" Spacing="16">
        <ouro:OuroTextField x:Name="ItemName" AutomationProperties.AutomationId="input.name" Label="Item" Placeholder="oat milk" />
        <ouro:OuroButton x:Name="AddButton" />
        <TextBlock x:Name="Result" AutomationProperties.LiveSetting="Polite" />
    </StackPanel>
</Window>
```

The button takes its label, its description and its UI Automation id from the action. A field has an id only when you give it one, as here:

```csharp
// MainWindow.xaml.cs
using HelloOuro.Actions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace HelloOuro;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddButton.Runtime = new OuroActionRuntime(OuroActions.Catalog, ShoppingHandler.Handle)
        {
            Confirm = OuroPerson.Dialog(() => Content.XamlRoot),
        };
        AddButton.Action = OuroActions.AddShoppingListItem;
        AddButton.Input = () => new() { ["name"] = ItemName.Text };
        AddButton.Ran += (_, outcome) => Say(outcome.State == OuroOutcomeState.Done
            ? $"Added {ShoppingHandler.Items[^1]}. {ShoppingHandler.Items.Count} on your list."
            : outcome.Summary);
    }

    private void Say(string words)
    {
        Result.Text = words;
        // A screen reader speaks a live region only when it is told the words changed.
        FrameworkElementAutomationPeer.CreatePeerForElement(Result).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
```

That's the whole app. Open it with:

```sh
dotnet run
```

`Confirm` asks the person before a consequential action an agent prepared. To keep a record of every call, give the runtime `new OuroJsonlAudit(path)` as its third argument.

### Know whether it worked

An app can say what somebody did, whether it worked and how long it took, in the same small report as [web](https://ui.ouroboros.bot/docs/action-reports/) and Apple. Plug in one function where the app starts, then wrap the few actions you want to know about:

```csharp
OuroReports.OnActionReport(report => counts.Add(report));

await OuroReports.ReportAction("recipe-save", () => SaveAsync(recipe));
```

Each report, as JSON, looks like this. `outcome` is `worked`, `failed` or `cancelled`:

```json
{ "action": "recipe-save", "outcome": "worked", "ms": 412 }
```

- **Nothing leaves until you plug something in.** The kit names and calls no analytics service. `OnActionReport` returns a function that unplugs yours.
- **What somebody typed stays out.** An action's name has to be a constant, so a variable there stops the build (`CA1857`). A name is lower-case words joined by `-` or `_`, starting with a letter, up to 40 characters, with no three digits together. Anything else is reported as `other`.
- **Your action stays as it was.** You get its own answer or its own error, and a plugged-in function that fails loses only its report. It runs on the thread the action ended on, so switch to the window's before you touch a control.

It worked when your function finishes. It failed when that throws, or answers `false`, a refused `HttpResponseMessage` or an `OuroOutcome` that failed, was refused or didn't fit. When your answer says no another way, pass `worked`:

```csharp
await OuroReports.ReportAction("recipe-save", () => SaveAsync(recipe), worked: answer => answer.Saved);
```

A cancelled task is `cancelled`, and so is an `OuroOutcome` that was cancelled or that the person declined. A `TimeoutException`, or an `HttpClient` that ran out of time, is `failed`. A `CancellationTokenSource` with a time limit looks like somebody's stop, so if your function uses one, also pass the token that only the person cancels: `cancellation: stop.Token`.

An `OuroButton` with an `Action` runs it for you, so wrap the work in your handler's `case`. An agent's calls run there too and are counted with people's.

When the result arrives somewhere else in your code, start the report first in the press's handler and finish it where you learn the result. Only the first finish counts:

```csharp
var finish = OuroReports.StartActionReport("recipe-save");
// where the answer arrives
finish(answer.Saved ? OuroActionOutcome.Worked : OuroActionOutcome.Failed);
```

When your app is trying two versions, pass the one the person saw, as `saw: new("save-words", "short")`, and the report names both.

### Try the sample

Ouro Shop is the kit's sample app. To install it, download the `.msix` and the `.cer` from the [newest release](https://github.com/ourostack/ouro-ui-windows/releases/latest). It needs the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64). The package is signed with a certificate made for that release alone, so Windows installs it only after you trust that certificate. In PowerShell as an administrator, in a folder that holds only those two files:

```powershell
Get-Item OuroShop-*.cer | Import-Certificate -CertStoreLocation Cert:\LocalMachine\TrustedPeople
Add-AppxPackage (Get-Item OuroShop-*.msix)
```

To remove the app and every Ouro Shop certificate, in PowerShell as an administrator:

```powershell
Get-AppxPackage Ouro.Shop | Remove-AppxPackage
Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq "CN=Ouro Shop Sample" | Remove-Item
```

The list lives in memory. The app and its MCP server are two processes, so each has its own list, and Ouro Shop never sends or orders anything.

### Draw an agent's card: Ouro's composed tree

Windows draws Ouro's composed tree natively, as web and Apple do: the interface an agent composes for a person, as validated data, limited to your catalog, where every button is one of your declared actions with its consent class. Generate your catalog from your actions with `node ouro/ouro-a2ui-catalog.mts catalog my.actions.mts catalog.json`. The agent sends the tree in an MCP tool result's `structuredContent.ouro` (core's `mcpAppTreeResult`). Read it with `OuroJson.Read`; `OuroComposedSurface` draws it only once it validates against that catalog:

```csharp
var catalog = OuroComposedCatalog.Load(JsonNode.Parse(File.ReadAllText("catalog.json")));
var surface = new OuroComposedSurface
{
    OnPress = (press, _) => runtime.InvokeAsync(new OuroCall(press.Action, press.Input, OuroDoor.Person) { Caller = "person", Origin = press.Origin }),
    OnHandoff = handoff => OpenScreenFor(handoff.Action),
};
var problems = surface.Show(catalog, OuroComposedResult.From(toolResult)!);   // empty, or why nothing was drawn
```

- Read and write buttons press at once.
- A consequential button opens a dialog with each prepared value under its label, and the id beside a name. Only an id field shows a name; every other row shows exactly what will be sent, and the surface refuses a tree whose sheet doesn't, or whose button carries an input the catalog doesn't declare. It presses only when the person confirms; Cancel is the default.
- A press carries its origin for the audit; for a confirmed action it is the press that confirmed. It is a hint, never proof of who acted.
- A person-only button calls `OnHandoff` and never presses.
- Fields (TextField, Checkbox, Select) start from the tree's data model and write the person's answers back. A button input bound to a field (`{"@path": "/x"}`) sends what they entered.
- Every component is drawn with Ouro HX's look and follows light, dark, a contrast theme, the text size and the animation setting. TextField, Checkbox, Separator, DescriptionList, Card, Badge and Button are the kit's own controls. Heading, Text, Image, List, Alert, Stack and Select are drawn in the surface from core's tokens. UI Automation reads headings with their level, images by their description and lists as lists.

To change a card it already showed, the agent sends only what changed: an update `{ nodes?, data? }` in `structuredContent.ouro.update` (core's `mcpAppTreeUpdateResult`). `surface.Show(catalog, OuroComposedResult.From(toolResult)!)` applies it to the card drawn now, and `surface.Update(update)` does the same from code.

- Each node replaces the card's one node with its id. Each `{ path, value }` sets the data model at a JSON pointer, and `null` deletes.
- It applies all or nothing. An id the card lacks, an id a template's instances share, an unsafe path, or a result that fails the checks gives the same short alert as an invalid tree. The last card stays hidden with what the person entered, so a corrected update applies to it.
- What the person entered stays, except where the update set the value or changed the list item it sits in.

`OuroComposed` in `Ouro.Actions` is core's `composed.mts` in C#: `ValidateTree`, `ActionButtonProps`, `ResolveButton`, `PersonPress`, `ApplyTreeUpdate`, `KeepAnswers` and JSON Pointer reads and writes (`OuroPointer`), for code off Windows too.

Its limits:

- **A2UI** has its own limits, in Agent cards above.
- **The surface is the person's.** It has no way for an agent to press a button; agents run actions through their own doors (App Actions, the MCP server). Like any Windows button, UI Automation can still press one, as with person-only buttons below.
- **Pictures load only from `https` URLs**, so an agent's card never shows a file from the person's machine.
- **No pointer names `__proto__`, `constructor` or `prototype`.** C#'s JSON objects have no prototype, but the surface refuses such a field or bound input, and `OuroPointer.Set` writes nothing through one, so Windows refuses the same trees every other kit does.

The MCP server is three lines (`samples/OuroShop/OuroShop.Mcp/Program.cs`). An App Action launch is `OuroAppActionUri.Read(catalog, uri)` passed to the same runtime.

## How it's checked

CI runs on the free `windows-latest` runner (`.github/workflows/ci.yml`):

- `actions` (Ubuntu): what [Declare your actions](#declare-your-actions) says, with its own files and the package alone (`tools/newcomer`); the runtime and both doors; the A2UI adapter against core's 21 A2UI conformance cases, each giving exactly its expected trees or problems; the composed tree against core's conformance cases, which every valid tree must pass and every forged one (a relabelled button, a loosened consent, a dropped confirm sheet, input on a person-only action, an unknown component) must fail, and core's tree update cases, each giving its tree and data or its problems; and the colour rules over every theme core ships: every tone and variant reads at 4.5:1 or better in all 6 themes, light and dark.
- `nvda`: starts NVDA through Guidepup on windows-latest, opens Ouro Shop's tables page and prints one `NVDA case` line each for what NVDA says on a sortable column header ("Serves, header item"), the sorted column ("Serves, sorted descending, header item") and linked rows, including their positions ("Braised short ribs, button, 1 of 2" and "Herb salad, button, 2 of 2"). It then opens a dialog and listens for its title, its description and the control focus lands on, in that order, at a select for its chosen option, and at a list for each row's title, once, as Tab reaches it. A case that doesn't hear its phrase fails the job. The linked-row check does not prove individual cells' row and column coordinates.
- `windows`: six `windows-part` jobs share the work below over as many machines, each building the kit for itself, and `windows` puts their evidence together and judges it, so a pull request has its answer in minutes. Together they do this: it builds, packages and installs the MSIX, builds and presses the window in [Use it](#use-it) from the packages alone (`tools/newcomer`), checks that UI Automation is loaded as soon as an app uses the kit (`tools/startup`), then reads the window through UI Automation in light, dark, a contrast theme, with animations off and with text at 225%. It opens every case in the specs of the components the kit ships (`--page cases`), presses each key the specs name and walks the page with Tab and Shift+Tab, and reads its tree in every theme and mode (`tools/walk`). It replays core's behaviour cases for Button, Switch, Select and Dialog with real keys, clicks and UI Automation, and prints a `behaviour <component>/<case>: pass` line for each (`tools/replay.mts`). It runs core's list journey (`--page journey`), reads the screen after each step, and fails on any difference from web's reading that the journey doesn't list as a Windows convention ([a native screen reads as its web version](https://github.com/ourostack/ouro-ui-core/blob/main/standard/hx/same-screen.md)), and on any change from the reading accepted before (`tools/journey.mts`). It checks every claim core makes for each component (`tools/claims.mts`), draws Ouro Shop's composed card and presses it as a person would (`tools/composed.ps1` and `tools/composed.mts`: what UI Automation reads for every component, fields writing the data model, a run, a confirm and its Cancel, a handoff that sends nothing, and the agent's updates: one that keeps what the person typed, one refused with the short alert, and the good one again), then draws the same card from A2UI messages and checks that UI Automation reads it exactly as the composed card and that its presses send A2UI's action message (`tools/a2ui.ps1`), samples pixels against what each control reports it drew, runs the X-ray (`tools/xray.mts`) that agents and people see the same actions, answers the MCP server's confirmation dialog, and measures launch time, memory and press latency. The run's `windows-evidence` artifact holds the screenshots and tables.

**What the free runner can't show.** It is Windows Server: no App Actions runtime, no On-device Agent Registry and no Mica. CI proves the package registers both doors and that they behave; it can't prove Windows lists them to agents. A Windows 11 client check (build 26220.7262 or later) would add the system App Actions catalog, `odr.exe mcp list`, an agent calling through the registry, and Mica in the screenshots.

## Where Windows differs from the spec

- Card and Item call core's `size` `Density` (Medium, Small), and their `Variant` is an `OuroFrame` (Outline, Plain), so the names stay clear of WinUI's own `Frame` control.
- Under a contrast theme the controls draw the person's system colours, not the theme's (as Windows asks). Status tones then look alike, so their meaning must also be in words.
- A busy Button says it is unavailable and takes no press while its action runs, but keeps focus and its place in the tab order, so the person who pressed it isn't moved, and a screen reader can still put focus on it.
- A name is checked when the control is on screen, not by the compiler: XAML can't make a property required. In a debug build of your app, or with `OuroUI.ChecksNames = true`, a control with no name, or one a person couldn't say, throws and says what to fix.
- TextField: `IsMultiline` (several lines) and the `Number` type are Windows' own, for the composed tree's fields.
- Switch: a Button with the Toggle pattern, as WinUI's ToggleSwitch is. Its thumb stretches while pressed, never with Windows animations off. Select: a WinUI ComboBox, so its list opens as a flyout and its options are 44 epx tall. Field: names any control that has no label of its own, through LabeledBy and help text. Checkbox: mixed is WinUI's `IsChecked = null`. Separator: the default tone, Secondary, draws the border colour; another tone colours the line and its label.
- Button: `PressOrigin` says in a Click handler whether the press came by keyboard, pointer or assistive technology. It is a hint, never proof of a person: any program that drives UI Automation reads as assistive technology, and so does a `KeyboardAccelerator` on the button, which [WinUI presses through UI Automation](https://learn.microsoft.com/windows/apps/develop/input/keyboard-accelerators).
- DescriptionList: details are words, not views.
- Tabs: a templated control that follows WinUI's TabView and Pivot semantics (a Tab of TabItems), with no close or add buttons. Every tab is at least 44 epx tall, not the spec's 36 for a mouse, because the claim check runs with a mouse and holds every control to 44.
- TabBar: a bottom bar is a phone pattern, so on a desktop use a sidebar; the bar is a List of ListItems with SelectionItem, as the spec says. Its items are at least 64 epx tall, and the accessory is a 48 epx circle.
- Sidebar: built on NavigationView's meaning, with the 64 epx rail as its compact pane; the list is a List of ListItems with SelectionItem, a heading is a Header item and a group has ExpandCollapse, as the spec says. Every row is at least 44 epx tall, not the spec's 36, because the touch claim holds each control to 44.
- ItemGroup: a List named by its label with a ListItem per row, so a screen reader reads each row once; an ordered group adds each row's place ("Lemon orzo, 2 of 3"). With no rows and an empty message, the message replaces the list and is a Text. Focus stays on the same control when the rows are rebuilt, and moves to the row that took the place of a removed one.
- SwipeActions: a Group named by the row's label, with a Button ("Actions for {label}" unless the app names it) that opens a menu of every action, so a swipe is never the only way; the swipe itself works by touch: a slow swipe past half the actions' width, or a flick toward them, leaves them open to press, and a swipe past 60% of the row's width runs that side's first action. A row that is already open runs it only when dragged at least 40 further, and actions wider than the row leave 44 of it in view. The gesture is the kit's own, because WinUI's SwipeControl throws on an Execute side with several items ("Execute items should only have one item", [SwipeItems.cpp](https://github.com/microsoft/microsoft-ui-xaml/blob/9b26be93cdad10cc507d97f86d8cc08217348ba5/controls/dev/SwipeControl/SwipeItems.cpp#L22-L27)) and its Reveal mode never runs one; `OuroSwipeRules` holds the distances, with tests. A tap on an open row, a press outside it, a scroll or Escape closes it, and the row takes all the width its parent offers. An action that removes the row moves focus to the row that took its place, or the one before when it was last.
- ConversationList: a Group named by the list's label over a WinUI ListView that builds only the rows in view. Each row is a ListItem named by its title, "Unread" when it has new messages, its time and preview, and "current" for the open one, with a "More options for {title}" button when the app gives a menu (`RowMenu`, or a handler for `MoreRequested`). The list is one tab stop that lands on the open row; Home and End go to the ends, Right reaches a row's button and Left comes back, and Enter opens a row or a section heading. Focus stays on its row when the list is rebuilt. With no rows it shows its empty message instead.
- Message: a ListItem named "Author, time, text" and, when it has not gone through, "Not sent" or "Sending". It is not a tab stop. The person's own messages sit at the end in the primary colour, others' at the start on the muted fill, and the app's notes are centred with no bubble. A failed message is drawn in the destructive colour. A bubble takes at most 80% of the row. A continued message leaves the name and time out of the picture but keeps them in the spoken name.
- ReactionBar: a Group named by its label, not a tab stop, with one Button per reaction named "Like, 3" that has the Toggle pattern (On when it is the person's own, tinted with the accent), then the plus button when it is shown. Each is its own tab stop and at least 44 by 44 epx though a pill is drawn 28 epx tall. The pills wrap onto more rows when the text size leaves no room. A press raises `React` with the reaction's key and changes nothing itself; the app adds or removes the person's own. Disabled keeps the counts readable.
- MessageList: a List named by its label, its messages ListItems in order, never tab stops, opening at the newest message with 8 epx between them. A message from someone else that arrives after the list is in use raises one polite UIA notification, "author: text" (not an interruption); the person's own and the history it opened with raise none, and older messages loaded above announce nothing. A "Jump to latest" button appears once the reader scrolls up, and a "Load older messages" button sits above the first message when `HasOlder` is set; both are at least 44 by 44 epx and reachable by Tab. The list itself is a tab stop only while it has more than it shows, so the arrows, Page Up and Home scroll it. `LoadOlder` and `NewMessage` are its events.
- Composer: a Group named by its label holding an Edit (Value pattern) named by the label and a Send button, never a tab stop itself; Tab goes to the box, then Send. The frame is at least 44 epx tall with one focus ring around it, the box grows to `MaxRows` (10) and then scrolls, and Send is at least 44 by 44 epx and keeps its name while `Sending`, when "Sending" is announced once. Enter sends and Shift+Enter adds a line; with `SendOn = "modenter"` Ctrl+Enter sends and Enter adds a line. Nothing sends while an input method is composing, while sending, with a `SendDisabledReason` set (only Send is disabled; the reason shows under the box and is the Edit's help text) or when the composer is disabled. `Send` carries the text and the app clears `Value`; `ValueChange` is the other event.
- Reorderable: a Group named by the list's label over a WinUI ListView that takes drags; each row has a handle Button ("Reorder {row}", then the reason when the order is locked) that opens a menu of moves, so a drag is never the only way. A handle takes Space to pick the row up, the arrows to move it, Space to drop it and Escape to put it back. Every move is announced with its place, and focus stays on the moved row's handle.
- UpdateSurface: a Group named "Update status" for the app's own update state. It presents check, download, relaunch, back and release actions; reports progress; keeps Check for updates in place while checking and has no primary action while installing; announces state changes politely; and moves focus from a removed action to the first remaining button or to the surface when none remains. The app owns every update action and supplies the matching handlers. On the first launch after its updater installs a version, the app calls `OuroUpdateConfirmation.AnnounceUpdatedAsync` with its window-spanning grid, app name and version. It shows and announces a five-second confirmation without taking focus, at most once per process. The app owns the first-launch signal; if the host is not loaded or visible, retry when it is. `OuroUpdateRules` and `OuroUpdateSurface` expose the pure state decisions and the public surface API.
- Ring (a preview, as core's [Turn](https://github.com/ourostack/ouro-ui-core/blob/main/standard/hx/turn.md) rule is: it may change without notice until an app has shipped with it on iPhone, Android and the web): things round a centre, turned until one clicks into place at the top, such as a size picker. A List named by the ring's label, with the Selection pattern, of ListItems named by their words that a screen reader or an agent can select. A finger, a pen or a mouse turns it; let go with speed and it coasts, then settles on Turn's spring, with a light tick each time a new thing reaches the top where the pen or the device can make one, and none where it can't. A tap on a thing turns it to the top the short way. The ring is one tab stop, on the chosen thing; the arrow keys and Home and End choose another and move focus with it, so a screen reader says it. With Windows' animations off it doesn't coast, and eases to its stop. `OuroTurn` is core's rule in C# and passes core's `turn.cases.json`; what an app's wheel looks like stays in the app.
- Person-only actions: UI Automation can press their buttons. Requiring Windows Hello first is built and off; [docs/person-check.md](docs/person-check.md) is the open decision.

## How the kits fit together

- **Web** (`ourostack/ouro-ui`) is the build-once layer that runs everywhere.
- **Native** is one kit per platform in that platform's own toolkit: SwiftUI on Apple (`ourostack/ouro-ui-apple`), this kit on Windows, Compose on Android.
- The kits share **only the core**: tokens, `defineAction` with its consent classes, the claims and the component specs. They never share rendering.

## License

MIT
