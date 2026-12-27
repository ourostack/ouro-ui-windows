// The button and list of an OuroSelect. WinUI's own ComboBox doesn't give UI Automation the Value pattern the spec asks for, so a program that asked a select
// what was chosen got no answer (found by core's behaviour cases, #101).
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace Ouro.UI.Windows;

/// <summary>The combo box inside <see cref="OuroSelect"/>, whose value to UI Automation is the chosen option's words. Use <see cref="OuroSelect"/> in an app.</summary>
public sealed partial class OuroSelectBox : ComboBox
{
    private string said = "";

    public OuroSelectBox() => SelectionChanged += (_, _) =>
    {
        var (before, now) = (said, Words(SelectedItem));
        said = now;
        if (before != now) FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, now);
    };

    internal static string Words(object? option) => (option as ComboBoxItem)?.Content as string ?? "";

    protected override AutomationPeer OnCreateAutomationPeer() => new OuroSelectBoxAutomationPeer(this);
}

/// <summary>A combo box whose value is the chosen option's words, empty when none is. Setting it chooses the option with those words.</summary>
public sealed partial class OuroSelectBoxAutomationPeer(OuroSelectBox owner) : ComboBoxAutomationPeer(owner), IValueProvider
{
    public new bool IsReadOnly => !owner.IsEnabled;

    public new string Value => OuroSelectBox.Words(owner.SelectedItem);

    public new void SetValue(string value)
    {
        if (!owner.IsEnabled) throw new InvalidOperationException("The select is disabled, so its choice can't change.");
        owner.SelectedItem = owner.Items.FirstOrDefault(o => OuroSelectBox.Words(o) == value) ?? throw new ArgumentException($"No option says \"{value}\". Fix: use the words of one of the select's options.", nameof(value));
    }

    protected override object GetPatternCore(PatternInterface patternInterface) => patternInterface == PatternInterface.Value ? this : base.GetPatternCore(patternInterface);
}
