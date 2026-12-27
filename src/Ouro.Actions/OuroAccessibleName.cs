// Ouro HX's accessible-name rule, ported from ouro-ui-core's accessible-name.mts (the block core's composed.mts, vendored
// as vendor/core/ouro-composed.mts, carries byte for byte): what a name must be before a screen reader speaks it or voice
// control listens for it. A name is one line, holds at least one letter or number, includes the words a person sees on the
// control, and never holds a machine id. The rule's page is core's standard/hx/accessible-names.md, its claim is
// name.well-formed, and vendor/core/accessible-names.cases.json holds the cases every kit's copy passes.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ouro.Actions;

/// <summary>What can be wrong with an accessible name, in the order the rule checks it (core's <c>NameProblem</c>).</summary>
public enum OuroNameProblem
{
    /// <summary>It has no words at all. An empty name has only this problem.</summary>
    Empty,
    /// <summary>It breaks the line or holds a tab or another control character.</summary>
    NotOneLine,
    /// <summary>It holds no letter or number, so there is nothing to say.</summary>
    NoLetterOrNumber,
    /// <summary>It holds a GUID, a hex id or a random token.</summary>
    MachineId,
    /// <summary>It leaves out the words the control shows.</summary>
    VisibleWordsMissing,
}

/// <summary>A machine id found in text: its kind (<c>a GUID</c>, <c>a hex id</c> or <c>a token</c>) and the id (core's <c>MachineId</c>).</summary>
public sealed record OuroMachineId(string Kind, string Id);

/// <summary>
/// Ouro HX's accessible-name rule: whether a screen reader can speak a name and a person using voice control can say it.
/// The composed tree's validator holds every name in a tree to it, and a control can hold its own name to it.
/// </summary>
public static class OuroAccessibleName
{
    // Web's machine-id detectors (Ouro check's machine-id rule), as core writes them.
    private static readonly Regex Guid = new("(?<![A-Za-z0-9_-])[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(?![A-Za-z0-9_-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Hex = new("(?<![A-Za-z0-9_#])(?=[0-9a-f]*[0-9])(?=[0-9a-f]*[a-f])[0-9a-f]{7,}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Token = new("(?<![A-Za-z0-9_+/=-])[A-Za-z0-9+/_-]{20,}={0,2}(?![A-Za-z0-9_+/=-])", RegexOptions.CultureInvariant);

    /// <summary>
    /// The first machine id in some text, or null (core's <c>machineIdIn</c>): a GUID; a hex run of 7 or more characters
    /// with a letter and a digit, such as a commit hash; or a token of 20 or more letters and digits that switches between
    /// lowercase, uppercase and digits as a random string does. A colour (<c>#3b82f6</c>), a version, a path and a slug
    /// with a word in it pass.
    /// </summary>
    public static OuroMachineId? MachineIdIn(string text)
    {
        if (Guid.Match(text) is { Success: true } guid) return new("a GUID", guid.Value);
        if (Hex.Match(text) is { Success: true } hex) return new("a hex id", hex.Value);
        foreach (Match m in Token.Matches(text))
        {
            var t = m.Value;
            if (!t.Any(char.IsAsciiDigit) || !t.Any(char.IsAsciiLetterLower) || !t.Any(char.IsAsciiLetterUpper)) continue;
            if (t.Contains('/') && t.IndexOfAny(['+', '=']) < 0) continue;
            if (t.IndexOfAny(['-', '_']) >= 0 && t.Split('-', '_').Any(part => part.Length >= 4 && part.All(char.IsAsciiLetter))) continue;
            var switches = 0;
            for (var i = 1; i < t.Length; i++) if (Kind(t[i]) != Kind(t[i - 1])) switches++;
            if (switches >= 6 && (double)switches / t.Length >= 0.3) return new("a token", t);
        }
        return null;
    }

    private static int Kind(char c) => char.IsAsciiDigit(c) ? 0 : char.IsAsciiLetterLower(c) ? 1 : char.IsAsciiLetterUpper(c) ? 2 : 3;

    /// <summary>
    /// The words voice control listens for in some text, in order (core's <c>nameWords</c>): W3C's label-in-name algorithm
    /// (ACT rule 2ee8b8). A symbol becomes a space; the text is put in Unicode's NFKD form and lowercased, with ß read as
    /// ss, final ς as σ and dotless ı as i; words in round brackets are left out; and combining marks are dropped. A run of
    /// letters that have case, and digits, is a word; a letter of a script without case (Chinese, Thai, Hebrew) is a word
    /// by itself; anything else ends a word.
    /// </summary>
    public static IReadOnlyList<string> Words(string text)
    {
        var plain = new StringBuilder(text.Length);
        // Half a surrogate pair is no letter, so it ends a word as a symbol does; .NET can't normalize one.
        foreach (var r in text.EnumerateRunes())
            if (r == Rune.ReplacementChar || IsSymbol(Rune.GetUnicodeCategory(r))) plain.Append(' ');
            else plain.Append(r.ToString());
        var folded = plain.ToString().Normalize(NormalizationForm.FormKD).ToLowerInvariant().Replace("ß", "ss").Replace('ς', 'σ').Replace('ı', 'i');
        var words = new List<string>();
        var word = new StringBuilder();
        void End()
        {
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }
        foreach (var r in WithoutBrackets(folded).EnumerateRunes())
            switch (Rune.GetUnicodeCategory(r))
            {
                case UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark:
                    break;
                case UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                    or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber:
                    word.Append(r.ToString());
                    break;
                case UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter:
                    End();
                    words.Add(r.ToString());
                    break;
                default:
                    End();
                    break;
            }
        End();
        return words;
    }

    private static bool IsSymbol(UnicodeCategory c) => c is UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol;

    // Each matched pair of round brackets and what it holds, however nested, becomes one space; a bracket without its pair
    // stays. Core replaces the innermost pairs until none is left; this gives the same text in one pass.
    private static string WithoutBrackets(string text)
    {
        var kept = new StringBuilder(text.Length);
        var open = new Stack<int>();
        foreach (var c in text)
        {
            if (c == ')' && open.TryPop(out var from))
            {
                kept.Length = from;
                kept.Append(' ');
                continue;
            }
            if (c == '(') open.Push(kept.Length);
            kept.Append(c);
        }
        return kept.ToString();
    }

    // Whether `want` appears in `have` as a run of whole words, in its order; nothing to want is always there.
    private static bool Includes(IReadOnlyList<string> have, IReadOnlyList<string> want)
    {
        for (var i = 0; i + want.Count <= have.Count; i++)
        {
            var j = 0;
            while (j < want.Count && have[i + j] == want[j]) j++;
            if (j == want.Count) return true;
        }
        return false;
    }

    // What JavaScript's trim takes off: .NET's white space, less U+0085, and the byte order mark.
    private static bool IsSpace(char c) => c == '\uFEFF' || (c != '\u0085' && char.IsWhiteSpace(c));

    private static bool IsBreak(UnicodeCategory c) => c is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    private static bool IsSayable(Rune r) => Rune.IsLetter(r) || Rune.IsNumber(r);

    /// <summary>
    /// Every way a name breaks the rule, in order; empty when it is well formed (core's <c>nameProblems</c>).
    /// <paramref name="visible"/> is the words the control shows, when it shows any: the name includes them, in their
    /// order, so a person using voice control can say what they see. An empty name has only that problem.
    /// </summary>
    public static IReadOnlyList<OuroNameProblem> Problems(string? name, string? visible = null)
    {
        if (name is null || name.All(IsSpace)) return [OuroNameProblem.Empty];
        var problems = new List<OuroNameProblem>();
        if (name.EnumerateRunes().Any(r => IsBreak(Rune.GetUnicodeCategory(r)))) problems.Add(OuroNameProblem.NotOneLine);
        if (!name.EnumerateRunes().Any(IsSayable)) problems.Add(OuroNameProblem.NoLetterOrNumber);
        if (MachineIdIn(name) is not null) problems.Add(OuroNameProblem.MachineId);
        if (visible is not null && !Includes(Words(name), Words(visible))) problems.Add(OuroNameProblem.VisibleWordsMissing);
        return problems;
    }

    /// <summary>
    /// What is wrong with a name, as sentences a developer reads, each with its fix; null when it is well formed (core's
    /// <c>nameFault</c>, word for word). It reads after the name's own field: <c>label is empty, so a screen reader says
    /// only what kind of thing it is. Fix: …</c>.
    /// </summary>
    public static string? Fault(string? name, string? visible = null)
    {
        var said = Problems(name, visible).Select(p => p switch
        {
            OuroNameProblem.Empty => "is empty, so a screen reader says only what kind of thing it is. Fix: the words a person sees on it, or a few words saying what it does.",
            OuroNameProblem.NotOneLine => "breaks the line or holds a tab or another control character. Fix: one line of plain words.",
            OuroNameProblem.NoLetterOrNumber => "holds no letter or number, so a screen reader reads out symbols and a person using voice control has nothing to say. Fix: words, such as \"Close\" for ×.",
            OuroNameProblem.MachineId => MachineIdIn(name!) is { } found ? $"holds {found.Kind}, {OuroA2UI.Quote(found.Id)}, which no person can read or say (standard/hx/machine-ids.md). Fix: the thing's name, a title or plain words; keep the id in code." : "",
            _ => $"leaves out {OuroA2UI.Quote(visible!)}, the words it shows, so voice control can't find it by what a person sees. Fix: include those words in their order, best at the start.",
        }).ToArray();
        return said.Length > 0 ? string.Join(" It also ", said) : null;
    }
}
