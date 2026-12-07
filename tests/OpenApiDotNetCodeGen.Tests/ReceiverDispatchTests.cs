using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives a webhook delivery through the dispatcher a scaffolded tree carries, so the hosting path is
/// proven to reach the receiver the document declares and to answer a name it does not declare.
/// </summary>
public sealed class ReceiverDispatchTests
{
    [Fact]
    public void Dispatch_HandsTheDeliveryToItsReceiverAndAnswersAnUnknownName()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "webhooks.json");
            File.WriteAllText(spec, Webhooks);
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
            Assert.Contains(
                result.ScaffoldedFiles,
                path => path.EndsWith("AcmeReceiverDispatcher.cs", StringComparison.Ordinal));
            Assert.Contains(
                result.ScaffoldedFiles,
                path => path.EndsWith("ReceiverResult.cs", StringComparison.Ordinal));

            var facts = Drive(Load(result));

            // A declared webhook reaches the receiver registered for it, and the body is read as the
            // payload the document types, so the receiver reads the id the delivery wrote.
            Assert.Equal("Delivered", facts[0]);
            Assert.Equal("newIssue", facts[1]);
            Assert.Equal("abc-123", facts[2]);

            // A name the document declares no webhook under comes back as a value, so a host can
            // answer it with a status code instead of catching an exception.
            Assert.Equal("Unknown", facts[3]);
            Assert.Equal("notDeclared", facts[4]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Compiles the run's sources beside the dispatcher and loads them.</summary>
    private static Assembly Load(GenerationResult result)
    {
        var trees = result.Files
            .Where(static file => file.Path.EndsWith(".cs", StringComparison.Ordinal))

            // The two hosting files that need the dependency-injection package are not the subject
            // here, and the compilation a test builds references the framework alone.
            .Where(static file => !file.Path.EndsWith("ServiceCollectionExtensions.cs", StringComparison.Ordinal))
            .Where(static file => !file.Path.EndsWith("ReceiverRegistrations.cs", StringComparison.Ordinal))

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
    /// A two-webhook document whose payload is read as a model and a batch whose payload is read as
    /// a list, so the dispatcher's two payload shapes compile in the tree the test drives.
    /// </summary>
    private const string Webhooks =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {},
          "webhooks": {
            "newIssue": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "required": ["id"],
                        "properties": { "id": { "type": "string" } }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "ok" } }
              }
            },
            "issueBatch": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "array",
                        "items": {
                          "type": "object",
                          "required": ["id"],
                          "properties": { "id": { "type": "string" } }
                        }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "ok" } }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;

    /// <summary>
    /// The probe the test compiles beside the tree: a receiver that records what it read and the
    /// smallest provider the dispatcher needs, driven once with a declared name and once with none.
    /// </summary>
    private const string Probe =
        """
        using System;
        using System.Text.Json;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Contracts;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Records the payload the dispatcher hands it.</summary>
        internal sealed class RecordingReceiver : INewIssueReceiver
        {
            internal NewIssuePayload? Payload { get; private set; }

            public void Receive(NewIssuePayload payload) => Payload = payload;
        }

        /// <summary>The provider the dispatcher reads: one receiver, or nothing.</summary>
        internal sealed class OneReceiver : IServiceProvider
        {
            private readonly object _receiver;

            internal OneReceiver(object receiver) => _receiver = receiver;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(INewIssueReceiver) ? _receiver : null;
        }

        /// <summary>Drives the dispatcher the test surfaces as a task the test reads.</summary>
        public static class Driver
        {
            /// <summary>Dispatches a declared name and an undeclared one and answers the facts.</summary>
            /// <returns>The status and webhook of each dispatch, with the id the receiver read.</returns>
            public static async Task<object[]> RunAsync()
            {
                var receiver = new RecordingReceiver();
                var dispatcher = new AcmeReceiverDispatcher(new OneReceiver(receiver));
                using var document = JsonDocument.Parse("{\"id\":\"abc-123\"}");
                var payload = document.RootElement.Clone();

                var delivered = await dispatcher.DispatchAsync("newIssue", payload, CancellationToken.None);
                var unknown = await dispatcher.DispatchAsync("notDeclared", payload, CancellationToken.None);

                return
                [
                    delivered.Status.ToString(),
                    delivered.Webhook,
                    receiver.Payload!.Id,
                    unknown.Status.ToString(),
                    unknown.Webhook,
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