using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Net;
using System.Net.Sockets;
using Ouro.Actions;

namespace Ouro.Tests;

/// <summary>
/// Replays <c>nothing-plugged-in</c> in a program of its own, and says what it sent and stored. Nothing else runs in that program, and its
/// home, temporary and working folders start empty, so whatever turns up came from the report.
/// </summary>
/// <remarks>The program stays for a second after the replay, so work left for later than that isn't seen. On Windows a program's home folder can't be moved this way, so there only its temporary and working folders are watched. CI runs this on Linux.</remarks>
internal static class ReportsWatch
{
    internal const string Case = "nothing-plugged-in";

    /// <summary>The folders a program stores things in, each watched.</summary>
    internal static string[] Places => OperatingSystem.IsWindows() ? ["work", "temp"] : ["work", "temp", "home"];

    /// <summary>Hears every connection, name lookup, web request and datagram this program sends.</summary>
    private sealed class Network : EventListener
    {
        // Created on first use, because the base class calls in before this class's own fields are set.
        private static readonly ConcurrentQueue<string> Said = new();
        public static IEnumerable<string> Heard => Said;

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name is "System.Net.Http" or "System.Net.Sockets" or "System.Net.NameResolution")
                // A datagram has no event of its own, only a count, which .NET tells as often as it's asked to.
                EnableEvents(source, EventLevel.LogAlways, EventKeywords.All, new Dictionary<string, string?> { ["EventCounterIntervalSec"] = "0.1" });
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.EventName != "EventCounters") Said.Enqueue($"{e.EventSource.Name} {e.EventName}");
            else if (e.Payload?[0] is IDictionary<string, object?> counter && counter["Name"] is "datagrams-sent" && counter["Max"] is > 0d) Said.Enqueue($"{e.EventSource.Name} datagrams-sent");
        }
    }

    /// <summary>What was sent, stored or went wrong, a line each. <c>leak</c> sends and stores on purpose, to show that the watch sees it.</summary>
    internal static async Task<List<string>> Left(string what)
    {
        List<string> left = [];
        // The registry isn't in those folders, so the package must have no way to it.
        if (typeof(OuroReports).Assembly.GetReferencedAssemblies().Any(a => a.Name == "Microsoft.Win32.Registry")) left.Add("Ouro.Actions can write to the registry, which nothing here watches");

        var root = Directory.CreateTempSubdirectory("ouro-reports-").FullName;
        try
        {
            string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            // The dotnet that runs this test: its runtime is in shared/Microsoft.NETCore.App/<version>.
            var dotnet = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
            var start = new ProcessStartInfo(dotnet, ["exec", typeof(ReportsWatch).Assembly.Location, what, root]) { WorkingDirectory = Folder("work"), RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var name in new[] { "HOME", "CFFIXED_USER_HOME" }) start.Environment[name] = Folder("home");
            foreach (var name in new[] { "TMPDIR", "TEMP", "TMP" }) start.Environment[name] = Folder("temp");
            foreach (var name in start.Environment.Keys.Where(k => k.StartsWith("XDG_", StringComparison.Ordinal)).ToArray()) start.Environment.Remove(name);
            // .NET's own debugging socket would be in the temporary folder.
            start.Environment["DOTNET_EnableDiagnostics"] = "0";

            using var program = Process.Start(start)!;
            var (said, wrong) = (program.StandardOutput.ReadToEndAsync(), program.StandardError.ReadToEndAsync());
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                await program.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                program.Kill();
                throw new TimeoutException($"the watched {what} didn't end in two minutes");
            }
            left.AddRange((await said).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            if (left.LastOrDefault() == "ended") left.RemoveAt(left.Count - 1);
            else left.Add($"the watched {what} stopped early, with exit code {program.ExitCode}: {await wrong}");
            left.AddRange(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(file => $"stored: {Path.GetRelativePath(root, file)}"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
        return left;
    }

    /// <summary>The program <see cref="Left"/> starts.</summary>
    private static async Task Main(string[] args)
    {
        if (args is not [var what, var root])
        {
            Console.Error.WriteLine("This is a test project. Fix: dotnet test tests/Ouro.Tests");
            Environment.ExitCode = 2;
            return;
        }
        using var network = new Network();
        if (what == "leak") await Leak(root);
        else foreach (var difference in await ReportsReplay.Differences(ReportsReplay.Cases()[Case])) Console.WriteLine(difference);
        await Task.Delay(TimeSpan.FromSeconds(1));
        foreach (var heard in Network.Heard.Distinct()) Console.WriteLine($"sent: {heard}");
        Console.WriteLine("ended");
    }

    private static async Task Leak(string root)
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)server.LocalEndpoint);
        var files = Places.Select(place =>
        {
            var folder = place switch
            {
                "work" => Directory.GetCurrentDirectory(),
                "temp" => Path.GetTempPath(),
                _ => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
            };
            // Never in the real home of whoever runs the tests.
            if (!Path.GetFullPath(folder).Contains(Path.GetFileName(root), StringComparison.Ordinal)) throw new InvalidOperationException($"{place} is {folder}, outside the watched folder");
            return Path.Combine(folder, $"{place}.leak");
        }).ToArray();
        // Left for later, as code that gathers reports and sends them together would.
        _ = Task.Run(async () =>
        {
            await Task.Delay(200);
            foreach (var file in files) File.WriteAllText(file, "");
            using var datagrams = new UdpClient();
            datagrams.Send([1], new IPEndPoint(IPAddress.Loopback, 9));
        });
    }
}
