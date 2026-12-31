using System.Globalization;
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

internal sealed class OuroScreenTextFieldState
{
    private const long MaxEdit = 999_999_999_999_999;
    private (long Edit, string Text)? deferred;
    private bool initialized;

    public string Text { get; private set; } = "";

    public long Edit { get; private set; }

    public long TreeEdit { get; private set; }

    public bool IsComposing { get; private set; }

    public bool ReceiveTree(string? text, string? edit)
    {
        var answered = ParseEdit(edit);
        var value = text ?? "";
        if (!initialized)
        {
            initialized = true;
            Edit = TreeEdit = answered;
            Text = value;
            return true;
        }

        TreeEdit = answered;
        if (answered != Edit)
        {
            deferred = null;
            return false;
        }
        if (IsComposing)
        {
            deferred = (answered, value);
            return false;
        }

        deferred = null;
        var changed = Text != value;
        Text = value;
        return changed;
    }

    public bool UserChanged(string text)
    {
        if (Text == text) return false;
        Text = text;
        if (Edit < MaxEdit) Edit++;
        deferred = null;
        return true;
    }

    public void CompositionStarted() => IsComposing = true;

    public bool CompositionEnded()
    {
        IsComposing = false;
        if (deferred is not { } echo || echo.Edit != Edit || TreeEdit != Edit) return false;
        deferred = null;
        var changed = Text != echo.Text;
        Text = echo.Text;
        return changed;
    }

    public OuroScreenEvent? Change(string id) =>
        !IsComposing && initialized && TreeEdit != Edit
            ? new OuroScreenEvent(id, "change", new JsonObject { ["text"] = Text, ["edit"] = JsonValue.Create(Edit) })
            : null;

    private static long ParseEdit(string? edit) =>
        long.TryParse(edit, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
