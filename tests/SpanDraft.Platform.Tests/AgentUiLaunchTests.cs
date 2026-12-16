using System.Diagnostics;
using Xunit;

namespace SpanDraft.Platform.Tests;

/// <summary>`ui-launch --data-dir` rejects an unusable directory before it builds or starts anything.</summary>
public sealed class AgentUiLaunchTests
{
    [Theory]
    [InlineData("")]               // given, but empty: not the same as not given
    [InlineData("relative/dir")]
    public async Task AnUnusableDataDirectoryStopsBeforeTheBuild(string directory)
    {
        if (OperatingSystem.IsWindows()) return; // scripts/agent is a macOS agent command.
        string stubs = Path.Combine(Path.GetTempPath(), "spandraft-agent-stub-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stubs);
        try
        {
            // Stands in for the SDK: a script that got as far as building would leave the marker and never reach the app.
            string marker = Path.Combine(stubs, "built"), dotnet = Path.Combine(stubs, "dotnet");
            await File.WriteAllTextAsync(dotnet, $"#!/bin/sh\ntouch '{marker}'\nexit 1\n", TestContext.Current.CancellationToken);
            File.SetUnixFileMode(dotnet, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var start = new ProcessStartInfo("/bin/bash", [Path.Combine(Root(), "scripts", "agent"), "ui-launch", "--data-dir", directory])
                { RedirectStandardError = true, RedirectStandardOutput = true };
            start.Environment["PATH"] = stubs + ":" + start.Environment["PATH"];

            using var process = Process.Start(start)!;
            string error = await process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);

            Assert.Equal(1, process.ExitCode);
            Assert.Contains($"The data directory '{directory}' must be an existing absolute directory.", error, StringComparison.Ordinal);
            Assert.False(File.Exists(marker));
        }
        finally { Directory.Delete(stubs, recursive: true); }
    }

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../.."));
}
