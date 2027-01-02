// What a person has typed in one of a screen's text fields, apart from drawing it (core's Screen.TextField, decision
// 2026-12-29-screen-components.md, 9). The field shows each edit at once and numbers it. A tree's text is an answer to the edit it
// names, so it is taken only when that is the latest edit, and never while a word is half composed.
// Plain .NET, so it is tested off Windows (tests/Ouro.Tests/ScreenTypingTests.cs).
using System.Globalization;
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

/// <summary>What one text field holds, the number of its latest edit, and what the app has been told of it.</summary>
internal sealed class OuroScreenTyping(string id)
{
    // Fifteen digits, which every platform's numbers hold exactly.
    private const long LastEdit = 999_999_999_999_999;
    private bool appeared;
    // The newest tree's text, and the edit it answers.
    private string answer = "";
    private long answered;
    private long sent;

    /// <summary>The field's id in the tree.</summary>
    public string Id => id;

    /// <summary>What the field shows.</summary>
    public string Text { get; private set; } = "";

    /// <summary>The number of the person's latest edit.</summary>
    public long Edit { get; private set; }

    /// <summary>Whether a word is half composed, as in Japanese.</summary>
    public bool Composing { get; private set; }

    /// <summary>Whether the latest edit has never been sent.</summary>
    public bool Unsent => sent != Edit;

    /// <summary>Whether the latest edit goes before anything else the app is told. One that was sent goes again until a tree answers it, as an app that started again has lost it.</summary>
    public bool Owed => Unsent || (Edit != 0 && answered != Edit);

    /// <summary>A new tree holds the field. True when what it shows changed.</summary>
    public bool Take(string text, string edit)
    {
        answer = text;
        answered = long.TryParse(edit, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        if (appeared) return TakeAnswer();
        appeared = true;
        Edit = sent = answered;
        Text = text;
        return true;
    }

    /// <summary>The person changed the text. False when it is what the field held already.</summary>
    public bool Type(string text)
    {
        if (text == Text) return false;
        Text = text;
        if (Edit < LastEdit) Edit++;
        return true;
    }

    /// <summary>A word is being composed.</summary>
    public void Compose() => Composing = true;

    /// <summary>The word is finished. True when what the field shows changed, to an answer that came meanwhile.</summary>
    public bool Composed()
    {
        Composing = false;
        return TakeAnswer();
    }

    /// <summary>The change that tells the app of the latest edit, which has then been sent: the words as they stand, even in a half-composed word.</summary>
    public OuroScreenEvent Change()
    {
        sent = Edit;
        // Parsed, so that the app can read it as an int, a long or a double.
        return new OuroScreenEvent(id, "change", new JsonObject { ["text"] = Text, ["edit"] = JsonNode.Parse(Edit.ToString(CultureInfo.InvariantCulture)) });
    }

    private bool TakeAnswer()
    {
        if (Composing || answered != Edit || Text == answer) return false;
        Text = answer;
        return true;
    }
}
