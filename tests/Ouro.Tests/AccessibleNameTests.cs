using System.Runtime.CompilerServices;
using Ouro.Actions;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// The C# port of Ouro HX's accessible-name rule (src/Ouro.Actions/OuroAccessibleName.cs) against the cases every kit's
/// copy passes, vendored from the core release (core-provenance.json).
/// </summary>
public class AccessibleNameTests
{
    private static string Cases([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "vendor", "core", "accessible-names.cases.json"));

    private static string Said(OuroNameProblem p) => p switch
    {
        OuroNameProblem.Empty => "empty",
        OuroNameProblem.NotOneLine => "not-one-line",
        OuroNameProblem.NoLetterOrNumber => "no-letter-or-number",
        OuroNameProblem.MachineId => "machine-id",
        _ => "visible-words-missing",
    };

    [Fact]
    public void Every_case_core_ships_has_the_problems_it_says()
    {
        var cases = OuroJson.Read(File.ReadAllText(Cases()))!["cases"]!.AsArray();
        Assert.True(cases.Count >= 40, $"only {cases.Count} cases");
        Assert.All(cases, c =>
        {
            var (name, visible) = (c!["name"]!.GetValue<string>(), c["visible"]?.GetValue<string>());
            var want = c["problems"]!.AsArray().Select(p => p!.GetValue<string>());
            var got = OuroAccessibleName.Problems(name, visible).Select(Said);
            Assert.True(want.SequenceEqual(got), $"{c["why"]} Got: {string.Join(", ", got)}");
            Assert.Equal(got.Any(), OuroAccessibleName.Fault(name, visible) is not null);
        });
    }

    [Fact]
    public void A_fault_says_every_problem_and_its_fix_in_cores_words()
    {
        Assert.Null(OuroAccessibleName.Fault("Save", "Save"));
        Assert.StartsWith("is empty, so a screen reader says only what kind of thing it is. Fix: ", OuroAccessibleName.Fault(null));
        Assert.Equal(
            "breaks the line or holds a tab or another control character. Fix: one line of plain words. It also holds no letter or number, so a screen reader reads out symbols and a person using voice control has nothing to say. Fix: words, such as \"Close\" for ×.",
            OuroAccessibleName.Fault("×\n"));
        Assert.StartsWith("holds a GUID, \"3f2504e0-4f89-11d3-9a0c-0305e82c3301\", which no person can read or say", OuroAccessibleName.Fault("Session 3f2504e0-4f89-11d3-9a0c-0305e82c3301"));
        Assert.StartsWith("holds a token, \"AbC123xYz987QwE456rTy\"", OuroAccessibleName.Fault("Token AbC123xYz987QwE456rTy"));
        Assert.StartsWith("leaves out \"Delete\", the words it shows, so voice control can't find it by what a person sees.", OuroAccessibleName.Fault("Remove", "Delete"));
    }

    [Fact]
    public void Words_leave_out_nested_brackets_and_read_text_that_isnt_whole()
    {
        Assert.Equal(["inbox", "new"], OuroAccessibleName.Words("Inbox (12 (3)) new"));
        Assert.Equal(["a", "b", "c"], OuroAccessibleName.Words("a) (b (x) c"));
        Assert.Equal(["a", "b"], OuroAccessibleName.Words("a\ud800b"));
    }
}
