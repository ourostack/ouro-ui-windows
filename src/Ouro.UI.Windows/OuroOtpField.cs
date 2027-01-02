using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Ouro.UI.Windows;

/// <summary>A labelled one-time code, in one native Edit with the Value pattern. Windows accepts typing and paste, not SMS offers.</summary>
public sealed partial class OuroOtpField : UserControl
{
    internal OuroTextField Field { get; } = new() { Type = OuroTextFieldType.Number, CodeLength = 6 };

    public OuroOtpField()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        Content = Field;
        RegisterPropertyChangedCallback(IsEnabledProperty, (_, _) => Field.IsEnabled = IsEnabled);
        RegisterPropertyChangedCallback(AutomationProperties.AutomationIdProperty, (_, _) => AutomationProperties.SetAutomationId(Field, AutomationProperties.GetAutomationId(this)));
        Loaded += (_, _) => AutomationProperties.SetAutomationId(Field, AutomationProperties.GetAutomationId(this));
        Field.TextChanged += (_, text) => TextChanged?.Invoke(this, text);
    }

    /// <summary>What the code is, shown above it and spoken by assistive technology.</summary>
    public string Label { get => Field.Label; set => Field.Label = value; }
    /// <summary>The code's ASCII digits.</summary>
    public string Value { get => Field.Text; set => Field.Text = OuroCode.Digits(value, Length); }
    /// <summary>How many digits, six on an app's own screen.</summary>
    public int Length
    {
        get => Field.CodeLength;
        set
        {
            if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
            Field.CodeLength = value;
            Value = Value;
        }
    }
    /// <summary>Supporting words read after the label.</summary>
    public string Description { get => Field.Description; set => Field.Description = value; }
    /// <summary>What is wrong, read before the description and drawn under the code.</summary>
    public string Error { get => Field.Error; set => Field.Error = value; }
    /// <summary>The label and spoken name say the code is required.</summary>
    public bool IsRequired { get => Field.IsRequired; set => Field.IsRequired = value; }
    /// <summary>Hide the written label, keeping its spoken name.</summary>
    public bool HideLabel { get => Field.HideLabel; set => Field.HideLabel = value; }
    /// <summary>The code changed, by a person or the app. A screen numbers and reconciles these edits.</summary>
    public event EventHandler<string>? TextChanged;
    /// <summary>Puts focus in the one native code field.</summary>
    public bool FocusInput(FocusState state) => Field.FocusInput(state);
}
