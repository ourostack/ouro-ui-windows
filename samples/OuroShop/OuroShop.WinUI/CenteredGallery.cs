// A welcome page with its picture, title and words in the middle (core's Screen.Centered). --page screen-centered shows it, in Arabic and read from
// the right with --direction rtl, and tools/centered.ps1 takes its pictures. The picture is a part of the app's own until the kit draws
// Screen.Picture (#221).
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Ouro.Actions;
using Ouro.UI.Windows;

namespace OuroShop;

internal static class CenteredGallery
{
    /// <summary>A screen's catalog with the two parts of the app's own that core's centred cases need here.</summary>
    public static readonly OuroScreenCatalog Catalog = OuroScreenRules.Catalog(new JsonObject
    {
        ["App.Picture"] = Part("A picture.", "label"),
        ["App.Tile"] = Part("A square of colour.", "paint"),
    });

    private static JsonObject Part(string description, string prop) => new()
    {
        ["description"] = description, ["events"] = new JsonObject(),
        ["props"] = new JsonObject { [prop] = new JsonObject { ["description"] = "What it shows.", ["type"] = new JsonObject { ["kind"] = "string" } } },
    };

    public static JsonObject Node(string id, string component, JsonObject props, params JsonNode[] children) =>
        new() { ["id"] = id, ["component"] = component, ["props"] = props, ["children"] = new JsonArray(children) };

    public static JsonObject Words(string id, string text) => Node(id, "Text", new JsonObject { ["text"] = text });

    public static JsonObject Title(string text, int level = 1) => Node("title", "Heading", new JsonObject { ["text"] = text, ["level"] = level });

    public static JsonObject Later(string label) => Node("later", "Screen.Button", new JsonObject { ["label"] = label, ["variant"] = "plain" });

    public static JsonObject Hand(string label) => Node("hand", "App.Picture", new JsonObject { ["label"] = label });

    /// <summary>A screen that draws those two parts.</summary>
    public static OuroScreen Screen()
    {
        var screen = new OuroScreen();
        screen.Parts["App.Picture"] = part => new WavingHand((string)part.Node["props"]!["label"]!);
        screen.Parts["App.Tile"] = _ => new Border { Width = 120, Height = 120, HorizontalAlignment = HorizontalAlignment.Left, Background = OuroUI.Brush(0xFF7C4DFF) };
        return screen;
    }

    public static OuroScreen Page(bool arabic)
    {
        var screen = Screen();
        AutomationProperties.SetAutomationId(screen, "gallery.screen");
        if (arabic)
        {
            screen.FlowDirection = FlowDirection.RightToLeft;
            screen.Language = "ar";
        }
        var tree = Node("welcome", "Screen.Page", new JsonObject { ["title"] = arabic ? "أهلاً بك" : "Welcome", ["hideTitle"] = true },
            Node("intro", "Screen.Centered", new JsonObject(),
                Hand(arabic ? "يد تلوّح" : "A waving hand"),
                Title(arabic ? "كيف تحب أن نذكرك بتحضير العشاء كل يوم في البيت؟" : "How would you like to be reminded to cook dinner?"),
                Words("words", arabic ? "يمكنك تغيير هذا لاحقاً." : "You can change this later in Settings."),
                Later(arabic ? "ليس الآن" : "Not now")),
            Node("card", "Card", new JsonObject(), Words("why", arabic ? "معظم الناس يفضلون المساء." : "Most people like the evening.")),
            Words("note", arabic ? "يستغرق الأمر دقيقة." : "It takes a minute."));
        if (screen.Show(Catalog, tree) is { Count: > 0 } problems) throw new InvalidOperationException($"The screen doesn't validate: {string.Join("; ", problems)}");
        return screen;
    }
}

/// <summary>A waving hand, which a screen reader hears as one picture with a name.</summary>
internal sealed partial class WavingHand : UserControl
{
    public WavingHand(string name)
    {
        IsTabStop = false;
        (Width, Height, HorizontalAlignment) = (96, 96, HorizontalAlignment.Left);
        Content = new TextBlock { Text = "👋", FontSize = 64, IsTextScaleFactorEnabled = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(this, name);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer(WavingHand owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(WavingHand);

        protected override IList<AutomationPeer> GetChildrenCore() => [];
    }
}
