using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the call a response link names: the operation the link points at is emitted as a second
/// method beside the one whose response declares the link, and the test compiles the tree with a
/// stub handler and calls it, so the route and the argument on the wire are the document's own.
/// </summary>
public sealed class LinkFollowUpTests
{
    [Fact]
    public void Generate_DrivesTheLinkedCallOverTheTargetOperationsRoute()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "links.json");
            File.WriteAllText(spec, Document);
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
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);

            var client = File.ReadAllText(
                Path.Combine(root, "Acme.Sdk", "Features", "Issues", "IssuesClient.cs"))
                .Replace("\r\n", "\n");

            // The follow-up sits in the file of the operation whose link named it, and it is the
            // target operation emitted again under its own name.
            Assert.Contains("public async Task<ApiResponse<Contracts.Issue>> LatestFromListIssuesAsync(", client);
            Assert.Contains("public async Task<ApiResponse<Contracts.Issue>> GetIssueAsync(", client);

            // The link's `$response.body#/0/id` argument is read off the listing instead of taken
            // from the caller, so the signature carries the answer it comes from and no `id`.
            Assert.Contains(
                "        ApiResponse<IReadOnlyList<Contracts.Issue>> response,\n" +
                "        Action<HttpRequestMessage>? configureRequest = null,",
                client);
            Assert.Contains("var id = response.Data[0].Id!;", client);

            // A literal the document writes is passed as written, so `project` is not an argument.
            Assert.Contains("var project = \"ACME\";", client);
            Assert.Contains(
                "        string query,\n" +
                "        Action<HttpRequestMessage>? configureRequest = null,",
                client);

            // An expression the generated code cannot evaluate stays the caller's.
            Assert.Contains(
                "        string query,\n" +
                "        Action<HttpRequestMessage>? configureRequest = null,",
                client);

            // The interface carries the follow-up beside the answer too, so a caller that holds the
            // interface rather than the class can take it — and it writes the remark the client
            // inherits.
            var api = File.ReadAllText(
                Path.Combine(root, "Acme.Sdk", "Features", "Issues", "IssuesApi.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "Task<ApiResponse<Contracts.Issue>> LatestFromListIssuesAsync(\n" +
                "        ApiResponse<IReadOnlyList<Contracts.Issue>> response,",
                api);

            // The remark says which parameter the link meant and why it could not take it.
            Assert.Contains(
                "The link supplies <c>query</c> as <c>$request.header.X-Query</c>, which the " +
                "generated code cannot read from the response, so the caller passes it.",
                api);

            var facts = Drive(Load(result, Probe));

            // The follow-up sent the target's GET route with the id it read from the listing.
            Assert.Equal("GET", facts[0]);
            Assert.Equal("https://acme.test/api/issues/ISS-1", facts[1]);
            Assert.Equal("ISS-7", facts[2]);

            // The literal reached the wire and the caller-supplied argument still did.
            Assert.Equal("?project=ACME&query=text", facts[3]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Compiles the run's sources beside the probe and loads them.</summary>
    private static Assembly Load(GenerationResult result, string probe)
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
            .Append(CSharpSyntaxTree.ParseText(probe, path: "Probe.cs"));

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

        var run = driver.GetMethod("RunAsync", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(run);

        var task = (Task<object[]>)run.Invoke(null, null)!;
        return task.GetAwaiter().GetResult();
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

    /// <summary>
    /// A document whose listing declares a link into an operation of its own, so the follow-up call
    /// has a route and a required parameter to take from the target.
    /// </summary>
    private const string Document =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/issues": {
              "get": {
                "operationId": "listIssues",
                "responses": {
                  "200": {
                    "description": "ok",
                    "links": {
                        "latest": { "operationId": "getIssue", "parameters": { "id": "$response.body#/0/id" } },
                        "search": {
                          "operationId": "searchIssues",
                          "parameters": { "project": "ACME", "query": "$request.header.X-Query" }
                        }
                      },
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Issue" }
                        }
                      }
                    }
                  }
                }
              }
            },
            "/issues/search": {
              "get": {
                "operationId": "searchIssues",
                "parameters": [
                  { "name": "project", "in": "query", "required": true, "schema": { "type": "string" } },
                  { "name": "query", "in": "query", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Issue" }
                        }
                      }
                    }
                  }
                }
              }
            },
            "/issues/{id}": {
              "get": {
                "operationId": "getIssue",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Issue" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": { "Issue": { "type": "object", "properties": { "id": { "type": "string" } } } }
          }
        }
        """;

    /// <summary>
    /// The probe the test compiles beside the tree: a stub handler that keeps the request and answers
    /// one issue, and the driver that calls the follow-up the link names and answers the wire facts.
    /// </summary>
    private const string Probe =
        """
        using System;
        using System.Net;
        using System.Net.Http;
        using System.Text;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Answers one body and keeps the request the client built.</summary>
        internal sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            internal HttpRequestMessage? Request { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Request = request;
                var path = request.RequestUri!.AbsolutePath;
                var body = path.EndsWith("/issues", StringComparison.Ordinal) ||
                    path.EndsWith("/search", StringComparison.Ordinal)
                    ? "[{\"id\":\"ISS-1\"}]"
                    : "{\"id\":\"ISS-7\"}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                });
            }
        }

        /// <summary>Calls the follow-up the link names and answers what it put on the wire.</summary>
        public static class Driver
        {
            /// <summary>Drives the generated follow-up calls once through the stub handler.</summary>
            /// <returns>The method and URI the first sent, the id its answer carried, and the query
            /// the literal-carrying call wrote.</returns>
            public static async Task<object[]> RunAsync()
            {
                var handler = new StubHttpMessageHandler();
                using var http = new HttpClient(handler) { BaseAddress = new Uri("https://acme.test/api/") };
                IAcmeApi client = new AcmeClient(http);

                // The listing is the answer the link was declared on, so its body supplies the id.
                var listing = await client.ListIssuesAsync();
                var answer = await client.LatestFromListIssuesAsync(listing, cancellationToken: CancellationToken.None);

                var request = handler.Request!;

                await client.SearchFromListIssuesAsync(listing, "text");
                var search = handler.Request!.RequestUri!.Query;

                return
                [
                    request.Method.Method,
                    request.RequestUri!.AbsoluteUri,
                    answer.Data.Id,
                    search,
                ];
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