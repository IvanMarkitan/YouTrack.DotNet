using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives a webhook and a callback delivery through the dispatcher a scaffolded tree carries, so the
/// hosting path is proven to reach the receiver the document declares, to refuse a representation it
/// does not, and to answer a name or route it does not declare.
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
            var result = Generate(spec, root);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Contains(
                result.ScaffoldedFiles,
                path => path.EndsWith("AcmeReceiverDispatcher.cs", StringComparison.Ordinal));
            Assert.Contains(
                result.ScaffoldedFiles,
                path => path.EndsWith("ReceiverResult.cs", StringComparison.Ordinal));

            var facts = Drive(Load(result, Probe));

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

    [Fact]
    public void Dispatch_AnswersTheRouteACallbackDeclares()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "callbacks.json");
            File.WriteAllText(spec, Callback);
            var result = Generate(spec, root);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var facts = Drive(Load(result, CallbackProbe));

            // A callback is declared on an operation the client calls, but the server makes the call,
            // so the route and verb the document writes reach the receiver a host registered.
            Assert.Equal("Delivered", facts[0]);
            Assert.Equal("POST {$request.body#/callbackUrl}", facts[1]);
            Assert.Equal("evt-1", facts[2]);

            // A route the document declares no callback for comes back as a value, the way a webhook
            // the document does not declare does.
            Assert.Equal("Unknown", facts[3]);
            Assert.Equal("POST /not-declared", facts[4]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Dispatch_RefusesAMediaTypeTheWebhookDoesNotDeclare()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "media-types.json");
            File.WriteAllText(spec, MediaTypeWebhooks);
            var result = Generate(spec, root);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var facts = Drive(Load(result, MediaTypeProbe));

            // The document declares both concrete JSON and its own +json suffix, so either reaches
            // the receiver, parameters and all.
            Assert.Equal("Delivered", facts[0]);
            Assert.Equal("Delivered", facts[1]);

            // A representation the webhook does not declare is answered as a refusal, and the
            // receiver never reads it.
            Assert.Equal("Refused", facts[2]);
            Assert.Equal("newIssue", facts[3]);
            Assert.Equal("2", facts[4]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Generates the client from one document into a scratch folder.</summary>
    private static GenerationResult Generate(string spec, string root) =>
        CodeGenerator.Generate(new GenerationOptions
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

    /// <summary>Compiles the run's sources beside the probe and loads them.</summary>
    private static Assembly Load(GenerationResult result, string probe)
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

                var delivered = await dispatcher.DispatchAsync(
                    "newIssue", null, null, "application/json", payload, CancellationToken.None);
                var unknown = await dispatcher.DispatchAsync(
                    "notDeclared", null, null, "application/json", payload, CancellationToken.None);

                return
                [
                    delivered.Status.ToString(),
                    delivered.Delivery,
                    receiver.Payload!.Id,
                    unknown.Status.ToString(),
                    unknown.Delivery,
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

    /// <summary>
    /// A document whose one webhook declares two JSON representations, a concrete one and its own
    /// <c>+json</c> suffix, so both reach the receiver while a text delivery is refused.
    /// </summary>
    private const string MediaTypeWebhooks =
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
                    },
                    "application/vnd.acme+json": {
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
            }
          },
          "components": { "schemas": {} }
        }
        """;

    /// <summary>
    /// The probe the content-type fact drives: one receiver counting what it reads, dispatched once
    /// through each declared representation and once through a text delivery.
    /// </summary>
    private const string MediaTypeProbe =
        """
        using System;
        using System.Text.Json;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Contracts;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Counts the deliveries it read.</summary>
        internal sealed class RecordingReceiver : INewIssueReceiver
        {
            internal int Reads { get; private set; }

            public void Receive(NewIssuePayload payload) => Reads++;
        }

        /// <summary>The provider the dispatcher reads: one receiver, or nothing.</summary>
        internal sealed class OneReceiver : IServiceProvider
        {
            private readonly object _receiver;

            internal OneReceiver(object receiver) => _receiver = receiver;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(INewIssueReceiver) ? _receiver : null;
        }

        /// <summary>Drives the dispatcher with each representation the document does and does not declare.</summary>
        public static class Driver
        {
            /// <summary>Answers each dispatch's status, the refused webhook and how often the receiver read.</summary>
            /// <returns>The three statuses, the refused name and the receiver's count.</returns>
            public static async Task<object[]> RunAsync()
            {
                var receiver = new RecordingReceiver();
                var dispatcher = new AcmeReceiverDispatcher(new OneReceiver(receiver));
                using var document = JsonDocument.Parse("{\"id\":\"abc-123\"}");
                var payload = document.RootElement.Clone();

                var json = await dispatcher.DispatchAsync(
                    "newIssue", null, null, "application/json", payload, CancellationToken.None);
                var suffix = await dispatcher.DispatchAsync(
                    "newIssue", null, null, "application/vnd.acme+json; charset=utf-8", payload, CancellationToken.None);
                var text = await dispatcher.DispatchAsync(
                    "newIssue", null, null, "text/plain", payload, CancellationToken.None);

                return
                [
                    json.Status.ToString(),
                    suffix.Status.ToString(),
                    text.Status.ToString(),
                    text.Delivery,
                    receiver.Reads.ToString(),
                ];
            }
        }
        """;

    /// <summary>
    /// A document whose one operation declares a callback the server delivers to, so the dispatcher
    /// has a route and verb to answer beside the webhook names it already knows.
    /// </summary>
    private const string Callback =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/subscriptions": {
              "post": {
                "callbacks": {
                  "onEvent": {
                    "{$request.body#/callbackUrl}": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "schema": {
                                "type": "object",
                                "required": ["eventId"],
                                "properties": { "eventId": { "type": "string" } }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "ok" } }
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
    /// The probe the callback fact drives: a receiver for the declared route, and the smallest
    /// provider the dispatcher needs, driven once with the route the document writes and once with
    /// one it does not.
    /// </summary>
    private const string CallbackProbe =
        """
        using System;
        using System.Text.Json;
        using System.Threading;
        using System.Threading.Tasks;
        using Acme.Contracts;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Records the payload the dispatcher hands it.</summary>
        internal sealed class RecordingReceiver : IOnEventReceiver
        {
            internal OnEventPayload? Payload { get; private set; }

            public void Receive(OnEventPayload payload) => Payload = payload;
        }

        /// <summary>The provider the dispatcher reads: one receiver, or nothing.</summary>
        internal sealed class OneReceiver : IServiceProvider
        {
            private readonly object _receiver;

            internal OneReceiver(object receiver) => _receiver = receiver;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(IOnEventReceiver) ? _receiver : null;
        }

        /// <summary>Drives the dispatcher with the declared route and with one it does not declare.</summary>
        public static class Driver
        {
            /// <summary>Answers each dispatch's status, the delivery it named and the id it read.</summary>
            /// <returns>The two statuses, the refused delivery and the event id the receiver read.</returns>
            public static async Task<object[]> RunAsync()
            {
                var receiver = new RecordingReceiver();
                var dispatcher = new AcmeReceiverDispatcher(new OneReceiver(receiver));
                using var document = JsonDocument.Parse("{\"eventId\":\"evt-1\"}");
                var payload = document.RootElement.Clone();

                var delivered = await dispatcher.DispatchAsync(
                    null, "POST", "{$request.body#/callbackUrl}", "application/json", payload, CancellationToken.None);
                var unknown = await dispatcher.DispatchAsync(
                    null, "POST", "/not-declared", "application/json", payload, CancellationToken.None);

                return
                [
                    delivered.Status.ToString(),
                    delivered.Delivery,
                    receiver.Payload!.EventId,
                    unknown.Status.ToString(),
                    unknown.Delivery,
                ];
            }
        }
        """;
}