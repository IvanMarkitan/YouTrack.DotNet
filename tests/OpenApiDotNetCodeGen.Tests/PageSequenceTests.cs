using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the sequence a paginated endpoint answers: a generated helper yields the first page and
/// then each page the <c>rel="next"</c> link names, and stops when a page names no next link or
/// names one the walk has already visited.
/// </summary>
public sealed class PageSequenceTests
{
    [Fact]
    public void Generate_CarriesThePageSequenceHelper()
    {
        var root = Scratch();
        try
        {
            Generate(root, Document);

            var runtime = ReadOnly(Path.Combine(root, "Acme.Sdk", "Transport"), "ApiResponse.cs");
            Assert.Contains("public async IAsyncEnumerable<ApiResponse<T>> FollowAsync(", runtime);
            Assert.Contains("Func<Uri, CancellationToken, Task<ApiResponse<T>>> fetch", runtime);
            Assert.Contains(
                "[EnumeratorCancellation] CancellationToken cancellationToken = default",
                runtime);

            // A page the walk has already answered is not asked for again.
            Assert.Contains("!visited.Add(next.AbsoluteUri)", runtime);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WalksTheNextLinkOncePerPage()
    {
        var root = Scratch();
        try
        {
            var facts = Drive(Load(Generate(root, Document)));

            // Three pages chain by link: each is answered in order, and the walk stops at the page
            // that names no next link without asking for a fourth.
            Assert.Equal(true, facts[0]);
            Assert.Equal(true, facts[1]);

            // A second page that points back at its first ends the walk after two pages, and the
            // first page is never fetched a second time.
            Assert.Equal(true, facts[2]);
            Assert.Equal(true, facts[3]);

            // A first page with no next link answers that page alone.
            Assert.Equal(true, facts[4]);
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
    /// The probe the test compiles beside the tree: it walks a three-page chain, a two-page chain
    /// whose second page points back at its first, and a page that names no next link, answering the
    /// pages it saw and the requests the walk made.
    /// </summary>
    private const string Probe =
        """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Net;
        using System.Net.Http;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Walks three link chains and reads what each walk answered.</summary>
        public static class Driver
        {
            /// <summary>Walks each chain and answers whether it saw the pages and requests expected.</summary>
            /// <returns>Whether each walk answered the pages it names, in order, and no page twice.</returns>
            public static object[] Run()
            {
                // page 1 -> page 2 -> page 3, and page 3 names no next link.
                var three = Walk(
                [
                    "</api/things?page=2>; rel=\"next\", </api/things?page=1>; rel=\"prev\"",
                    "</api/things?page=3>; rel=\"next\", </api/things?page=1>; rel=\"prev\"",
                    "</api/things?page=1>; rel=\"prev\"",
                ]);

                // page 1 -> page 2, and page 2 points its own next link back at page 1.
                var cycle = Walk(
                [
                    "</api/things?page=2>; rel=\"next\"",
                    "</api/things?page=1>; rel=\"next\"",
                ]);

                // The first page is the whole sequence when it names no next link.
                var alone = Walk([ "<https://acme.test/api/things?page=1>; rel=\"prev\"" ]);

                return
                [
                    three.Pages.SequenceEqual(["page=1", "page=2", "page=3"]),
                    three.Requests == 3,
                    cycle.Pages.SequenceEqual(["page=1", "page=2"]),
                    cycle.Requests == 2,
                    alone.Pages.SequenceEqual(["page=1"]) && alone.Requests == 1,
                ];
            }

            /// <summary>
            /// Asks for the first page, walks the sequence it starts, and answers each page's query
            /// with the number of requests the walk made.
            /// </summary>
            private static (string[] Pages, int Requests) Walk(string[] links)
            {
                var channel = new Channel(links);
                var client = new AcmeClient(new HttpClient(channel) { BaseAddress = new Uri("https://acme.test/api/") });
                var pages = new List<string>();

                ((Func<Task>)(async () =>
                {
                    var first = await client.ListThingsAsync(page: 1);
                    await foreach (var page in first.FollowAsync(
                        (uri, token) => client.ListThingsAsync(
                            configureRequest: request => request.RequestUri = uri,
                            cancellationToken: token)))
                    {
                        pages.Add(page.RequestUri!.Query.TrimStart('?'));
                    }
                })).Invoke().GetAwaiter().GetResult();

                return ([.. pages], channel.Requests);
            }

            /// <summary>Answers page N with the link the test gives it, and counts the requests.</summary>
            private sealed class Channel : HttpMessageHandler
            {
                private readonly string[] _links;

                public Channel(string[] links) => _links = links;

                public int Requests { get; private set; }

                protected override Task<HttpResponseMessage> SendAsync(
                    HttpRequestMessage request,
                    CancellationToken cancellationToken)
                {
                    Requests++;
                    var query = request.RequestUri!.Query;
                    var page = 1;
                    if (query.Contains("page=2", StringComparison.Ordinal))
                    {
                        page = 2;
                    }
                    else if (query.Contains("page=3", StringComparison.Ordinal))
                    {
                        page = 3;
                    }

                    var response = new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("[]"),
                        RequestMessage = request,
                    };
                    if (page <= _links.Length)
                    {
                        response.Headers.TryAddWithoutValidation("Link", _links[page - 1]);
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