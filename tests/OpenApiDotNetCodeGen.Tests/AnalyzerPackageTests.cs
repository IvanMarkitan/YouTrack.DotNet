using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Packs the analyzer and installs it the way a consumer does: a plain class library references the
/// nupkg, declares the document as an <c>AdditionalFile</c>, and the build compiles the client the
/// generator emits. Nothing of the generator reaches the consumer's output.
/// </summary>
public sealed class AnalyzerPackageTests
{
    [Fact]
    public void Package_InstallsIntoAConsumerAndLeavesNoRuntimeDependency()
    {
        var folder = Path.Combine(
            Path.GetTempPath(),
            "openapi-dotnet-package-" + Guid.NewGuid().ToString("N"));
        var feed = Path.Combine(folder, "feed");
        var consumer = Path.Combine(folder, "Consumer");
        Directory.CreateDirectory(feed);
        Directory.CreateDirectory(consumer);

        try
        {
            var pack = Run($"pack \"{Project()}\" -o \"{feed}\" -v q -nologo");
            Assert.True(pack.ExitCode == 0, pack.Output);

            var package = Assert.Single(Directory.GetFiles(feed, "*.nupkg"));
            AssertPackage(package);

            File.WriteAllText(Path.Combine(consumer, "NuGet.config"), Sources(feed));
            File.WriteAllText(Path.Combine(consumer, "Consumer.csproj"), Consumer());
            File.WriteAllText(Path.Combine(consumer, "pets.openapi.json"), Document);

            var build = Run($"build \"{Path.Combine(consumer, "Consumer.csproj")}\" -v q -nologo");
            Assert.True(build.ExitCode == 0, build.Output);

            Assert.Contains(
                Directory.GetFiles(consumer, "*.cs", SearchOption.AllDirectories),
                file => file.Replace('\\', '/').EndsWith("/pets/Models/Pet/Pet.cs", StringComparison.Ordinal));

            Assert.DoesNotContain(
                Directory.GetFiles(Path.Combine(consumer, "bin"), "*.dll", SearchOption.AllDirectories),
                file => Path.GetFileName(file).StartsWith("OpenApiDotNetCodeGen", StringComparison.Ordinal));
        }
        finally
        {
            Remove(folder);
        }
    }

    private static void AssertPackage(string package)
    {
        using var archive = ZipFile.OpenRead(package);

        Assert.Contains(
            archive.Entries,
            entry => entry.FullName == "analyzers/dotnet/cs/OpenApiDotNetCodeGen.SourceGenerator.dll");
        Assert.Contains(
            archive.Entries,
            entry => entry.FullName == "analyzers/dotnet/cs/OpenApiDotNetCodeGen.dll");
        Assert.DoesNotContain(
            archive.Entries,
            entry => entry.FullName.StartsWith("lib/", StringComparison.Ordinal));

        var manifest = Assert.Single(
            archive.Entries,
            entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal));
        using var reader = new StreamReader(manifest.Open(), Encoding.UTF8);
        Assert.Contains("<developmentDependency>true</developmentDependency>", reader.ReadToEnd());
    }

    private static string Sources(string feed) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="feed" value="{feed}" />
          </packageSources>
        </configuration>
        """;

    private static string Consumer() =>
        """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
            <CompilerGeneratedFilesOutputPath>generated</CompilerGeneratedFilesOutputPath>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="OpenApiDotNetCodeGen.SourceGenerator" Version="0.1.6" />
            <AdditionalFiles Include="pets.openapi.json" />
          </ItemGroup>
        </Project>
        """;

    private static (int ExitCode, string Output) Run(string arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(300_000), "the build did not finish within five minutes");

        return (process.ExitCode, output);
    }

    private static void Remove(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
            // A file is still held open; the folder is under the temp path and is safe to leave.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string Project([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(here)!,
            "..",
            "..",
            "tools",
            "OpenApiDotNetCodeGen.SourceGenerator",
            "OpenApiDotNetCodeGen.SourceGenerator.csproj"));

    private const string Document =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Pets", "version": "1.0.0" },
          "servers": [ { "url": "https://pets.example.com/api" } ],
          "paths": {
            "/pets": {
              "get": {
                "tags": [ "Pets" ],
                "summary": "List pets",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Pet": {
                "type": "object",
                "required": [ "id" ],
                "properties": {
                  "id": { "type": "string" },
                  "name": { "type": "string" }
                }
              }
            }
          }
        }
        """;
}