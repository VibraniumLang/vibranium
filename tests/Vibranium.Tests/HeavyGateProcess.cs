using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Vibranium.Tests;

internal static class HeavyGateProcess
{
    internal static bool IsCiEnvironment(string? ciValue = null) =>
        string.Equals(ciValue ?? Environment.GetEnvironmentVariable("CI"), "true", StringComparison.Ordinal);

    // `heavy` limits the load on a shared machine; where it isn't installed, the command starts directly.
    internal static bool IsHeavyOnPath(string? pathValue = null) =>
        (pathValue ?? Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(directory => File.Exists(Path.Combine(directory, "heavy")));

    internal static ProcessStartInfo CreateStartInfo(
        string command, IReadOnlyList<string> arguments, string? ciValue = null, string? pathValue = null)
    {
        bool useHeavy = !IsCiEnvironment(ciValue) && IsHeavyOnPath(pathValue);
        var start = new ProcessStartInfo(useHeavy ? "heavy" : command)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        if (useHeavy)
        {
            start.ArgumentList.Add(command);
        }
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        return start;
    }
}
