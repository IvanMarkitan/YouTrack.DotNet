using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the <c>rel="next"</c> target the envelope reads from a <c>Link</c> header: an absolute
/// target answers as written, a relative one resolves against the URI the request was sent to, and
/// a response that names no such relation answers null.
/// </summary>
public sealed class LinkHeaderTests
{
    [Fact]
    public void Generate_CarriesTheRequestUriAndReadsTheNextRelation()
    {
        var root = Scratch();
        try
        {
            Generate(root, Document);

            // Every envelope the runtime builds is handed the request URI, so a relative target has
            // something to resolve against.
            var runtime = ReadOnly(Path.Combine(root, "Acme.Sdk", "Transport"), "ApiResponse.cs");
            Assert.Contains("public Uri? Next => LinkTarget(\"next\");", runtime);
            Assert.Contains("public Uri? RequestUri { get; }", runtime);

            var client = ReadOnly(Path.Combine(root, "Acme.Sdk"), "AcmeClient.cs");
            Assert.Contains("envelope.RequestUri", client);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ResolvesTheNextLinkAgainstTheRequest()
    {
        var root = Scratch();
        try
        {
            var facts = Drive(Load(Generate(root, Document)));

            // A relative target resolves against the request URI, with its query replaced.
            Assert.Equal(true, facts[0]);

            // An absolute target is answered as the server wrote it.
            Assert.Equal(true, facts[1]);

            // No header, and a header that names another relation, both answer null.
            Assert.Equal(true, facts[2]);
            Assert.Equal(true, facts[3]);

            // One header can carry several link-values and one value several relations.
            Assert.Equal(true, facts[4]);

            // The envelope alone can resolve a relative target it was handed a request URI for.
            Assert.Equal(true, facts[5]);

            // A value that is not a link, and a relative target with no request URI, answer null.
            Assert.Equal(true, facts[6]);
            Assert.Equal(true, facts[7]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static GenerationResult Generate(string root, string document)
    {
        var spec = Path.Combine(root, "openapi.json");
        File.WriteAllText(spec, document);
        var result = CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = spec,
            SdkDirectory = Path.Combine(root, "Acme.Sdk"),
            ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
            Namespace = "Acme.Sdk",
            ContractsNamespace = "Acme.Contracts",
            ClientClassName = "AcmeClient",
            ApiInterfaceName = "IAcmeApi",
            ServiceName = "Acme",
            FallbackBaseUrl = "https://acme.test/api/",
            Scaffold = true,
        });

        Assert.Equal(GenerationStatus.Succeeded, result.Status);
        Assert.DoesNotContain(result.LintFindings, finding => finding.Severity == LintSeverity.Error);
        return result;
    }

    /// <summary>Reads the one file of that name below <paramref name="directory"/>, with LF lines.</summary>
    private static string ReadOnly(string directory, string fileName) =>
        File.ReadAllText(Directory.GetFiles(directory, fileName, SearchOption.AllDirectories).Single())
            .Replace("\r\n", "\n");

    /// <summary>Compiles the run's sources beside the probe and loads them.</summary>
    private static Assembly Load(GenerationResult result)
    {
        var trees = result.Files
            .Where(static file => file.Path.EndsWith(".cs", StringComparison.Ordinal))

            // The hosting file needs the dependency-injection package, and the compilation a test
            // builds references the framework alone.
            .Where(static file => !file.Path.EndsWith("ServiceCollectionExtensions.cs", StringComparison.Ordinal))

            // The serializer context is completed by System.Text.Json's own generator at build time,
            // which a compilation a test builds does not run, so the settings the probe carries stand
            // in for it.
            .Where(static file => !file.Path.EndsWith("AcmeJson.cs", StringComparison.Ordinal))
            .Where(static file => !file.Path.EndsWith("AcmeJsonContext.cs", StringComparison.Ordinal))
            .Select(static file => CSharpSyntaxTree.ParseText(file.Text, path: file.Path))
            .Append(CSharpSyntaxTree.ParseText(JsonSettings, path: "AcmeJson.cs"))
            .Append(CSharpSyntaxTree.ParseText(Probe, path: "Probe.cs"));

        var compilation = GeneratorHarness.Compilation().AddSyntaxTrees(trees);
        using var stream = new MemoryStream();
        var outcome = compilation.Emit(stream);
        Assert.True(
            outcome.Success,
            string.Join(
                Environment.NewLine,
                outcome.Diagnostics
                    .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                    .Select(static diagnostic => diagnostic.ToString())));

        return Assembly.Load(stream.ToArray());
    }

    /// <summary>Runs the probe the test compiles beside the tree and reads the facts it answers.</summary>
    private static object[] Drive(Assembly assembly)
    {
        var driver = assembly.GetType("Probe.Driver");
        Assert.NotNull(driver);

        return (object[])driver.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "openaidotnetcodegen-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>A page of things, asked for one page at a time.</summary>
    private const string Document =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/things": {
              "get": {
                "operationId": "listThings",
                "parameters": [
                  { "name": "page", "in": "query", "schema": { "type": "integer" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": {
                            "type": "object",
                            "properties": { "id": { "type": "string" } }
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;

    /// <summary>
    /// The probe the test compiles beside the tree: it reads the next link off one live response per
    /// header shape, then off envelopes built directly, and answers what each one resolved to.
    /// </summary>
    private const string Probe =
        """
        using System;
        using System.Collections.Generic;
        using System.Net;
        using System.Net.Http;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Reads the next link of seven responses.</summary>
        public static class Driver
        {
            /// <summary>Reads each response and answers whether its next link is what was written.</summary>
            /// <returns>Whether each response answered the target the header names.</returns>
            public static object[] Run()
            {
                var relative = Next("</api/things?page=2>; rel=\"next\", </api/things?page=1>; rel=\"prev\"");
                var absolute = Next("<https://other.test/items?cursor=9>; rel=\"next\"");
                var unlinked = Next(null);
                var otherRelation = Next("</api/things?page=5>; rel=\"last\"");
                var mixed = Next("</api/things?page=1>; rel=\"prev\", </api/things?page=3>; rel=\"next last\"");
                var direct = Direct(
                    "</api/page/2>; rel=\"next\"",
                    new Uri("https://acme.test/api/things?page=1"));
                var malformed = Direct("next", new Uri("https://acme.test/api/things"));
                var unresolved = Direct("</api/page/2>; rel=\"next\"", null);

                return
                [
                    relative == new Uri("https://acme.test/api/things?page=2"),
                    absolute == new Uri("https://other.test/items?cursor=9"),
                    unlinked is null,
                    otherRelation is null,
                    mixed == new Uri("https://acme.test/api/things?page=3"),
                    direct == new Uri("https://acme.test/api/page/2"),
                    malformed is null,
                    unresolved is null,
                ];
            }

            /// <summary>Asks one live page for the first page and answers the link it names next.</summary>
            private static Uri? Next(string? link)
            {
                Uri? next = null;
                var channel = new Channel(link);
                var client = new AcmeClient(new HttpClient(channel) { BaseAddress = new Uri("https://acme.test/api/") });
                ((Func<Task>)(async () => next = (await client.ListThingsAsync(page: 1)).Next))
                    .Invoke()
                    .GetAwaiter()
                    .GetResult();
                return next;
            }

            /// <summary>Builds an envelope with that header and no request of its own.</summary>
            private static Uri? Direct(string link, Uri? requestUri)
            {
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Link"] = link };
                return new ApiResponse(HttpStatusCode.OK, headers, requestUri: requestUri).Next;
            }

            /// <summary>Answers one page, carrying the link the test names.</summary>
            private sealed class Channel : HttpMessageHandler
            {
                private readonly string? _link;

                public Channel(string? link) => _link = link;

                protected override Task<HttpResponseMessage> SendAsync(
                    HttpRequestMessage request,
                    CancellationToken cancellationToken)
                {
                    var response = new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]"),
                        RequestMessage = request,
                    };
                    if (_link is not null)
                    {
                        response.Headers.TryAddWithoutValidation("Link", _link);
                    }

                    return Task.FromResult(response);
                }
            }
        }
        """;

    /// <summary>
    /// The serializer settings the scaffold writes, standing in for the context a build generates:
    /// System.Text.Json's own source generator does not run in a compilation a test builds, so the
    /// probe resolves the metadata itself with the options the scaffold configures.
    /// </summary>
    private const string JsonSettings =
        """
        using System.Text.Json;
        using System.Text.Json.Serialization.Metadata;

        namespace Acme.Sdk
        {
            internal static class AcmeJson
            {
                internal static readonly JsonSerializerOptions Options = new()
                {
                    PropertyNameCaseInsensitive = true,
                    TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
                };

                internal static JsonTypeInfo<T> TypeInfo<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T))!;
            }
        }
        """;
}