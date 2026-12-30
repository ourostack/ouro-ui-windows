using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Xunit;

namespace Ouro.Tests;

/// <summary>
/// Which core release a vendored file is at (core-provenance.json). A case file can stay at the release the C# here passes
/// while the rest moves on, so a test that compares that C# with a file that moved waits until both are at one release.
/// </summary>
internal static class CoreRelease
{
    internal static string? Of(JsonNode record, string path) =>
        record["files"]?[path] is JsonNode file ? file["coreTag"]?.GetValue<string>() ?? record["coreTag"]!.GetValue<string>() : null;

    /// <summary>Why a test comparing the two can't run yet, or null when it can. A file the record doesn't name never stops one.</summary>
    internal static string? Apart(JsonNode record, string one, string other) =>
        (Of(record, one), Of(record, other)) is (string a, string b) && a != b ? $"{one} is at core {a} and {other} at {b}" : null;

    internal const string NamesFile = "vendor/core/accessible-names.cases.json";

    /// <summary>The composed tree's cases whose expected problems come from the accessible-name rule, so they wait with <see cref="NamesFile"/>.</summary>
    internal static readonly string[] NameCases = ["confirm-names.json", "invalid-bound-names.json", "invalid-names.json", "invalid-update-unnamed-field.json"];

    internal static JsonNode Record([CallerFilePath] string here = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "core-provenance.json")))!;
}

/// <summary>A test that runs only while two vendored files are at the same core release.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SameReleaseFactAttribute : FactAttribute
{
    public SameReleaseFactAttribute(string one, string other) => Skip = CoreRelease.Apart(CoreRelease.Record(), one, other);
}

/// <summary>A theory that runs only while two vendored files are at the same core release.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SameReleaseTheoryAttribute : TheoryAttribute
{
    public SameReleaseTheoryAttribute(string one, string other) => Skip = CoreRelease.Apart(CoreRelease.Record(), one, other);
}

public class CoreReleaseTests
{
    [Fact]
    public void A_file_with_its_own_tag_is_at_that_release_and_any_other_at_the_records()
    {
        var record = JsonNode.Parse("""{ "coreTag": "v2.0.0", "files": { "old": { "coreTag": "v1.0.0" }, "new": { "coreTag": "v2.0.0" }, "plain": {} } }""")!;
        Assert.Equal("old is at core v1.0.0 and plain at v2.0.0", CoreRelease.Apart(record, "old", "plain"));
        Assert.Null(CoreRelease.Apart(record, "new", "plain"));
        Assert.Null(CoreRelease.Apart(record, "no such file", "plain"));
    }

    [Fact]
    public void The_files_the_Button_test_compares_are_recorded()
    {
        Assert.NotNull(CoreRelease.Of(CoreRelease.Record(), ScreenTests.CasesFile));
        Assert.NotNull(CoreRelease.Of(CoreRelease.Record(), ScreenTests.ButtonFile));
    }

    [Fact]
    public void Every_name_case_is_recorded_so_a_renamed_one_cannot_stop_waiting_unseen()
    {
        var record = CoreRelease.Record();
        Assert.NotNull(CoreRelease.Of(record, CoreRelease.NamesFile));
        var recorded = record["files"]!.AsObject().Select(f => f.Key).ToArray();
        Assert.All(CoreRelease.NameCases, name => Assert.Contains(recorded, path => path.EndsWith("/" + name, StringComparison.Ordinal)));
        Assert.Contains(A2UITests.NameCase, recorded);
        Assert.Contains(ComposedUpdateTests.NameCase, recorded);
    }
}
