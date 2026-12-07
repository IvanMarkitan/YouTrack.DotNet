using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the failure body a document writes as <c>application/problem+json</c>: the schema becomes a
/// model the tree carries, the runtime's <c>ApiError</c> reads a matching body into it, and a body
/// that does not match keeps only the raw <c>Content</c> it read before.
/// </summary>
public sealed class ProblemDocumentTests
{
    [Fact]
    public void Generate_TypesTheInlineProblemBodyAndReadsAmatchingBody()
    {
        var root = Scratch();
        try
        {
            var result = Generate(root, InlineProblem);

            // The failure object sits on the 400 the run does not select as the answer, and still
            // becomes a class: the method's stem plus `Problem`, with the schema's own members.
            var model = ReadOnly(Path.Combine(root, "Acme.Contracts"), "GetThingProblem.cs");
            Assert.Contains("public string? Title { get; init; }", model);
            Assert.Contains("[JsonPropertyName(\"detail\")]", model);
            Assert.Contains("public int? Status { get; init; }", model);

            var error = ReadOnly(Path.Combine(root, "Acme.Sdk", "Transport"), "ApiError.cs");
            Assert.Contains("using Contracts = global::Acme.Contracts;", error);
            Assert.Contains("public Contracts.GetThingProblem? Problem =>", error);
            Assert.Contains("AcmeJson.TypeInfo<Contracts.GetThingProblem>()", error);

            var facts = Drive(Load(result));

            // The matching body fills the typed property with the schema's own member.
            Assert.Equal("Acme.Contracts.GetThingProblem", facts[0]);
            Assert.Equal("Nope", facts[1]);
            Assert.Equal(true, facts[2]);

            // A plain-text body parses as neither shape, so both readings stay null.
            Assert.Equal(true, facts[3]);
            Assert.Equal(true, facts[4]);

            // A JSON body written in another shape keeps the raw value and refuses the typed read.
            Assert.Equal(true, facts[5]);
            Assert.Equal(true, facts[6]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_TypesAReferencedProblemBodyAsTheComponentItNames()
    {
        var root = Scratch();
        try
        {
            var result = Generate(root, ReferencedProblem);

            // A $ref names the component, which is already a model, so no inline copy is written.
            Assert.Empty(Directory.GetFiles(
                Path.Combine(root, "Acme.Contracts"),
                "GetViolationProblem.cs",
                SearchOption.AllDirectories));
            var component = ReadOnly(Path.Combine(root, "Acme.Contracts"), "ProblemViolation.cs");
            Assert.Contains("public string? Detail { get; init; }", component);

            var error = ReadOnly(Path.Combine(root, "Acme.Sdk", "Transport"), "ApiError.cs");
            Assert.Contains("public Contracts.ProblemViolation? Problem =>", error);

            var facts = Drive(Load(result));

            Assert.Equal("Acme.Contracts.ProblemViolation", facts[0]);
            Assert.Equal("Nope", facts[1]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_LeavesThePropertyOutWhenTheOperationsNameDifferentClasses()
    {
        var root = Scratch();
        try
        {
            Generate(root, TwoShapes);

            // One ApiError serves the whole client, so two failure classes cannot both be typed:
            // the property is left out and the raw Content stays the only reading.
            var error = ReadOnly(Path.Combine(root, "Acme.Sdk", "Transport"), "ApiError.cs");
            Assert.DoesNotContain("Problem =>", error);
            Assert.DoesNotContain("using Contracts =", error);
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
    /// A document whose read answers with an object and fails with an inline problem document on a
    /// status the run does not select.
    /// </summary>
    private const string InlineProblem =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/things/{id}": {
              "get": {
                "operationId": "getThing",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "object",
                          "properties": { "id": { "type": "string" } }
                        }
                      }
                    }
                  },
                  "400": {
                    "description": "bad request",
                    "content": {
                      "application/problem+json": {
                        "schema": {
                          "type": "object",
                          "properties": {
                            "type": { "type": "string" },
                            "title": { "type": "string" },
                            "status": { "type": "integer" },
                            "detail": { "type": "string" }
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
    /// A document whose failure body is a reference to a component, written on both a status and
    /// the default entry: the component is the class the runtime reads.
    /// </summary>
    private const string ReferencedProblem =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/violations/{id}": {
              "get": {
                "operationId": "getViolation",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "object",
                          "properties": { "id": { "type": "string" } }
                        }
                      }
                    }
                  },
                  "404": {
                    "description": "missing",
                    "content": {
                      "application/problem+json": {
                        "schema": { "$ref": "#/components/schemas/ProblemViolation" }
                      }
                    }
                  },
                  "default": {
                    "description": "failure",
                    "content": {
                      "application/problem+json": {
                        "schema": { "$ref": "#/components/schemas/ProblemViolation" }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "ProblemViolation": {
                "type": "object",
                "properties": {
                  "type": { "type": "string" },
                  "title": { "type": "string" },
                  "status": { "type": "integer" },
                  "detail": { "type": "string" }
                }
              }
            }
          }
        }
        """;

    /// <summary>
    /// A document whose two operations describe different failure bodies, so no one class can type
    /// the client's <c>ApiError</c>.
    /// </summary>
    private const string TwoShapes =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/things": {
              "get": {
                "operationId": "listThings",
                "responses": {
                  "200": { "description": "ok" },
                  "400": {
                    "description": "bad request",
                    "content": {
                      "application/problem+json": {
                        "schema": {
                          "type": "object",
                          "properties": { "title": { "type": "string" } }
                        }
                      }
                    }
                  }
                }
              }
            },
            "/things/{id}": {
              "get": {
                "operationId": "getThing",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": { "description": "ok" },
                  "404": {
                    "description": "missing",
                    "content": {
                      "application/problem+json": {
                        "schema": {
                          "type": "object",
                          "properties": { "detail": { "type": "string" } }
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
    /// The probe the test compiles beside the tree: it reads a matching problem body, a plain-text
    /// body and a JSON array through the generated failure record, and answers what each one did.
    /// </summary>
    private const string Probe =
        """
        using System;
        using System.Net;
        using Acme.Sdk;

        namespace Probe;

        /// <summary>Reads three failed bodies through the generated failure record.</summary>
        public static class Driver
        {
            /// <summary>Reads the three bodies and answers the typed read of each.</summary>
            /// <returns>The typed property's type name and title, then the raw and typed readings
            /// of the plain-text body and of the JSON array.</returns>
            public static object[] Run()
            {
                var matching = ApiError.Read(
                    HttpStatusCode.BadRequest,
                    new Uri("https://acme.test/api/things/1"),
                    "{\"type\":\"about:blank\",\"title\":\"Nope\",\"status\":400,\"detail\":\"bad\"}");
                var plain = ApiError.Read(HttpStatusCode.BadRequest, null, "Bad request");
                var array = ApiError.Read(HttpStatusCode.BadGateway, null, "[1,2]");

                var property = typeof(ApiError).GetProperty("Problem")!;
                var typed = property.GetValue(matching);
                var title = typed is null
                    ? "<none>"
                    : (string?)typed.GetType().GetProperty("Title")!.GetValue(typed);

                return
                [
                    property.PropertyType.ToString(),
                    title!,
                    matching.Content is not null && typed is not null,
                    ProblemOf(plain) is null,
                    plain.Content is null,
                    ProblemOf(array) is null,
                    array.Content is not null,
                ];
            }

            private static object? ProblemOf(ApiError error) =>
                typeof(ApiError).GetProperty("Problem")?.GetValue(error);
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