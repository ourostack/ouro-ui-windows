using System.Globalization;
using System.Text;

namespace Ouro.UI.Windows;

internal static class OuroCode
{
    public static string Digits(string text, int length)
    {
        var digits = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) != UnicodeCategory.DecimalDigitNumber) continue;
            digits.Append((char)('0' + (int)Rune.GetNumericValue(rune)));
            if (digits.Length == length) break;
        }
        return digits.ToString();
    }

    public static string Paste(string current, string text, int start, int selected, int length)
    {
        var digits = Digits(text, length);
        if (digits.Length == length) return digits;
        if (digits.Length == 0) return current;
        return Digits(current.Remove(start, selected).Insert(start, digits), length);
    }
}
