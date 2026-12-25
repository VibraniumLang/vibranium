using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Vibranium.Cli;
using Xunit;

namespace Vibranium.Tests;

public sealed class FirstUseTests
{
    [Fact]
    public void ADirectorySkipsTheBuildOutputOfEveryProjectBelowIt()
    {
        string temp = Directory.CreateTempSubdirectory("vib-first-use-").FullName;
        try
        {
            // `Lib` holds no project, so its `obj` is an ordinary directory.
            foreach (string name in new[]
            {
                "obj/Top.cs", "App/App.csproj", "App/Program.cs", "App/bin/Copy.cs", "App/obj/Generated.cs", "Lib/obj/Kept.cs",
            })
            {
                string path = Path.Combine(temp, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
            }
            var compilation = VibraniumCompilerDriver.CreateCompilationFromPath(
                temp, sysroot: Path.Combine(Round11AuditAssertions.RepoRoot, "src"));
            string[] sources = compilation.SyntaxTrees
                .Where(tree => tree.FilePath.StartsWith(temp, StringComparison.Ordinal))
                .Select(tree => Path.GetRelativePath(temp, tree.FilePath))
                .Order(StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(["App/Program.cs", "Lib/obj/Kept.cs"], sources);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    // `dotnet new console` turns implicit usings on, and `System.IO.File` then clashes with `Vibranium.Std.File`.
    [Fact]
    public void AppPropsTurnsOffTheImplicitUsingsOfANewConsoleProject()
    {
        string temp = Directory.CreateTempSubdirectory("vib-first-use-").FullName;
        try
        {
            string project = Path.Combine(temp, "App.csproj");
            File.WriteAllText(project, $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                  </PropertyGroup>
                  <Import Project="{Path.Combine(Round11AuditAssertions.RepoRoot, "Vibranium.App.props")}" />
                </Project>
                """);
            var result = Round11AuditAssertions.Run(
                Round11AuditAssertions.DotnetExe, "msbuild", project, "-getItem:Using", "-nologo");
            Assert.True(result.Exit == 0, result.Out + result.Err);
            Assert.Matches(new Regex("\"Identity\":\\s*\"Vibranium\""), result.Out);
            Assert.DoesNotMatch(new Regex("\"Identity\":\\s*\"System\\.IO\""), result.Out);
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
