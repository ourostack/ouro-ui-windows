// The page core's behaviour cases are replayed on (--page behaviour --specs <folder> --case <spec>/<case id>): the case's start, drawn from the properties and
// slots of the spec case it starts from, with the button that opens it beside a panel. The line at the top, case.events, says each event the app heard as core's
// replay reads it. tools/walk presses it and tools/replay.mts compares what it saw with the case.
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Ouro.Actions;
using Ouro.UI.Windows;
using OuroShop.Actions;

namespace OuroShop;

internal sealed class BehaviourCases
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Grid host = new();
    private readonly TextBlock events = new() { Text = "0 page: no events yet", TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
    private readonly List<string> heard = [];
    private readonly string at;

    public static Grid Page(Brush background, string specs, string at)
    {
        var drawn = new BehaviourCases(specs, at);
        drawn.host.Background = background;
        return drawn.host;
    }

    private BehaviourCases(string specs, string at)
    {
        this.at = at;
        var name = at[..at.IndexOf('/')];
        var spec = JsonNode.Parse(File.ReadAllText(Path.Combine(specs, $"{name}.spec.json")))!;
        var behaviour = spec["behaviour"]!.AsArray().First(b => (string?)b!["id"] == at[(name.Length + 1)..])!;
        var start = spec["cases"]!.AsArray().First(c => (string?)c!["id"] == (string?)behaviour["start"]!["case"])!;
        AutomationProperties.SetAutomationId(events, "case.events");
        host.Children.Add(new StackPanel
        {
            Spacing = 24, Padding = new Thickness(32), MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left,
            Children = { events, Id(new OuroButton { Label = "Start" }, "start"), Draw(name, start, behaviour["start"]!["opener"]), Id(new OuroButton { Label = "End" }, "end") },
        });
    }

    private static T Id<T>(T e, string id) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(e, id);
        return e;
    }

    private void Hear(JsonObject fired)
    {
        heard.Add($"{heard.Count + 1} {at}: {fired.ToJsonString(Plain)}");
        events.Text = string.Join("\n", heard.TakeLast(12));
    }

    private FrameworkElement Draw(string spec, JsonNode start, JsonNode? opener)
    {
        var props = start["props"]!;
        string Words(string prop, string fallback = "") => (string?)props[prop] ?? fallback;
        bool Is(string prop) => (bool?)props[prop] ?? false;
        string? Slot(string slot) => (string?)start["slots"]?[slot];
        void Changed(JsonNode? value) => Hear(new() { ["event"] = "change", ["value"] = value });
        switch (spec)
        {
            case "button":
            {
                var button = new OuroButton { Label = Words("label"), HorizontalAlignment = HorizontalAlignment.Left };
                if (props["action"] is { } action) button.Action = OuroActions.Catalog.Find((string)action!);
                button.Click += (_, _) => Hear(new() { ["event"] = "press", ["origin"] = OuroComposed.OriginName(button.PressOrigin) });
                return button;
            }
            case "switch":
            {
                var turn = new OuroSwitch { Label = Words("label"), Description = Words("description"), IsRequired = Is("required"), IsOn = Is("checked") };
                turn.Checked += (_, _) => Changed(true);
                turn.Unchecked += (_, _) => Changed(false);
                return turn;
            }
            case "select":
            {
                var choose = new OuroSelect
                {
                    Label = Words("label"), Placeholder = Words("placeholder"), Description = Words("description"), Error = Words("error"), IsRequired = Is("required"), Value = Words("value"),
                    // A slot that is a list holds its items' words, and an option's value is its words in lower case (core's behaviour.md).
                    Options = (Slot("options") ?? "").Split(", ").Select(o => new OuroSelectOption(o.ToLowerInvariant(), o)).ToList(),
                };
                choose.Changed += (_, value) => Changed(value);
                return choose;
            }
            case "dialog":
            {
                var open = new OuroButton { Label = (string)opener!["name"]!, Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left };
                open.Click += (_, _) =>
                {
                    OuroButton? Stop(string slot) => Slot(slot) is { } words ? Id(new OuroButton { Label = words, Tone = OuroTone.Secondary, Variant = OuroVariant.Outline }, $"slot.{slot}") : null;
                    var dialog = Id(new OuroDialog { Title = Words("title"), Description = Words("description"), HideTitle = Is("hideTitle"), CloseLabel = Words("closeLabel", "Close"), PanelContent = Stop("content"), Footer = Stop("footer") }, "case.panel");
                    dialog.Closed += (_, reason) => Hear(new() { ["event"] = "close", ["reason"] = reason switch { OuroCloseReason.Escape => "escape", OuroCloseReason.Button => "close-button", _ => "outside-press" } });
                    OuroOverlay.Show(host, dialog);
                };
                return open;
            }
            case "sheet":
            {
                void Show()
                {
                    var sheet = Id(Cookbooks.Sheet(Words("title"), Slot("content")!, () => Hear(new() { ["event"] = "press" })), "case.panel");
                    sheet.Closed += (_, reason) => Hear(new() { ["event"] = "close", ["reason"] = reason switch { OuroCloseReason.Drag => "drag", OuroCloseReason.Escape => "escape", OuroCloseReason.Button => "close-button", _ => "outside-press" } });
                    OuroOverlay.Show(host, sheet);
                }
                if (opener is null)
                {
                    // The case starts with the sheet open, over a page that has loaded.
                    var page = new TextBlock { Text = "Recipe" };
                    page.Loaded += (_, _) => Show();
                    return page;
                }
                var open = new OuroButton { Label = (string)opener["name"]!, Tone = OuroTone.Secondary, Variant = OuroVariant.Outline, HorizontalAlignment = HorizontalAlignment.Left };
                open.Click += (_, _) => Show();
                return open;
            }
            default:
                throw new ArgumentException($"{at}: this page can't draw a {spec}. Fix: add it to BehaviourCases.Draw.");
        }
    }
}
