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
                Path.Combine(root, "Acme.Sdk", "Features", "Issues", "IssuesClient.cs"));

            // The follow-up sits in the file of the operation whose link named it, and it is the
            // target operation emitted again: the id the target requires is its argument, and the
            // target keeps the call the document names too.
            Assert.Contains("public async Task<ApiResponse<Contracts.Issue>> LatestFromListIssuesAsync(", client);
            Assert.Contains("public async Task<ApiResponse<Contracts.Issue>> GetIssueAsync(", client);

            // The interface carries the follow-up beside the answer too, so a caller that holds the
            // interface rather than the class can take it.
            var api = File.ReadAllText(
                Path.Combine(root, "Acme.Sdk", "Features", "Issues", "IssuesApi.cs"));
            Assert.Contains("Task<ApiResponse<Contracts.Issue>> LatestFromListIssuesAsync(", api);

            var facts = Drive(Load(result, Probe));

            // The call sent the target's GET route with the id the test passed, and the body the
            // stub wrote came back as the model the document types.
            Assert.Equal("GET", facts[0]);
            Assert.Equal("https://acme.test/api/issues/ISS-1", facts[1]);
            Assert.Equal("ISS-7", facts[2]);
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
                      "latest": { "operationId": "getIssue", "parameters": { "id": "$response.body#/0/id" } }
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
            private readonly string _body;

            internal StubHttpMessageHandler(string body) => _body = body;

            internal HttpRequestMessage? Request { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Request = request;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_body, Encoding.UTF8, "application/json"),
                });
            }
        }

        /// <summary>Calls the follow-up the link names and answers what it put on the wire.</summary>
        public static class Driver
        {
            /// <summary>Drives the generated follow-up call once through the stub handler.</summary>
            /// <returns>The method and URI it sent, and the id the stub's answer carried.</returns>
            public static async Task<object[]> RunAsync()
            {
                var handler = new StubHttpMessageHandler("{\"id\":\"ISS-7\"}");
                using var http = new HttpClient(handler) { BaseAddress = new Uri("https://acme.test/api/") };
                IAcmeApi client = new AcmeClient(http);

                var answer = await client.LatestFromListIssuesAsync(
                    "ISS-1", cancellationToken: CancellationToken.None);

                var request = handler.Request!;
                return
                [
                    request.Method.Method,
                    request.RequestUri!.AbsoluteUri,
                    answer.Data.Id,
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