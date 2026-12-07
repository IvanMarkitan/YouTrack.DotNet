namespace OpenApiDotNetCodeGen.Tests;

using System.Globalization;
using System.Text.Json.Nodes;

/// <summary>Guards the public facade: results and counts, not console output.</summary>
public sealed class GenerationTests
{
    [Fact]
    public void Generate_WritesTheTreeAndReportsCounts()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, ValidSpec);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.ModelCount);
            Assert.Equal(1, result.OperationCount);
            Assert.Equal("https://example.test/api/", result.BaseUrl);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);
            Assert.DoesNotContain(result.Warnings, warning => warning.Contains("no model domain"));
            Assert.True(File.Exists(Path.Combine(contracts, "Models", "Document", "Document.cs")));
            Assert.NotEmpty(Directory.GetFiles(
                Path.Combine(contracts, "Models"),
                "*.cs",
                SearchOption.AllDirectories));
            Assert.NotEmpty(Directory.GetFiles(
                Path.Combine(sdk, "Features"),
                "*.cs",
                SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_AnswersEveryFileItWroteAsText()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, ValidSpec);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // The answer is the tree: every code, project or readme file the run laid down is in the
            // set, and each one carries the text that landed.
            var onDisk = Directory
                .GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(static path =>
                    path.EndsWith(".cs", StringComparison.Ordinal) ||
                    path.EndsWith(".csproj", StringComparison.Ordinal) ||
                    path.EndsWith(".slnx", StringComparison.Ordinal) ||
                    path.EndsWith(".md", StringComparison.Ordinal))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            Assert.Equal(
                onDisk,
                result.Files
                    .Select(static file => file.Path)
                    .Order(StringComparer.OrdinalIgnoreCase));
            Assert.All(result.Files, file => Assert.Equal(File.ReadAllText(file.Path), file.Text));

            var model = Assert.Single(
                result.Files,
                static file => file.Path.EndsWith("Document.cs", StringComparison.Ordinal));
            Assert.Contains("record Document", model.Text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WithoutScaffold_WritesTheSourcesAndNothingElse()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, ValidSpec);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Null(result.SolutionFile);
            Assert.Null(result.OutputManifestFile);
            Assert.Empty(result.ScaffoldedFiles);
            Assert.All(
                result.Files,
                static file => Assert.EndsWith(".cs", file.Path, StringComparison.Ordinal));

            // Nothing but the sources landed: apart from the spec itself, every file is a source.
            var onDisk = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            Assert.DoesNotContain(
                onDisk,
                static path =>
                    path.EndsWith(".csproj", StringComparison.Ordinal) ||
                    path.EndsWith(".slnx", StringComparison.Ordinal) ||
                    path.Contains("apigen.manifest", StringComparison.Ordinal));
            Assert.Equal(
                onDisk.Length - 1,
                onDisk.Except([specPath], StringComparer.OrdinalIgnoreCase)
                    .Count(static path => path.EndsWith(".cs", StringComparison.Ordinal)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_GroupsByTheFirstTagAndSkipsTheVersionSegment()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/customers": {
                      "get": {
                        "tags": [ "Clients" ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/v1/reports": {
                      "get": { "responses": { "204": { "description": "done" } } }
                    }
                  },
                  "components": { "schemas": { "Customer": { "type": "object" } } }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.True(File.Exists(Path.Combine(sdk, "Features", "Clients", "ClientsClient.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "Features", "Reports", "ReportsClient.cs")));
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features", "Customers")));
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features", "V1")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_NestsATagBeneathTheParentItDeclares()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "tags": [
                    { "name": "Issues" },
                    { "name": "Issue Attachments", "parent": "Issues" }
                  ],
                  "paths": {
                    "/issues": {
                      "get": {
                        "tags": [ "Issues" ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/issues/{id}/attachments": {
                      "get": {
                        "tags": [ "Issue Attachments" ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": { "schemas": { "Issue": { "type": "object" } } }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // The child tag's slice sits inside its parent's folder, and the parent keeps its own.
            Assert.True(File.Exists(
                Path.Combine(sdk, "Features", "Issues", "IssueAttachments", "IssueAttachmentsClient.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "Features", "Issues", "IssuesClient.cs")));
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features", "IssueAttachments")));

            // The nested group's type name runs its segments together, so a route constant is still
            // a single identifier.
            var endpoints = File.ReadAllText(Path.Combine(
                sdk,
                "Features",
                "Issues",
                "IssueAttachments",
                "IssuesIssueAttachmentsEndpoints.cs"));
            Assert.Contains("public static class IssuesIssueAttachments", endpoints, StringComparison.Ordinal);

            var client = ReadClient(sdk, "IssueAttachmentsClient.cs");
            Assert.Contains(
                "ApiEndpoints.IssuesIssueAttachments.ByIdAttachments",
                client,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesNoClassForAUnionSchema()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/wrappers": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Wrapper" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Whole": { "oneOf": [ { "type": "string" } ] },
                      "Wrapper": {
                        "type": "object",
                        "properties": { "item": { "$ref": "#/components/schemas/Whole" } }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.ModelCount);
            Assert.Contains(result.LintFindings, finding =>
                finding.Message == "$/components/schemas/Whole: oneOf has no discriminated base, so the value is raw JSON");
            Assert.Empty(result.UntypedReferences);

            var models = Path.Combine(contracts, "Models");
            var files = Directory.GetFiles(models, "*.cs", SearchOption.AllDirectories);
            Assert.Equal(2, files.Length);
            var wrapper = File.ReadAllText(files.Single(path => Path.GetFileName(path) == "Wrapper.cs"));
            Assert.Contains("public UnionValue? Item { get; init; }", wrapper);

            // The union the schema declares is carried by one type of the document's own, written
            // beside the models and read through a converter that keeps the JSON as it arrived.
            var carrier = File.ReadAllText(files.Single(path => Path.GetFileName(path) == "UnionValue.cs"));
            Assert.Contains("[JsonConverter(typeof(UnionValue.Converter))]", carrier);
            Assert.Contains("public string? AsString()", carrier);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_TypesAUnionOfADiscriminatedHierarchyAsItsBase()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {},
                  "components": {
                    "schemas": {
                      "Animal": {
                        "type": "object",
                        "discriminator": { "propertyName": "kind" },
                        "required": ["kind"],
                        "properties": { "kind": { "type": "string" } }
                      },
                      "Cat": {
                        "allOf": [
                          { "$ref": "#/components/schemas/Animal" },
                          { "type": "object", "properties": { "chases": { "type": "boolean" } } }
                        ]
                      },
                      "Dog": {
                        "allOf": [
                          { "$ref": "#/components/schemas/Animal" },
                          { "type": "object", "properties": { "barks": { "type": "boolean" } } }
                        ]
                      },
                      "Pet": {
                        "oneOf": [
                          { "$ref": "#/components/schemas/Cat" },
                          { "$ref": "#/components/schemas/Dog" }
                        ]
                      },
                      "Holder": {
                        "type": "object",
                        "properties": { "pet": { "$ref": "#/components/schemas/Pet" } }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(4, result.ModelCount);
            Assert.DoesNotContain(result.LintFindings, finding => finding.Message.Contains("oneOf"));
            Assert.Empty(result.UntypedReferences);

            var models = Path.Combine(contracts, "Models");
            Assert.DoesNotContain(
                Directory.GetFiles(models, "*.cs", SearchOption.AllDirectories),
                file => Path.GetFileName(file) == "Pet.cs");
            var holder = File.ReadAllText(
                Directory.GetFiles(models, "Holder.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public Animal? Pet { get; init; }", holder);

            // The base names its own subtypes, so System.Text.Json resolves the union without the
            // hand-written converter the generator used to scaffold.
            var animal = File.ReadAllText(
                Directory.GetFiles(models, "Animal.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("using System.Text.Json.Serialization;", animal);
            Assert.Contains("[JsonPolymorphic(TypeDiscriminatorPropertyName = \"kind\")]", animal);
            Assert.Contains("[JsonDerivedType(typeof(Cat), \"Cat\")]", animal);
            Assert.Contains("[JsonDerivedType(typeof(Dog), \"Dog\")]", animal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ServesARemoteBaseAndEmitsTheHierarchyItAnchors()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/pets": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Kitten" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Animal": {
                        "type": "object",
                        "discriminator": {
                          "propertyName": "kind",
                          "mapping": { "dog": "https://schemas.test/pets.json#/components/schemas/Dog" }
                        },
                        "properties": { "kind": { "type": "string" } }
                      },
                      "Kitten": {
                        "allOf": [
                          { "$ref": "https://schemas.test/pets.json#/components/schemas/Pet" },
                          { "type": "object", "properties": { "cute": { "type": "boolean" } } }
                        ]
                      },
                      "Kennel": {
                        "type": "object",
                        "properties": {
                          "dogs": {
                            "type": "array",
                            "items": { "$ref": "https://schemas.test/pets.json#/components/schemas/Dog" }
                          }
                        }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");
            var reads = new Dictionary<string, int>(StringComparer.Ordinal);
            const string Served =
                """
                {
                  "components": {
                    "schemas": {
                      "Pet": {
                        "type": "object",
                        "discriminator": {
                          "propertyName": "kind",
                          "mapping": { "dog": "#/components/schemas/Dog" }
                        },
                        "properties": { "kind": { "type": "string" } }
                      },
                      "Dog": {
                        "allOf": [
                          { "$ref": "#/components/schemas/Pet" },
                          { "type": "object", "properties": { "bark": { "type": "string" } } }
                        ]
                      }
                    }
                  }
                }
                """;

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
                RemoteDocuments = url =>
                {
                    reads[url] = reads.TryGetValue(url, out var seen) ? seen + 1 : 1;
                    return url == "https://schemas.test/pets.json"
                        ? SpecDocument.TryParse(Served)
                        : Result<JsonObject, DocumentFailure>.Fail(
                            new DocumentFailure.MissingDocument(url, url));
                },
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, reads["https://schemas.test/pets.json"]);
            Assert.Empty(result.UntypedReferences);

            var models = Path.Combine(contracts, "Models");
            var pet = File.ReadAllText(
                Directory.GetFiles(models, "Pet.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("[JsonPolymorphic(TypeDiscriminatorPropertyName = \"kind\")]", pet);
            Assert.Contains("[JsonDerivedType(typeof(Dog), \"dog\")]", pet);
            Assert.Contains("[JsonDerivedType(typeof(Kitten), \"Kitten\")]", pet);

            var kitten = File.ReadAllText(
                Directory.GetFiles(models, "Kitten.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public partial record Kitten : Pet", kitten);
            Assert.Contains("public bool? Cute { get; init; }", kitten);

            // The subtype the local mapping names is a model of the tree, deriving from the base it
            // was written against in the document that served it.
            var dog = File.ReadAllText(
                Directory.GetFiles(models, "Dog.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public partial record Dog : Pet", dog);
            Assert.Contains("public string? Bark { get; init; }", dog);

            var kennel = File.ReadAllText(
                Directory.GetFiles(models, "Kennel.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("List<Dog>", kennel);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesAModelForAnInlineBodyAndResponse()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/things": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": {
                                  "type": "object",
                                  "properties": { "id": { "type": "integer" } }
                                }
                              }
                            }
                          }
                        }
                      },
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "schema": {
                                "type": "object",
                                "properties": { "name": { "type": "string" } }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "no content" } }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(2, result.ModelCount);
            Assert.DoesNotContain(result.Warnings, warning => warning.Contains("no model domain"));
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);

            var models = Path.Combine(contracts, "Models");
            var body = File.ReadAllText(
                Path.Combine(models, "Requests", "PostThingsRequest.cs"));
            Assert.Contains("public string? Name { get; init; }", body);
            var response = File.ReadAllText(
                Path.Combine(models, "Responses", "GetThingsResponse.cs"));
            Assert.Contains("public int? Id { get; init; }", response);
            Assert.Single(Directory.GetFiles(models, "PostThingsRequest.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(models, "GetThingsResponse.cs", SearchOption.AllDirectories));
            Assert.Contains("2 root model(s) by direction", result.ModelDomainsPolicy);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_KeepsASchemaUsedBothWaysInItsDomainFolder()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/gadgets": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "$ref": "#/components/schemas/Gadget" }
                              }
                            }
                          }
                        }
                      },
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "schema": { "$ref": "#/components/schemas/Gadget" }
                            }
                          }
                        },
                        "responses": { "204": { "description": "no content" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Gadget": {
                        "type": "object",
                        "properties": { "id": { "type": "integer" } }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.True(File.Exists(Path.Combine(contracts, "Models", "Gadget", "Gadget.cs")));
            Assert.False(Directory.Exists(Path.Combine(contracts, "Models", "Requests")));
            Assert.False(Directory.Exists(Path.Combine(contracts, "Models", "Responses")));
            Assert.DoesNotContain("by direction", result.ModelDomainsPolicy);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Four query and header parameters become one record, and their defaults and descriptions
    /// move onto its members; three stay arguments, so the threshold is the pair this pins.
    /// </summary>
    [Fact]
    public void Generate_GroupsFourQueryAndHeaderParametersAndKeepsThreeAsArguments()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/three": {
                      "get": {
                        "parameters": [
                          { "name": "one", "in": "query", "schema": { "type": "string" } },
                          { "name": "two", "in": "query", "schema": { "type": "string" } },
                          { "name": "three", "in": "query", "schema": { "type": "string" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/four": {
                      "get": {
                        "parameters": [
                          {
                            "name": "fields",
                            "in": "query",
                            "description": "The fields to return.",
                            "schema": {
                              "type": "string",
                              "default": "$type,id,created,updated,summary,description,project,reporter,attachments"
                            }
                          },
                          { "name": "query", "in": "query", "schema": { "type": "string" } },
                          { "name": "top", "in": "query", "schema": { "type": "integer", "default": 10 } },
                          {
                            "name": "X-Ticket",
                            "in": "header",
                            "required": true,
                            "schema": { "type": "string" }
                          }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // Four parameters are one required record argument; a required header and an optional
            // query parameter are members of it, carrying the document's default and description.
            var record = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "GetFourParameters.cs"));
            Assert.Contains("public sealed record GetFourParameters", record);
            Assert.Contains("/// <summary>The fields to return.</summary>", record);
            Assert.Contains("/// <summary>The <c>query</c> parameter.</summary>", record);
            Assert.Contains(
                "public string? Fields { get; init; } = \"$type,id,created,updated,summary,description," +
                "project,reporter,attachments\";",
                record);
            Assert.Contains("public int? Top { get; init; } = 10;", record);
            Assert.Contains("public required string XTicket { get; init; }", record);

            var client = ReadClient(sdk, "FourClient.cs");
            var threeClient = ReadClient(sdk, "ThreeClient.cs");
            var api = ReadClient(sdk, "FourApi.cs");
            Assert.Contains("Contracts.GetFourParameters parameters", client);
            Assert.Contains("Contracts.GetFourParameters parameters", api);
            Assert.Contains("if (parameters.Fields is not null) queryParameters.Add(new(\"fields\", parameters.Fields));", client);
            Assert.Contains(
                "if (parameters.XTicket is not null) request.Headers.TryAddWithoutValidation" +
                "(\"X-Ticket\", parameters.XTicket);",
                client);
            Assert.Contains("/// <param name=\"parameters\">The query and header parameters of the operation.</param>", api);
            Assert.DoesNotContain("/// <param name=\"fields\">", api);

            // Three parameters stay arguments, and no record is written for them.
            Assert.Contains("string? one = null,", threeClient);
            Assert.Contains("string? three = null,", threeClient);
            Assert.DoesNotContain("GetThreeParameters", threeClient);
            Assert.False(File.Exists(
                Path.Combine(contracts, "Models", "Requests", "GetThreeParameters.cs")));

            // The grouped defaults sit on the record instead of a shared constant nobody reads.
            Assert.False(File.Exists(
                Path.Combine(sdk, "Features", "Shared", "ParameterDefaults.cs")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_EndsEverySignatureWithTheRequestHookBeforeTheToken()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/one": {
                      "get": { "tags": [ "Probe" ], "responses": { "204": { "description": "done" } } }
                    },
                    "/two": {
                      "get": {
                        "tags": [ "Probe" ],
                        "parameters": [
                          { "name": "a", "in": "query", "schema": { "type": "string" } },
                          { "name": "b", "in": "query", "schema": { "type": "string" } },
                          { "name": "c", "in": "query", "schema": { "type": "string" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/three": {
                      "get": {
                        "tags": [ "Probe" ],
                        "parameters": [
                          { "name": "a", "in": "query", "schema": { "type": "string" } },
                          { "name": "b", "in": "query", "schema": { "type": "string" } },
                          { "name": "c", "in": "query", "schema": { "type": "string" } },
                          { "name": "d", "in": "query", "schema": { "type": "string" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/four": {
                      "post": {
                        "tags": [ "Probe" ],
                        "requestBody": {
                          "content": {
                            "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                          }
                        },
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // A plain method, three flat arguments, a grouped record and a body: one shape each,
            // and all four end the same way.
            foreach (var fileName in new[] { "ProbeClient.cs", "ProbeApi.cs" })
            {
                var lines = ReadClient(sdk, fileName).Split('\n');
                Assert.Equal(
                    4,
                    lines.Count(static line => line.Contains(
                        "Action<HttpRequestMessage>? configureRequest = null",
                        StringComparison.Ordinal)));
                for (var index = 0; index + 2 < lines.Length; index++)
                {
                    if (!lines[index].Contains(
                            "Action<HttpRequestMessage>? configureRequest = null",
                            StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Assert.Equal(
                        "        CancellationToken cancellationToken = default",
                        lines[index + 1].TrimEnd('\r'));
                    Assert.Equal(
                        fileName == "ProbeApi.cs" ? "    );" : "    )",
                        lines[index + 2].TrimEnd('\r'));
                }
            }

            Assert.Equal(
                4,
                ReadClient(sdk, "ProbeClient.cs")
                    .Split("configureRequest?.Invoke(request);", StringSplitOptions.None)
                    .Length - 1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RunsTheRequestHookAfterTheBodyAndBeforeTheSend()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/items": {
                      "post": {
                        "tags": [ "Probe" ],
                        "parameters": [
                          { "name": "configureRequest", "in": "query", "schema": { "type": "string" } }
                        ],
                        "requestBody": {
                          "content": {
                            "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                          }
                        },
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            var client = ReadClient(sdk, "ProbeClient.cs");

            // The document's own parameter keeps the name, and the hook takes the next one.
            Assert.Contains("string? configureRequest = null,", client);
            Assert.Contains("Action<HttpRequestMessage>? configureRequest2 = null,", client);

            var content = client.IndexOf("request.Content = JsonBody(body);", StringComparison.Ordinal);
            var hook = client.IndexOf("configureRequest2?.Invoke(request);", StringComparison.Ordinal);
            var send = client.IndexOf(
                "return await SendRequiredEnvelopeAsync<Contracts.Doc>(request, HttpCompletionOption.ResponseContentRead, cancellationToken)",
                StringComparison.Ordinal);
            Assert.True(content >= 0, "the body is not written");
            Assert.True(hook > content, "the hook runs before the body is written");
            Assert.True(send > hook, "the hook runs after the request is sent");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReturnsAnEnvelopeFromEveryMethod()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/doc": {
                      "get": {
                        "tags": [ "Probe" ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                            }
                          }
                        }
                      }
                    },
                    "/docs": {
                      "get": {
                        "tags": [ "Probe" ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Doc" } }
                              }
                            }
                          }
                        }
                      }
                    },
                    "/docs/{id}": {
                      "delete": {
                        "tags": [ "Probe" ],
                        "parameters": [
                          { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/note": {
                      "get": {
                        "tags": [ "Probe" ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": { "text/plain": { "schema": { "type": "string" } } }
                          }
                        }
                      }
                    },
                    "/download": {
                      "get": {
                        "tags": [ "Probe" ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/pdf": { "schema": { "type": "string", "format": "binary" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var client = ReadClient(sdk, "ProbeClient.cs");
            var api = ReadClient(sdk, "ProbeApi.cs");

            // One shape per response kind, and every one of them names the envelope.
            Assert.Contains("public async Task<ApiResponse<Contracts.Doc>> GetDocAsync(", client);
            Assert.Contains("public async Task<ApiResponse<IReadOnlyList<Contracts.Doc>>> GetDocsAsync(", client);
            Assert.Contains("public async Task<ApiResponse> DeleteDocsByIdAsync(", client);
            Assert.Contains("public async Task<ApiResponse<string>> GetNoteAsync(", client);
            Assert.Contains("public async Task<ApiResponse<Stream>> GetDownloadAsync(", client);

            // The plan records how much of the body the transport may wait for, and the emitter writes
            // that: every buffered answer reads its content, while the stream stops at the headers so a
            // caller copies it as it arrives.
            Assert.Contains(
                "SendEnvelopeAsync(request, HttpCompletionOption.ResponseContentRead,",
                client);
            Assert.Contains(
                "SendRequiredEnvelopeAsync<Contracts.Doc>(request, HttpCompletionOption.ResponseContentRead,",
                client);
            Assert.Contains(
                "SendArrayEnvelopeAsync<Contracts.Doc>(request, HttpCompletionOption.ResponseContentRead,",
                client);
            Assert.Contains(
                "SendTextEnvelopeAsync(request, HttpCompletionOption.ResponseContentRead,",
                client);
            Assert.Contains(
                "SendStreamEnvelopeAsync(request, HttpCompletionOption.ResponseHeadersRead,",
                client);

            // No signature escapes: the interface and the client state the same envelope.
            foreach (var file in new[] { client, api })
            {
                foreach (var line in file.Split('\n'))
                {
                    if (!line.Contains("Async(", StringComparison.Ordinal) ||
                        !line.Contains("Task<", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Assert.Contains("Task<ApiResponse", line);
                }
            }

            var envelope = File.ReadAllText(Path.Combine(sdk, "Transport", "ApiResponse.cs"));
            Assert.Contains("public HttpStatusCode StatusCode { get; }", envelope);
            Assert.Contains("public bool IsSuccess =>", envelope);
            Assert.Contains("public ApiError? Error { get; }", envelope);
            Assert.Contains("public IReadOnlyDictionary<string, string> Headers { get; }", envelope);
            Assert.Contains("public T Data => Error is null", envelope);

            // A failure is a value, not an exception: the transport builds an ApiError and the
            // method hands back the envelope.
            var error = File.ReadAllText(Path.Combine(sdk, "Transport", "ApiError.cs"));
            Assert.Contains("public sealed record ApiError(HttpStatusCode StatusCode, Uri? RequestUri, string Body)", error);
            Assert.Contains("public static ApiError Read(", error);
            Assert.Contains("public JsonElement? Content { get; init; }", error);
            var runtime = File.ReadAllText(Path.Combine(sdk, "ProbeClient.cs"));
            Assert.Contains("ApiError.Read(response.StatusCode, request.RequestUri, payload)", runtime);
            Assert.Contains("ApiError.Read(response.StatusCode, request.RequestUri, body)", runtime);
            Assert.DoesNotContain("ApiException", runtime, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(sdk, "ProbeApiException.cs")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_SwapsTheBinaryHelperForTheBufferedOne()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/download": {
                      "get": {
                        "tags": [ "Probe" ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/pdf": { "schema": { "type": "string", "format": "binary" } }
                            }
                          }
                        }
                      }
                    }
                  }
                }
                """);

            // The signature and the send call live in the feature's client, the helper they call in
            // the SDK's runtime, so both are read.
            static string Generate(GenerationOptions options)
            {
                Assert.Equal(GenerationStatus.Succeeded, CodeGenerator.Generate(options).Status);
                return ReadClient(options.SdkDirectory, "ProbeClient.cs") +
                    File.ReadAllText(Path.Combine(options.SdkDirectory, "ProbeClient.cs"));
            }

            // The transport sends with ResponseHeadersRead, so the default hands the body back
            // unread and a caller copies a large download as it arrives.
            var streaming = Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "streaming"),
                Scaffold = true,
            });
            Assert.Contains("public async Task<ApiResponse<Stream>> GetDownloadAsync(", streaming);
            Assert.Contains(
                "SendStreamEnvelopeAsync(request, HttpCompletionOption.ResponseHeadersRead,",
                streaming);
            Assert.Contains("private sealed class ResponseStream : Stream", streaming);
            Assert.DoesNotContain("ApiResponse<byte[]>", streaming, StringComparison.Ordinal);

            // Buffering is opt-in: the whole response is read into an array before it is answered.
            var buffered = Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "buffered"),
                Scaffold = true,
                BufferBinaryResponses = true,
            });
            Assert.Contains("public async Task<ApiResponse<byte[]>> GetDownloadAsync(", buffered);
            Assert.Contains(
                "SendBytesEnvelopeAsync(request, HttpCompletionOption.ResponseContentRead,",
                buffered);
            Assert.DoesNotContain("ResponseStream", buffered, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesAModelForADefsMember()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/pets": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "$ref": "#/components/schemas/Pet" }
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
                        "properties": {
                          "tag": { "$ref": "#/components/schemas/Pet/$defs/Tag" }
                        },
                        "$defs": {
                          "Tag": {
                            "type": "object",
                            "properties": { "label": { "type": "string" } }
                          }
                        }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(2, result.ModelCount);
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains("is not a component schema"));

            var tag = File.ReadAllText(
                Directory.GetFiles(
                    Path.Combine(contracts, "Models"),
                    "PetTag.cs",
                    SearchOption.AllDirectories).Single());
            Assert.Contains("public string? Label { get; init; }", tag);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WarnsAboutComponentsWithoutLosingAnInlineModel()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.3",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/notes": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "schema": {
                                "type": "object",
                                "properties": { "text": { "type": "string" } }
                              }
                            }
                          }
                        },
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  }
                }
                """);

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.ModelCount);
            Assert.Contains(result.LintFindings, finding =>
                finding.Message == "no components.schemas; no component models to generate");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_NamesAScalarRootInsteadOfWideningItAtEachUse()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/statuses": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Status" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Status": { "type": "string", "enum": ["open", "closed"] },
                      "Edge": {
                        "type": "object",
                        "properties": { "status": { "$ref": "#/components/schemas/Status" } }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.ModelCount);
            Assert.Empty(result.UntypedReferences);

            var models = Path.Combine(contracts, "Models");
            var model = Assert.Single(
                Directory.GetFiles(models, "*.cs", SearchOption.AllDirectories),
                path => Path.GetFileName(path) == "Edge.cs");
            Assert.Contains("public Status? Status { get; init; }", File.ReadAllText(model));

            // The enum is a named type of its own, with the converter that spells its texts.
            Assert.Single(
                Directory.GetFiles(models, "Status.cs", SearchOption.AllDirectories));
            Assert.Single(
                Directory.GetFiles(models, "StatusConverter.cs", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_KeepsTheOldTreeWhenAGeneratedFileIsReadOnly()
    {
        var root = Scratch();
        string? locked = null;
        try
        {
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");
            var first = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, ValidSpec),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });
            Assert.Equal(GenerationStatus.Succeeded, first.Status);

            var models = Path.Combine(contracts, "Models");
            var model = Directory
                .GetFiles(models, "*.cs", SearchOption.AllDirectories)
                .Single();
            var before = File.ReadAllText(model);
            locked = model;
            File.SetAttributes(model, FileAttributes.ReadOnly);

            var second = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, TwoModelSpec),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Failed, second.Status);
            Assert.Contains("Document.cs", second.Failure!.Message);
            Assert.Contains("denied", second.Failure.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal([model], Directory.GetFiles(models, "*.cs", SearchOption.AllDirectories));
            Assert.Equal(before, File.ReadAllText(model));
            Assert.False(Directory.Exists(models + ".tmp"));
            Assert.False(Directory.Exists(models + ".old"));
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features") + ".tmp"));
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features") + ".old"));
        }
        finally
        {
            if (locked is not null && File.Exists(locked))
            {
                File.SetAttributes(locked, FileAttributes.Normal);
            }

            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReportsTheDocumentFactsWhenTheSwapFails()
    {
        var root = Scratch();
        string? locked = null;
        try
        {
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");
            var rules = Path.Combine(root, "domains.json");
            File.WriteAllText(rules, """{ "rules": [ { "prefix": "Nothing", "folder": "Nothing" } ] }""");
            var options = new GenerationOptions
            {
                SpecPath = WriteSpec(root, PatchedSpec),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                ModelDomains = rules,
            };

            var first = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, first.Status);
            Assert.Equal(3, first.ModelCount);
            Assert.Equal(3, first.OperationCount);
            Assert.Equal("https://example.test/api/", first.BaseUrl);
            Assert.Equal(new PatchSummary(0, 0, 0, 1), first.Patch);
            Assert.Equal(
                ["#/components/examples/Note", "#/components/parameters/Limit"],
                first.UntypedReferences);

            locked = Directory
                .GetFiles(Path.Combine(sdk, "Features"), "*.cs", SearchOption.AllDirectories)
                .Single(path => path.EndsWith("DocumentsClient.cs", StringComparison.Ordinal));
            File.SetAttributes(locked, FileAttributes.ReadOnly);

            var second = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Failed, second.Status);
            Assert.Contains("could not be generated:", second.Failure!.Message);
            Assert.Equal(3, second.ModelCount);
            Assert.Equal(3, second.OperationCount);
            Assert.Equal(first.BaseUrl, second.BaseUrl);
            Assert.Equal(first.Patch, second.Patch);
            Assert.Equal(first.UntypedReferences, second.UntypedReferences);
            Assert.NotEmpty(second.Warnings);
        }
        finally
        {
            if (locked is not null && File.Exists(locked))
            {
                File.SetAttributes(locked, FileAttributes.Normal);
            }

            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_CommitsAnEmptyModelsTreeWhenTheDocumentHasNoSchemas()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");
            var first = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, ValidSpec),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });
            Assert.Equal(GenerationStatus.Succeeded, first.Status);

            var second = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, NoSchemaSpec),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, second.Status);
            Assert.Equal(0, second.ModelCount);
            Assert.True(Directory.Exists(Path.Combine(contracts, "Models")));
            Assert.Empty(Directory.GetFiles(
                Path.Combine(contracts, "Models"),
                "*.cs",
                SearchOption.AllDirectories));
            Assert.False(Directory.Exists(Path.Combine(contracts, "Models.old")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReportsAFailureWhenTheStagingTreeCannotBeRemoved()
    {
        var root = Scratch();
        var staging = Path.Combine(root, "contracts", "Models.tmp");
        try
        {
            Directory.CreateDirectory(staging);
            MakeUndeletable(staging);

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, ValidSpec),
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Failed, result.Status);
            Assert.Contains("could not be generated:", result.Failure!.Message);
            Assert.Contains("Access to the path", result.Failure.Message);
            Assert.Contains(result.Warnings, warning =>
                warning.Contains("staging tree") && warning.Contains("Models.tmp"));
        }
        finally
        {
            MakeDeletable(staging);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReportsAFailureForAnEmptySpecPath()
    {
        var root = Scratch();
        try
        {
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = string.Empty,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Failed, result.Status);
            Assert.NotNull(result.Failure);
            Assert.False(string.IsNullOrWhiteSpace(result.Failure.Message));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RejectsASchemaViolationBeforeWriting()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "paths": {},
                  "webhooks": {}
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
                ValidateAgainstOfficialSchema = true,
            });

            Assert.Equal(GenerationStatus.SchemaInvalid, result.Status);
            Assert.Equal("3.0", result.SchemaVersion);
            Assert.NotEmpty(result.SchemaFindings);
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_SendsToTheRootAnOperationOrItsPathDeclares()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, IgnoredConstructsSpec);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.ModelCount);
            Assert.Equal(2, result.OperationCount);
            Assert.Equal("https://root.example/api/", result.BaseUrl);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Message.Contains("servers are ignored", StringComparison.Ordinal));
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Message.Contains("callbacks are not generated"));

            var features = string.Join(
                "\n",
                Directory
                    .GetFiles(Path.Combine(sdk, "Features"), "*.cs", SearchOption.AllDirectories)
                    .Select(File.ReadAllText));

            // The operation's own entry is taken as written; the path item's relative one is
            // resolved against the document base.
            Assert.Contains("\"https://op.example/api/\" + ApiEndpoints.", features);
            Assert.Contains("\"https://root.example/api/v2/\" + ApiEndpoints.", features);
            Assert.DoesNotContain("\"https://root.example/api/\" + ApiEndpoints.", features);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// An example written at a parameter, at a media type, at a schema and at a schema's property
    /// reaches the generated docs, and an <c>examples</c> entry reaches a shared one through
    /// <c>components.examples</c>.
    /// </summary>
    [Fact]
    public void Generate_ReadsAnExampleWrittenAtEveryPositionIntoTheDocs()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/widgets": {
                      "post": {
                        "parameters": [
                          {
                            "name": "scope",
                            "in": "query",
                            "example": "everything",
                            "schema": { "type": "string" }
                          },
                          {
                            "name": "shared",
                            "in": "query",
                            "schema": { "type": "string" },
                            "examples": {
                              "sample": { "$ref": "#/components/examples/WidgetSample" }
                            }
                          }
                        ],
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "example": { "name": "probe" },
                              "schema": { "$ref": "#/components/schemas/Widget" }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/grouped": {
                      "get": {
                        "parameters": [
                          { "name": "one", "in": "query", "schema": { "type": "string" } },
                          { "name": "two", "in": "query", "schema": { "type": "string" } },
                          { "name": "three", "in": "query", "schema": { "type": "string" } },
                          {
                            "name": "four",
                            "in": "query",
                            "example": "grouped",
                            "schema": { "type": "string" }
                          }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "examples": {
                      "WidgetSample": { "summary": "one", "value": { "name": "shared" } }
                    },
                    "schemas": {
                      "Widget": {
                        "type": "object",
                        "example": { "name": "root" },
                        "properties": {
                          "name": { "type": "string", "example": "property" }
                        }
                      }
                    }
                  }
                }
                """);
            var contracts = Path.Combine(root, "contracts");
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var model = File.ReadAllText(
                Directory.GetFiles(contracts, "Widget.cs", SearchOption.AllDirectories).Single());
            Assert.Contains(
                "/// <remarks>For example: <c>{\"name\":\"root\"}</c>.</remarks>",
                model);
            Assert.Contains("For example: <c>\"property\"</c>.", model);

            var client = ReadClient(sdk, "WidgetsApi.cs");
            Assert.Contains(
                "/// <param name=\"scope\">For example: <c>\"everything\"</c>.</param>",
                client);
            Assert.Contains(
                "/// <param name=\"shared\">For example: <c>{\"name\":\"shared\"}</c>.</param>",
                client);
            Assert.Contains(
                "/// <param name=\"body\">The request body. " +
                "For example: <c>{\"name\":\"probe\"}</c>.</param>",
                client);

            // A parameter hoisted into the record of a wide operation keeps its example too.
            var grouped = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "GetGroupedParameters.cs"));
            Assert.Contains(
                "/// <summary>The <c>four</c> parameter. For example: <c>\"grouped\"</c>.</summary>",
                grouped);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesThePayloadAndRouteOfOneCallback()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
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
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);

            var payload = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "OnEventPayload.cs"));
            Assert.Contains("public partial record OnEventPayload", payload);

            var routes = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "PostSubscriptionsCallbacks.cs"));
            Assert.Contains("public static class PostSubscriptionsCallbacks", routes);
            Assert.Contains("public const string OnEvent = \"{$request.body#/callbackUrl}\";", routes);
            Assert.Contains("<see cref=\"OnEventPayload\"/>", routes);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesTheEntryModelOfASequenceRequestBody()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.2.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/events": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "application/json": {
                              "itemSchema": {
                                "type": "object",
                                "required": ["name"],
                                "properties": { "name": { "type": "string" } }
                              },
                              "itemEncoding": { "contentType": "application/vnd.event+json" }
                            }
                          }
                        },
                        "responses": { "204": { "description": "accepted" } }
                      }
                    }
                  },
                  "components": { "schemas": {} }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);
            Assert.Equal(1, result.OperationCount);

            // The entry of a sequence body is that body's model, so it is written beside the requests.
            var entry = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "PostEventsRequestItem.cs"));
            Assert.Contains("public partial record PostEventsRequestItem", entry);

            var client = ReadClient(sdk, "EventsClient.cs");
            Assert.Contains("List<Contracts.PostEventsRequestItem> body", client);
            Assert.Contains("request.Content = JsonBody(body);", client);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesThePayloadAndReceiverOfOneWebhook()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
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
                    }
                  },
                  "components": { "schemas": {} }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);

            var payload = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "NewIssuePayload.cs"));
            Assert.Contains("public partial record NewIssuePayload", payload);

            var receiver = File.ReadAllText(
                Path.Combine(contracts, "Models", "Requests", "INewIssueReceiver.cs"));
            Assert.Contains("public interface INewIssueReceiver", receiver);
            Assert.Contains("void Receive(NewIssuePayload payload);", receiver);

            // A webhook names no route, so it contributes no operation and no client method.
            Assert.Equal(0, result.OperationCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesTheTargetAndParametersOfOneResponseLink()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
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
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);

            var links = File.ReadAllText(
                Path.Combine(contracts, "Models", "Responses", "ListIssuesLinks.cs"));
            Assert.Contains("public static class ListIssuesLinks", links);
            Assert.Contains("public const string Latest = \"LatestFromListIssuesAsync\";", links);
            Assert.Contains("<c>GET /issues/{id}</c>", links);
            Assert.Contains("It supplies <c>id</c> as <c>$response.body#/0/id</c>.", links);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RefusesAnAdditionalOperationThatIsNotAMethodToken()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.2.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/documents": {
                      "get": { "responses": { "204": { "description": "done" } } },
                      "additionalOperations": {
                        "CO PY": { "responses": { "204": { "description": "done" } } }
                      }
                    }
                  },
                  "components": { "schemas": {} }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.LintFailed, result.Status);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "/documents: additionalOperations key 'CO PY' is not an HTTP method token");
            Assert.False(Directory.Exists(sdk));
            Assert.False(Directory.Exists(contracts));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RefusesAStructuredBodyInAMediaTypeItDoesNotWrite()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/documents": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/xml": {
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
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.LintFailed, result.Status);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "POST /documents: request body media type 'application/xml' is not a syntax the " +
                    "generator writes, so its structured schema is refused; declare application/json, " +
                    "a +json suffix, a form, multipart or text");
            Assert.False(Directory.Exists(sdk));
            Assert.False(Directory.Exists(contracts));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RefusesAPathItemRefChainThatLoops()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/document": { "$ref": "#/paths/~1document" }
                  },
                  "components": { "schemas": {} }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.LintFailed, result.Status);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "/document: path item $ref chain loops at '#/paths/~1document'");
            Assert.False(Directory.Exists(sdk));
            Assert.False(Directory.Exists(contracts));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RefusesTwoComponentsThatShareOneCSharpType()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/docs": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "the lower one",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/issue" } }
                            }
                          }
                        }
                      }
                    },
                    "/docs/upper": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "the upper one",
                            "content": {
                              "application/json": { "schema": { "$ref": "#/components/schemas/Issue" } }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "issue": { "type": "object", "properties": { "id": { "type": "string" } } },
                      "Issue": { "type": "object", "properties": { "key": { "type": "string" } } }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            // Two components are one C# type once PascalCased. Neither is renamed — a suffix would
            // leave a $ref pointing at a type the document never writes — so the run stops and names
            // both, and nothing reaches either directory.
            Assert.Equal(GenerationStatus.LintFailed, result.Status);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "schemas issue, Issue all map to the C# type 'Issue'");
            Assert.False(Directory.Exists(sdk));
            Assert.False(Directory.Exists(contracts));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WarnsAboutAPathParameterTheRouteCannotUse()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/docs/{id}": {
                      "parameters": [
                        { "name": "other", "in": "path", "required": true, "schema": { "type": "string" } }
                      ],
                      "get": { "responses": { "204": { "description": "done" } } }
                    },
                    "/pages/{Id}": {
                      "get": {
                        "parameters": [
                          { "name": "id", "in": "path", "required": true, "schema": { "type": "integer" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": { "schemas": { "Doc": { "type": "object" } } }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(2, result.OperationCount);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "/docs/{id}: path parameter 'other' matches no placeholder segment in the path");
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "GET /pages/{Id}: path parameter 'id' matches no placeholder segment in the path; 'Id' differs only in case");

            // The route is still served: the placeholder becomes the parameter it always was.
            var docs = File.ReadAllText(Path.Combine(sdk, "Features", "Docs", "DocsClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("GetDocsByIdAsync(\n        string id,", docs);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WarnsAboutAParameterContentThatHoldsNoSchema()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/docs": {
                      "get": {
                        "parameters": [
                          { "name": "emptyc", "in": "query", "content": {} },
                          { "name": "noschema", "in": "query", "content": { "application/json": {} } },
                          { "name": "q", "in": "query", "schema": { "type": "string" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": { "schemas": { "Doc": { "type": "object" } } }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.OperationCount);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "GET /docs: parameter 'emptyc' has 'content' but no schema to read");
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "GET /docs: parameter 'noschema' has 'content' but no schema to read");

            // Nothing is typed by either map, so both values stay the untyped fallback.
            var docs = File.ReadAllText(Path.Combine(sdk, "Features", "Docs", "DocsClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "GetDocsAsync(\n        string? emptyc = null,\n        string? noschema = null,",
                docs);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_SendsTheMediaTypeABodyDeclares()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/vendor": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/vnd.api+json; version=1": {
                              "schema": { "$ref": "#/components/schemas/Doc" }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/text": {
                      "post": {
                        "requestBody": {
                          "content": { "text/plain; charset=utf-8": { "schema": { "type": "string" } } }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/anything": {
                      "post": {
                        "requestBody": {
                          "content": { "*/*": { "schema": { "$ref": "#/components/schemas/Doc" } } }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/plain": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": { "schemas": { "Doc": { "type": "object" } } }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(4, result.OperationCount);

            var vendor = File.ReadAllText(Path.Combine(sdk, "Features", "Vendor", "VendorClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("request.Content = JsonBody(body, \"application/vnd.api+json\");", vendor);

            var text = File.ReadAllText(Path.Combine(sdk, "Features", "Text", "TextClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("request.Content = new StringContent(body, Encoding.UTF8, \"text/plain\");", text);

            foreach (var group in new[] { "Anything", "Plain" })
            {
                var client = File.ReadAllText(Path.Combine(sdk, "Features", group, $"{group}Client.cs"))
                    .Replace("\r\n", "\n");
                Assert.Contains("request.Content = JsonBody(body);", client);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesOneFilePartPerBinaryProperty()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/single": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "properties": {
                                  "attachment": { "type": "string", "format": "binary" }
                                }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/pair": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "front", "back" ],
                                "properties": {
                                  "front": { "type": "string", "format": "binary" },
                                  "back": { "type": "string", "format": "binary" }
                                }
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
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var single = File.ReadAllText(
                    Path.Combine(sdk, "Features", "Single", "SingleClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("Stream file,", single);
            Assert.Contains("string fileName,", single);
            Assert.Contains(
                "form.Add(new StreamContent(file), \"attachment\", fileName);",
                single);
            // The interface writes the description; the client inherits it.
            var singleApi = File.ReadAllText(Path.Combine(sdk, "Features", "Single", "SingleApi.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "/// <param name=\"file\">Content of the attachment to upload.</param>",
                singleApi);

            var pair = File.ReadAllText(Path.Combine(sdk, "Features", "Pair", "PairClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("Stream front,", pair);
            Assert.Contains("string frontFileName,", pair);
            Assert.Contains("Stream back,", pair);
            Assert.Contains("string backFileName,", pair);
            Assert.Contains("form.Add(new StreamContent(front), \"front\", frontFileName);", pair);
            Assert.Contains("form.Add(new StreamContent(back), \"back\", backFileName);", pair);
            var pairApi = File.ReadAllText(Path.Combine(sdk, "Features", "Pair", "PairApi.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "/// <param name=\"front\">Content of the <c>front</c> part.</param>",
                pairApi);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Message.StartsWith("POST /pair:", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesTextJsonAndReferencedMultipartParts()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/mixed": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "title" ],
                                "properties": {
                                  "title": { "type": "string" },
                                  "count": { "type": "integer" },
                                  "flag": { "type": "boolean" },
                                  "meta": { "$ref": "#/components/schemas/Meta" },
                                  "summary": { "type": "string" }
                                }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/composed": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": { "$ref": "#/components/schemas/Upload" }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Meta": {
                        "type": "object",
                        "properties": { "name": { "type": "string" } }
                      },
                      "Upload": {
                        "type": "object",
                        "required": [ "front", "back" ],
                        "properties": {
                          "front": { "type": "string", "format": "binary" },
                          "back": { "type": "string", "format": "binary" }
                        }
                      }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var mixed = File.ReadAllText(Path.Combine(sdk, "Features", "Mixed", "MixedClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("string title,", mixed);
            Assert.Contains("Contracts.Meta? meta = null,", mixed);
            Assert.Contains("int? count = null,", mixed);
            Assert.Contains("bool? flag = null,", mixed);
            Assert.Contains("string? summary = null,", mixed);
            Assert.Contains("using System.Globalization;", mixed);
            Assert.Contains("using System.Text;", mixed);
            Assert.Contains("form.Add(new StringContent(title, Encoding.UTF8), \"title\");", mixed);
            Assert.Contains(
                "if (count is not null) form.Add(new StringContent(count.Value.ToString(CultureInfo.InvariantCulture), Encoding.UTF8), \"count\");",
                mixed);
            Assert.Contains(
                "if (flag is not null) form.Add(new StringContent(flag.Value ? \"true\" : \"false\", Encoding.UTF8), \"flag\");",
                mixed);
            Assert.Contains("if (meta is not null) form.Add(JsonBody(meta), \"meta\");", mixed);
            var mixedApi = File.ReadAllText(Path.Combine(sdk, "Features", "Mixed", "MixedApi.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "/// <param name=\"summary\">The <c>summary</c> part.</param>",
                mixedApi);

            var composed = File.ReadAllText(
                    Path.Combine(sdk, "Features", "Composed", "ComposedClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("Stream front,", composed);
            Assert.Contains("string frontFileName,", composed);
            Assert.Contains("form.Add(new StreamContent(front), \"front\", frontFileName);", composed);
            Assert.Contains("form.Add(new StreamContent(back), \"back\", backFileName);", composed);

            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Message.StartsWith("POST /mixed:", StringComparison.Ordinal) ||
                    finding.Message.StartsWith("POST /composed:", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_PrefersAConcreteTextJsonOverAWildcard()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/pick": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/*": {
                              "schema": {
                                "type": "object",
                                "properties": { "name": { "type": "string" } }
                              }
                            },
                            "text/json": {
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
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var client = File.ReadAllText(
                    Path.Combine(sdk, "Features", "Pick", "PickClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("JsonBody(body, \"text/json\")", client);
            Assert.DoesNotContain("application/octet-stream", client);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesAnArrayPartPerEntryOrJoinedAndAppliesTheEncoding()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/upload": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "title", "tags", "doc" ],
                                "properties": {
                                  "title": { "type": "string" },
                                  "tags": { "type": "array", "items": { "type": "string" } },
                                  "scores": { "type": "array", "items": { "type": "integer" } },
                                  "flags": { "type": "array", "items": { "type": "boolean" } },
                                  "doc": { "type": "string", "format": "binary" },
                                  "meta": { "$ref": "#/components/schemas/Meta" }
                                }
                              },
                              "encoding": {
                                "title": { "contentType": "text/markdown" },
                                "scores": { "explode": false },
                                "doc": { "contentType": "application/pdf" },
                                "meta": { "contentType": "application/vnd.api+json" }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Meta": { "type": "object", "properties": { "name": { "type": "string" } } }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var upload = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("IReadOnlyList<string> tags,", upload);
            Assert.Contains("IReadOnlyList<int>? scores = null,", upload);
            Assert.Contains("IReadOnlyList<bool>? flags = null,", upload);
            Assert.Contains("using System.Linq;", upload);
            var uploadApi = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadApi.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "/// <param name=\"tags\">The <c>tags</c> parts, one per entry.</param>",
                uploadApi);
            Assert.Contains(
                "/// <param name=\"scores\">The <c>scores</c> part, its entries comma-joined.</param>",
                uploadApi);
            Assert.Contains(
                "form.Add(new StringContent(title, Encoding.UTF8, \"text/markdown\"), \"title\");",
                upload);
            Assert.Contains(
                "foreach (var tagsEntry in tags)\n        {\n            form.Add(new StringContent(tagsEntry, Encoding.UTF8), \"tags\");\n        }",
                upload);
            Assert.Contains(
                "if (scores is not null) form.Add(new StringContent(string.Join(\",\", scores.Select(scoresEntry => scoresEntry.ToString(CultureInfo.InvariantCulture))), Encoding.UTF8), \"scores\");",
                upload);
            Assert.Contains(
                "foreach (var flagsEntry in flags)\n            {\n                form.Add(new StringContent(flagsEntry ? \"true\" : \"false\", Encoding.UTF8), \"flags\");\n            }",
                upload);
            Assert.Contains(
                "form.Add(new StreamContent(file) { Headers = { ContentType = MediaTypeHeaderValue.Parse(\"application/pdf\") } }, \"doc\", fileName);",
                upload);
            Assert.Contains(
                "if (meta is not null) form.Add(JsonBody(meta, \"application/vnd.api+json\"), \"meta\");",
                upload);

            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Message.StartsWith("POST /upload:", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesAContentTypedPartAsAFilePart()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/upload": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "content" ],
                                "properties": {
                                  "content": { "type": "string", "contentEncoding": "base64" },
                                  "preview": { "type": "string", "contentMediaType": "image/png" },
                                  "note": { "type": "string" }
                                }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // A part whose schema carries raw bytes travels as a file part, because the form
            // serialization has no JSON spelling for bytes: the caller hands over the decoded
            // content and a name, and the part is written as a stream.
            var upload = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("Stream content,\n        string contentFileName,", upload);
            Assert.Contains("Stream preview,\n        string previewFileName,", upload);
            Assert.Contains("string? note = null,", upload);
            Assert.Contains("form.Add(new StreamContent(content), \"content\", contentFileName);", upload);
            Assert.Contains("form.Add(new StreamContent(preview), \"preview\", previewFileName);", upload);
            Assert.Contains("if (note is not null) form.Add(new StringContent(note, Encoding.UTF8), \"note\");", upload);
            Assert.DoesNotContain("JsonBody(content", upload);
            Assert.DoesNotContain("JsonBody(preview", upload);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_NumbersAPartLoopVariableThatWouldShadowAnArgument()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/upload": {
                      "post": {
                        "parameters": [
                          { "name": "tagsEntry", "in": "query", "schema": { "type": "string" } }
                        ],
                        "requestBody": {
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "tags" ],
                                "properties": {
                                  "tags": { "type": "array", "items": { "type": "string" } }
                                }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var upload = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("string? tagsEntry = null,", upload);
            Assert.Contains("foreach (var tagsEntry2 in tags)", upload);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesAnArrayModelPartPerEntryUnlessTheEncodingJoins()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/upload": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "rows" ],
                                "properties": {
                                  "rows": { "type": "array", "items": { "$ref": "#/components/schemas/Row" } },
                                  "blobs": { "type": "array", "items": { "$ref": "#/components/schemas/Row" } },
                                  "vendored": { "type": "array", "items": { "$ref": "#/components/schemas/Row" } }
                                }
                              },
                              "encoding": {
                                "blobs": { "explode": false },
                                "vendored": { "contentType": "application/vnd.api+json" }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Row": { "type": "object", "properties": { "n": { "type": "integer" } } }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var upload = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("IReadOnlyList<Contracts.Row> rows,", upload);
            Assert.Contains("IReadOnlyList<Contracts.Row>? blobs = null,", upload);
            var uploadApi = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadApi.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "/// <param name=\"rows\">The <c>rows</c> parts, one per entry.</param>",
                uploadApi);
            Assert.Contains(
                "/// <param name=\"blobs\">The <c>blobs</c> part, the array as one JSON value.</param>",
                uploadApi);
            Assert.Contains(
                "foreach (var rowsEntry in rows)\n        {\n            form.Add(JsonBody(rowsEntry), \"rows\");\n        }",
                upload);
            Assert.Contains(
                "if (blobs is not null) form.Add(JsonBody(blobs), \"blobs\");",
                upload);
            Assert.Contains(
                "foreach (var vendoredEntry in vendored)\n            {\n                form.Add(JsonBody(vendoredEntry, \"application/vnd.api+json\"), \"vendored\");\n            }",
                upload);

            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Message.StartsWith("POST /upload:", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_CarriesTheHeadersAPartEncodingDeclares()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/upload": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "multipart/form-data": {
                              "schema": {
                                "type": "object",
                                "required": [ "title" ],
                                "properties": {
                                  "title": { "type": "string" },
                                  "doc": { "type": "string", "format": "binary" },
                                  "meta": { "$ref": "#/components/schemas/Meta" }
                                }
                              },
                              "encoding": {
                                "title": {
                                  "headers": {
                                    "X-Example": { "example": "one" },
                                    "X-Default": { "schema": { "type": "string", "default": "raw" } }
                                  }
                                },
                                "doc": {
                                  "headers": { "X-Only": { "schema": { "type": "string", "enum": [ "sole" ] } } }
                                },
                                "meta": {
                                  "headers": { "X-Typed": { "schema": { "type": "string" } } }
                                }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Meta": { "type": "object", "properties": { "name": { "type": "string" } } }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var upload = File.ReadAllText(Path.Combine(sdk, "Features", "Upload", "UploadClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "form.Add(WithHeaders(new StringContent(title, Encoding.UTF8), (\"X-Example\", \"one\"), (\"X-Default\", \"raw\")), \"title\");",
                upload);
            Assert.Contains(
                "form.Add(WithHeaders(new StreamContent(file), (\"X-Only\", \"sole\")), \"doc\", fileName);",
                upload);
            // A header the document types but never values has nothing to send, so the part goes
            // out without it and lint says so rather than the part carrying silent content.
            Assert.Contains("form.Add(JsonBody(meta), \"meta\");", upload);
            Assert.Contains(
                result.LintFindings,
                finding => finding.Message ==
                    "POST /upload: multipart part 'meta' encoding header 'X-Typed' writes no value; it is not sent");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesAFormFieldTheWayItsEncodingSays()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/submit": {
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "application/x-www-form-urlencoded": {
                              "schema": { "$ref": "#/components/schemas/Form" },
                              "encoding": {
                                "tags": { "style": "spaceDelimited", "explode": false },
                                "labels": { "style": "deepObject" },
                                "payload": { "allowReserved": true }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Form": {
                        "type": "object",
                        "properties": {
                          "tags": { "type": "array", "items": { "type": "string" } },
                          "labels": { "type": "object", "additionalProperties": { "type": "string" } },
                          "payload": { "type": "string" },
                          "plain": { "type": "string" }
                        }
                      }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var submit = File.ReadAllText(Path.Combine(sdk, "Features", "Submit", "SubmitClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains(
                "request.Content = FormBody(body, new FormField(\"tags\") { Style = \"spaceDelimited\", Explode = false }, new FormField(\"labels\") { Style = \"deepObject\" }, new FormField(\"payload\") { AllowReserved = true });",
                submit);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_KeepsReservedCharactersOnlyInAnAllowReservedQueryParameter()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/plain": {
                      "get": {
                        "parameters": [
                          { "name": "q", "in": "query", "schema": { "type": "string" } }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/kept": {
                      "get": {
                        "parameters": [
                          {
                            "name": "q",
                            "in": "query",
                            "allowReserved": true,
                            "schema": { "type": "string" }
                          },
                          {
                            "name": "tags",
                            "in": "query",
                            "allowReserved": true,
                            "schema": { "type": "array", "items": { "type": "string" } }
                          },
                          {
                            "name": "X-Tag",
                            "in": "header",
                            "allowReserved": true,
                            "schema": { "type": "string" }
                          }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": { "schemas": {} }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var plain = File.ReadAllText(Path.Combine(sdk, "Features", "Plain", "PlainClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("var url = BuildUri(ApiEndpoints.Plain.Base, queryParameters);", plain);

            var kept = File.ReadAllText(Path.Combine(sdk, "Features", "Kept", "KeptClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("if (q is not null) queryParameters.Add(new(\"q\", q));", kept);
            Assert.Contains(
                "var url = BuildUriReserved(ApiEndpoints.Kept.Base, queryParameters, \"q\", \"tags\");",
                kept);

            var finding = Assert.Single(result.LintFindings);
            Assert.Equal(
                "GET /kept: allowReserved on header parameter 'X-Tag' is ignored; only a query parameter keeps reserved characters",
                finding.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReadsABodyAndAResponseThroughARef()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "servers": [ { "url": "https://example.test/api" } ],
                  "paths": {
                    "/ref": {
                      "post": {
                        "requestBody": { "$ref": "#/components/requestBodies/Payload" },
                        "responses": { "200": { "$ref": "#/components/responses/Ok" } }
                      }
                    },
                    "/eight": {
                      "post": {
                        "requestBody": { "$ref": "#/x-bodies/Hop1" },
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/inline": {
                      "post": {
                        "requestBody": { "$ref": "#/x-bodies/Inline" },
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } },
                    "requestBodies": {
                      "Payload": {
                        "required": true,
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                        }
                      }
                    },
                    "responses": {
                      "Ok": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                        }
                      }
                    }
                  },
                  "x-bodies": {
                    "Hop1": { "$ref": "#/x-bodies/Hop2" },
                    "Hop2": { "$ref": "#/x-bodies/Hop3" },
                    "Hop3": { "$ref": "#/x-bodies/Hop4" },
                    "Hop4": { "$ref": "#/x-bodies/Hop5" },
                    "Hop5": { "$ref": "#/x-bodies/Hop6" },
                    "Hop6": { "$ref": "#/x-bodies/Hop7" },
                    "Hop7": { "$ref": "#/x-bodies/Body" },
                    "Body": {
                      "required": true,
                      "content": { "text/plain": { "schema": { "type": "string" } } }
                    },
                    "Inline": {
                      "required": true,
                      "content": {
                        "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } }
                      }
                    }
                  }
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(3, result.OperationCount);
            Assert.True(File.Exists(Path.Combine(contracts, "Models", "Doc", "Doc.cs")));

            var reference = File.ReadAllText(Path.Combine(sdk, "Features", "Ref", "RefClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("Contracts.Doc>> PostRefAsync(", reference);
            Assert.Contains("Contracts.Doc body,", reference);
            Assert.Contains("request.Content = JsonBody(body);", reference);

            var eight = File.ReadAllText(Path.Combine(sdk, "Features", "Eight", "EightClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("string body,", eight);
            Assert.Contains(
                "request.Content = new StringContent(body, Encoding.UTF8, \"text/plain\");",
                eight);

            var inline = File.ReadAllText(Path.Combine(sdk, "Features", "Inline", "InlineClient.cs"))
                .Replace("\r\n", "\n");
            Assert.Contains("Contracts.Doc body,", inline);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Validate_ReportsTheSchemaFamilyAndMissingFiles()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, ValidSpec);
            var filesBefore = Directory
                .GetFiles(root, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            var valid = CodeGenerator.Validate(specPath);
            Assert.True(valid.Conforms);
            Assert.Equal("3.0", valid.Version);
            Assert.Equal(
                filesBefore,
                Directory
                    .GetFiles(root, "*", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.Ordinal));

            // The official schema does not resolve references, so this document conforms under
            // validate and only lint refuses it.
            var danglingPath = WriteSpec(root, DanglingRefSpec);
            Assert.True(CodeGenerator.Validate(danglingPath).Conforms);
            var refused = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = danglingPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });
            Assert.Equal(GenerationStatus.LintFailed, refused.Status);
            Assert.Contains(
                refused.LintFindings,
                finding => finding.Message.Contains("does not resolve"));

            var missing = CodeGenerator.Validate(Path.Combine(root, "absent.json"));
            Assert.False(missing.Conforms);
            Assert.NotNull(missing.Error);

            var empty = CodeGenerator.Validate(string.Empty);
            Assert.False(empty.Conforms);
            Assert.NotNull(empty.Error);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_IsIdenticalForAReorderedDocument()
    {
        var root = Scratch();
        try
        {
            var first = Path.Combine(root, "first.json");
            var second = Path.Combine(root, "second.json");
            File.WriteAllText(first, ReorderedSpec);
            File.WriteAllText(second, ReorderedSpecTwin);

            var sdkFirst = Path.Combine(root, "sdk-first");
            var contractsFirst = Path.Combine(root, "contracts-first");
            var sdkSecond = Path.Combine(root, "sdk-second");
            var contractsSecond = Path.Combine(root, "contracts-second");

            var left = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = first,
                SdkDirectory = sdkFirst,
                ContractsDirectory = contractsFirst,
            });
            var right = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = second,
                SdkDirectory = sdkSecond,
                ContractsDirectory = contractsSecond,
            });

            Assert.Equal(GenerationStatus.Succeeded, left.Status);
            Assert.Equal(GenerationStatus.Succeeded, right.Status);
            Assert.Equal(left.ModelCount, right.ModelCount);
            Assert.Equal(left.OperationCount, right.OperationCount);
            AssertTreesMatch(sdkFirst, sdkSecond);
            AssertTreesMatch(contractsFirst, contractsSecond);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_IsIdenticalUnderTwoNonInvariantCultures()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Probe", "version": "1.0" },
                  "paths": {
                    "/issues": {
                      "get": {
                        "summary": "Lists <I>italic</I> issues and draws an <IMG src=\"x.png\">",
                        "description": "A <a href=\"https://example.test\">link</a> and <B>bold</B> text.",
                        "operationId": "listIssues",
                        "parameters": [
                          {
                            "name": "limit",
                            "in": "query",
                            "schema": { "type": "number", "default": 1.5 }
                          }
                        ],
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": { "schemas": {} }
                }
                """);

            var sdkTurkish = Path.Combine(root, "sdk-tr");
            var contractsTurkish = Path.Combine(root, "contracts-tr");
            var sdkGerman = Path.Combine(root, "sdk-de");
            var contractsGerman = Path.Combine(root, "contracts-de");
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                var turkish = CodeGenerator.Generate(new GenerationOptions
                {
                    SpecPath = specPath,
                    SdkDirectory = sdkTurkish,
                    ContractsDirectory = contractsTurkish,
                });

                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var german = CodeGenerator.Generate(new GenerationOptions
                {
                    SpecPath = specPath,
                    SdkDirectory = sdkGerman,
                    ContractsDirectory = contractsGerman,
                });

                Assert.Equal(GenerationStatus.Succeeded, turkish.Status);
                Assert.Equal(GenerationStatus.Succeeded, german.Status);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }

            AssertTreesMatch(sdkTurkish, sdkGerman);
            AssertTreesMatch(contractsTurkish, contractsGerman);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The order files come back in is the sort key's order, compared ordinally: models follow the
    /// component name the document spells, feature groups follow the Pascal group key, and neither
    /// follows the order the document writes its paths and components in. Ordinal is what makes the
    /// two orders differ — 'M' (77), 'Z' (90) then 'a' (97) for the raw names, against 'A', 'M', 'Z'
    /// for the group keys — so a culture-aware comparison would quietly reorder the tree.
    /// </summary>
    [Fact]
    public void Generate_OrdersModelsAndFeatureGroupsOrdinal()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.3",
                  "info": { "title": "Order", "version": "1.0" },
                  "paths": {
                    "/apple": {
                      "get": {
                        "tags": ["apple"],
                        "operationId": "listApple",
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/zebra": {
                      "get": {
                        "tags": ["Zebra"],
                        "operationId": "listZebra",
                        "responses": { "204": { "description": "done" } }
                      }
                    },
                    "/mango": {
                      "get": {
                        "tags": ["Mango"],
                        "operationId": "listMango",
                        "responses": { "204": { "description": "done" } }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "apple": { "type": "object", "properties": { "kind": { "type": "string" } } },
                      "Zebra": { "type": "object", "properties": { "stripe": { "type": "string" } } },
                      "Mango": { "type": "object", "properties": { "ripe": { "type": "boolean" } } }
                    }
                  }
                }
                """);

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // The document arrives apple, zebra, mango in both maps; the models come back
            // Mango, Zebra, Apple and the clients Apple, Mango, Zebra.
            var ordered = result.Files
                .Select(static file => Path.GetFileName(file.Path))
                .Where(static name =>
                    name is "Mango.cs" or "Zebra.cs" or "Apple.cs" or
                        "AppleClient.cs" or "MangoClient.cs" or "ZebraClient.cs")
                .ToList();
            Assert.Equal(
                [
                    "Mango.cs",
                    "Zebra.cs",
                    "Apple.cs",
                    "AppleClient.cs",
                    "MangoClient.cs",
                    "ZebraClient.cs",
                ],
                ordered);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_SendsTheCredentialOfEverySchemeItCanCarry()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, SecuritySpec);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var security = File.ReadAllText(Path.Combine(
                sdk,
                "Features",
                "Shared",
                "ProbeClientSecurity.cs"));
            Assert.Contains("public string? HeaderKey { get; set; }", security);
            Assert.Contains("public string? QueryKey { get; set; }", security);
            Assert.Contains("public string? CookieKey { get; set; }", security);
            Assert.Contains("public string? Basic { get; set; }", security);
            Assert.DoesNotContain("Token", security);
            Assert.Contains(
                "The credential of the <c>headerKey</c> security scheme (apiKey in header 'X-Api-Key')",
                security);

            var items = ReadClient(sdk, "ItemsClient.cs");
            Assert.Contains(
                """if (HeaderKey is not null) request.Headers.TryAddWithoutValidation("X-Api-Key", HeaderKey);""",
                items);
            Assert.Contains(
                """if (QueryKey is not null) queryParameters.Add(new("api_key", QueryKey));""",
                items);
            Assert.Contains(
                """if (securityAlternative is 0 && CookieKey is not null) cookies.Add("sid=" + CookieKey);""",
                items);
            Assert.DoesNotContain("Bearer", items);

            var basic = ReadClient(sdk, "BasicClient.cs");
            Assert.Contains(
                """if (Basic is not null) request.Headers.TryAddWithoutValidation("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Basic)));""",
                basic);

            // The operation that writes `security: []` opts out of the root requirement.
            var open = ReadClient(sdk, "OpenClient.cs");
            Assert.DoesNotContain("TryAddWithoutValidation", open);
            Assert.DoesNotContain("cookies", open);
            Assert.DoesNotContain("queryParameters", open);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_SendsTheAlternativeTheClientChooses()
    {
        var root = Scratch();
        try
        {
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, SecuritySpec),
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            var sdk = Path.Combine(root, "sdk");

            var security = File.ReadAllText(Path.Combine(
                sdk,
                "Features",
                "Shared",
                "ProbeClientSecurity.cs"));
            Assert.Contains("public int SecurityAlternative { get; set; }", security);
            Assert.Contains(
                "Which of an operation's <c>security</c> alternatives its requests carry, by index.",
                security);

            // DELETE /items/{id} offers a cookie key first and a basic credential second, so the
            // client's index decides which of the two a request carries.
            var items = ReadClient(sdk, "ItemsClient.cs");
            Assert.Contains("var securityAlternative = Math.Clamp(SecurityAlternative, 0, 1);", items);
            Assert.Contains(
                """if (securityAlternative is 0 && CookieKey is not null) cookies.Add("sid=" + CookieKey);""",
                items);
            Assert.Contains(
                """if (securityAlternative is 1 && Basic is not null) request.Headers.TryAddWithoutValidation("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Basic)));""",
                items);

            // An operation with one alternative offers nothing to choose, so it reads no index.
            var basic = ReadClient(sdk, "BasicClient.cs");
            Assert.DoesNotContain("SecurityAlternative", basic);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WarnsAboutTheSecurityItCannotCarry()
    {
        var root = Scratch();
        try
        {
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root, SecuritySpec),
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Contains(
                "security names 'ghost', which components.securitySchemes does not declare; no credential is sent for it",
                result.Warnings);
            // A mutualTLS scheme is carried by the scaffolded registration's certificate slot rather
            // than a value the client sends, so it is not reported as one no client carries.
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains("mutualTLS", StringComparison.Ordinal));
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains("alternatives", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string ReadClient(string sdk, string fileName) =>
        File.ReadAllText(
            Directory.GetFiles(Path.Combine(sdk, "Features"), fileName, SearchOption.AllDirectories).Single());

    private const string SecuritySpec =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Probe", "version": "1.0" },
          "servers": [ { "url": "https://probe.test/api" } ],
          "security": [ { "token": [], "headerKey": [] } ],
          "paths": {
            "/items": {
              "get": {
                "parameters": [ { "name": "q", "in": "query", "schema": { "type": "string" } } ],
                "responses": { "200": { "description": "ok" } }
              },
              "post": {
                "security": [ { "queryKey": [] } ],
                "responses": { "200": { "description": "ok" } }
              }
            },
            "/items/{id}": {
              "delete": {
                "security": [ { "cookieKey": [] }, { "basic": [] } ],
                "parameters": [ { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } } ],
                "responses": { "200": { "description": "ok" } }
              }
            },
            "/basic": {
              "get": {
                "security": [ { "basic": [] } ],
                "responses": { "200": { "description": "ok" } }
              }
            },
            "/open": {
              "get": {
                "security": [],
                "responses": { "200": { "description": "ok" } }
              }
            },
            "/ghost": {
              "get": {
                "security": [ { "ghost": [] } ],
                "responses": { "200": { "description": "ok" } }
              }
            },
            "/mtls": {
              "get": {
                "security": [ { "mtls": [] } ],
                "responses": { "200": { "description": "ok" } }
              }
            }
          },
          "components": {
            "securitySchemes": {
              "token": { "type": "http", "scheme": "bearer" },
              "headerKey": { "type": "apiKey", "in": "header", "name": "X-Api-Key" },
              "queryKey": { "type": "apiKey", "in": "query", "name": "api_key" },
              "cookieKey": { "type": "apiKey", "in": "cookie", "name": "sid" },
              "basic": { "type": "http", "scheme": "basic" },
              "mtls": { "type": "mutualTLS" }
            },
            "schemas": {
              "Item": { "type": "object", "properties": { "id": { "type": "string" } } }
            }
          }
        }
        """;

    private const string ValidSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Documents", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/documents": {
              "get": {
                "summary": "List documents",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Document": {
                "type": "object",
                "properties": { "id": { "type": "string" } }
              }
            }
          }
        }
        """;

    private const string ReorderedSpec =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Scratch", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/notes": {
              "get": {
                "summary": "List notes",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Note" }
                        }
                      }
                    }
                  }
                }
              },
              "post": {
                "summary": "Create a note",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Note" } }
                  }
                },
                "responses": { "204": { "description": "created" } }
              }
            },
            "/notes/{id}": {
              "get": {
                "summary": "Read a note",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Note" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Note": {
                "type": "object",
                "required": [ "title" ],
                "properties": {
                  "title": { "type": "string" },
                  "body": { "type": "string" },
                  "created": { "type": "string", "format": "date-time" }
                }
              },
              "Tag": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "colour": { "type": "string" }
                }
              }
            }
          }
        }
        """;

    /// <summary>The same document as <see cref="ReorderedSpec"/> with every map written backwards.</summary>
    private const string ReorderedSpecTwin =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Scratch", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/notes/{id}": {
              "get": {
                "summary": "Read a note",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Note" } }
                    }
                  }
                }
              }
            },
            "/notes": {
              "post": {
                "summary": "Create a note",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Note" } }
                  }
                },
                "responses": { "204": { "description": "created" } }
              },
              "get": {
                "summary": "List notes",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Note" }
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Tag": {
                "type": "object",
                "properties": {
                  "colour": { "type": "string" },
                  "name": { "type": "string" }
                }
              },
              "Note": {
                "type": "object",
                "required": [ "title" ],
                "properties": {
                  "created": { "type": "string", "format": "date-time" },
                  "body": { "type": "string" },
                  "title": { "type": "string" }
                }
              }
            }
          }
        }
        """;

    private const string DanglingRefSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Probe", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/things": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "$ref": "#/components/schemas/Missing" }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "A": { "type": "object" }
            }
          }
        }
        """;

    private const string IgnoredConstructsSpec =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Items", "version": "1.0" },
          "servers": [ { "url": "https://root.example/api" } ],
          "webhooks": {
            "/hook": {
              "post": { "responses": { "204": { "description": "ok" } } }
            }
          },
          "paths": {
            "/items": {
              "servers": [ { "url": "v2" } ],
              "get": {
                "servers": [ { "url": "https://op.example/api" } ],
                "callbacks": { "onEvent": {} },
                "responses": { "204": { "description": "ok" } }
              },
              "put": {
                "responses": { "204": { "description": "ok" } }
              }
            }
          },
          "components": {
            "schemas": {
              "Item": {
                "type": "object",
                "properties": { "id": { "type": "string" } }
              }
            }
          }
        }
        """;

    private const string TwoModelSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Probe", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/documents": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    }
                  }
                }
              }
            },
            "/others": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Other" }
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Document": {
                "type": "object",
                "properties": { "id": { "type": "string" } }
              },
              "Other": {
                "type": "object",
                "properties": { "id": { "type": "string" } }
              }
            }
          }
        }
        """;

    private const string NoSchemaSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Probe", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/ping": {
              "get": {
                "responses": { "200": { "description": "ok" } }
              }
            }
          },
          "components": {}
        }
        """;

    private const string PatchedSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Probe", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "security": [ { "Header": [ "perm-token", "read" ] } ],
          "paths": {
            "/documents": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    }
                  }
                }
              }
            },
            "/others": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "$ref": "#/components/schemas/Other" }
                      }
                    }
                  }
                }
              }
            },
            "/thirds": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "$ref": "#/components/schemas/Third" }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "parameters": {
              "Limit": { "name": "limit", "in": "query", "schema": { "type": "integer" } }
            },
            "examples": {
              "Note": { "value": "note" }
            },
            "schemas": {
              "Document": {
                "type": "object",
                "properties": {
                  "id": { "type": "string" },
                  "note": { "$ref": "#/components/examples/Note" }
                }
              },
              "Other": {
                "type": "object",
                "properties": {
                  "id": { "type": "string" },
                  "limit": { "$ref": "#/components/parameters/Limit" },
                  "related": { "$ref": "#/components/schemas/Third", "description": "related" }
                }
              },
              "Third": {
                "type": "object",
                "properties": { "id": { "type": "string" } }
              }
            }
          }
        }
        """;

    /// <summary>A tree that can be read but not deleted on either platform.</summary>
    private static void MakeUndeletable(string directory)
    {
        var file = Path.Combine(directory, "locked.txt");
        File.WriteAllText(file, "locked");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }
    }

    private static void MakeDeletable(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                directory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static string WriteSpec(string directory, string json)
    {
        var path = Path.Combine(directory, "openapi.json");
        File.WriteAllText(path, json);
        return path;
    }

    private static void AssertTreesMatch(string expectedRoot, string actualRoot)
    {
        var expected = Tree(expectedRoot);
        var actual = Tree(actualRoot);
        Assert.Equal(
            expected.Keys.OrderBy(static key => key, StringComparer.Ordinal),
            actual.Keys.OrderBy(static key => key, StringComparer.Ordinal));
        foreach (var (name, text) in expected)
        {
            Assert.True(actual[name] == text, $"{name} differs");
        }
    }

    private static Dictionary<string, string> Tree(string root) =>
        Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(root, path).Replace('\\', '/'),
                File.ReadAllText,
                StringComparer.Ordinal);

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}