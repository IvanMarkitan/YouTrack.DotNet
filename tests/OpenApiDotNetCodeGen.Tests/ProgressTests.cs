using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the progress a method whose body carries bytes reports: a binary body and a multipart
/// form take an optional <c>IProgress&lt;long&gt;</c>, wrap their content so the bytes are reported as
/// the transport copies them, and a method without such a body takes no progress argument.
/// </summary>
public sealed class ProgressTests
{
    [Fact]
    public void Generate_TakesProgressOnlyWhereTheBodyCarriesBytes()
    {
        var root = Scratch();
        try
        {
            Generate(root, Document);

            // A stream body and a multipart form both declare the argument, in front of the request
            // hook so every existing argument keeps its place.
            var upload = ReadOnly(Path.Combine(root, "Acme.Sdk", "Features", "Upload"), "UploadClient.cs");
            Assert.Contains("Stream body,", upload);
            Assert.Contains(
                "IProgress<long>? progress = null,\n        Action<HttpRequestMessage>? configureRequest = null,",
                upload);
            Assert.Contains("request.Content = Progress(new StreamContent(body), progress);", upload);

            var form = ReadOnly(Path.Combine(root, "Acme.Sdk", "Features", "Form"), "FormClient.cs");
            Assert.Contains(
                "IProgress<long>? progress = null,\n        Action<HttpRequestMessage>? configureRequest = null,",
                form);
            Assert.Contains("request.Content = Progress(form, progress);", form);

            // The interface the client implements carries the same signature.
            var api = ReadOnly(Path.Combine(root, "Acme.Sdk", "Features", "Upload"), "UploadApi.cs");
            Assert.Contains("IProgress<long>? progress = null", api);

            // A read and a JSON write carry no bytes the transport copies, so neither takes one.
            var items = ReadOnly(Path.Combine(root, "Acme.Sdk", "Features", "Items"), "ItemsClient.cs");
            Assert.Contains("PutItemAsync", items);
            Assert.DoesNotContain("IProgress", items);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReportsTheBytesAsTheBodyIsCopied()
    {
        var root = Scratch();
        try
        {
            var facts = Drive(Load(Generate(root, Document)));

            // The stream body reports a start and its length, matching what the transport took.
            Assert.Equal(true, facts[0]);
            Assert.Equal(true, facts[1]);
            Assert.Equal(true, facts[2]);
            Assert.Equal(true, facts[3]);

            // A multipart form reports more than once and ends on the serialized form's length,
            // boundaries included.
            Assert.Equal(true, facts[4]);
            Assert.Equal(true, facts[5]);
            Assert.Equal(true, facts[6]);

            // Omitting the argument leaves the body written exactly as before.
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

    /// <summary>
    /// A document with a stream body, a multipart form, a read and a JSON write: only the first two
    /// carry bytes the transport copies.
    /// </summary>
    private const string Document =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/upload": {
              "post": {
                "operationId": "uploadBlob",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/octet-stream": {
                      "schema": { "type": "string", "format": "binary" }
                    }
                  }
                },
                "responses": { "204": { "description": "done" } }
              }
            },
            "/form": {
              "post": {
                "operationId": "sendForm",
                "requestBody": {
                  "required": true,
                  "content": {
                    "multipart/form-data": {
                      "schema": {
                        "type": "object",
                        "required": [ "title" ],
                        "properties": {
                          "title": { "type": "string" },
                          "content": { "type": "string", "format": "binary" }
                        }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "done" } }
              }
            },
            "/items": {
              "get": {
                "operationId": "listItems",
                "responses": { "200": { "description": "ok" } }
              }
            },
            "/items/{id}": {
              "put": {
                "operationId": "putItem",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "properties": { "name": { "type": "string" } }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "done" } }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;

    /// <summary>
    /// The probe the test compiles beside the tree: it sends a stream body and a multipart form
    /// through a handler that copies each body out, records what the progress argument was told,
    /// and sends one body with no progress argument at all.
    /// </summary>
    private const string Probe =
        """
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Net;
        using System.Net.Http;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Sends three bodies and answers what each progress argument saw.</summary>
        public static class Driver
        {
            /// <summary>Sends the bodies and answers the facts about the reports.</summary>
            /// <returns>Whether each report is what a caller drawing a bar would need.</returns>
            public static object[] Run()
            {
                var uploaded = new Recorder();
                var uploadBody = new Channel();
                Send(uploadBody, client => client.UploadBlobAsync(new MemoryStream(new byte[2000]), uploaded));

                var formed = new Recorder();
                var formBody = new Channel();
                Send(
                    formBody,
                    client => client.SendFormAsync("hello", new MemoryStream(new byte[300]), "a.bin", progress: formed));

                var unmeasured = new Channel();
                Send(unmeasured, client => client.UploadBlobAsync(new MemoryStream(new byte[40])));

                return
                [
                    uploaded.First == 0,
                    uploaded.Last == uploadBody.Length,
                    uploaded.Count > 1,
                    uploadBody.Length == 2000,
                    formed.Count > 1,
                    formed.Last == formBody.Length,
                    formBody.Length > 0,
                    unmeasured.Length == 40,
                ];
            }

            private static void Send(Channel channel, Func<AcmeClient, Task> call)
            {
                var client = new AcmeClient(new HttpClient(channel) { BaseAddress = new Uri("https://acme.test/api/") });
                call(client).GetAwaiter().GetResult();
            }

            private sealed class Recorder : IProgress<long>
            {
                private readonly List<long> _values = [];

                public long First => _values[0];

                public long Last => _values[^1];

                public int Count => _values.Count;

                public void Report(long value) => _values.Add(value);
            }

            /// <summary>Copies the request's body out the way the transport does, and keeps its length.</summary>
            private sealed class Channel : HttpMessageHandler
            {
                public long Length { get; private set; }

                protected override async Task<HttpResponseMessage> SendAsync(
                    HttpRequestMessage request,
                    CancellationToken cancellationToken)
                {
                    using var buffer = new MemoryStream();
                    if (request.Content is not null)
                    {
                        await request.Content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
                    }

                    Length = buffer.Length;
                    return new HttpResponseMessage(HttpStatusCode.NoContent) { RequestMessage = request };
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