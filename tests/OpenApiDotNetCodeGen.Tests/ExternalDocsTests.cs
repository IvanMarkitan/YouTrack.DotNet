using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the links a scaffold writes from the document's <c>externalDocs</c>: the root's URL lands
/// in each package readme, an operation's own URL — or the one its first documented tag writes —
/// lands in the method's remarks, and a value that is not an absolute URL is written nowhere.
/// </summary>
public sealed class ExternalDocsTests
{
    [Fact]
    public void Generate_WritesTheRootLinkIntoTheReadmeAndTheTaggedOrOwnLinkIntoTheRemarks()
    {
        var root = Scratch();
        try
        {
            Generate(root, Document("""{ "url": "https://acme.test/docs" }"""));

            var sdkReadme = Path.Combine(root, "Acme.Sdk", "README.md");
            Assert.Equal(
                "# Acme.Sdk\n\nTyped client for the Acme API.\n\n" +
                "See [the API documentation](https://acme.test/docs).\n",
                AsLf(File.ReadAllText(sdkReadme)));

            var contractsReadme = Path.Combine(root, "Acme.Contracts", "README.md");
            Assert.Equal(
                "# Acme.Contracts\n\nModels for the Acme client.\n\n" +
                "See [the API documentation](https://acme.test/docs).\n",
                AsLf(File.ReadAllText(contractsReadme)));

            // listThings carries the things tag, which writes the URL; addThing writes its own URL,
            // which wins over its tag's.
            var things = Read(root, "ThingsApi.cs");
            Assert.Contains(
                "/// <remarks>See <see href=\"https://acme.test/things\">the API documentation</see>.</remarks>",
                things,
                StringComparison.Ordinal);
            Assert.Contains(
                "/// <remarks>See <see href=\"https://acme.test/things/add\">the API documentation</see>.</remarks>",
                things,
                StringComparison.Ordinal);

            // A tag that writes none and an operation whose URL is not absolute write no remark, and
            // the unreadable text reaches no file.
            Assert.DoesNotContain("<remarks>See", Read(root, "OtherApi.cs"), StringComparison.Ordinal);
            Assert.DoesNotContain("<remarks>See", Read(root, "BrokenApi.cs"), StringComparison.Ordinal);
            Assert.DoesNotContain("docs/local", Read(root, "BrokenApi.cs"), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesTheReadmeWithoutALinkWhenTheRootUrlIsNotOne()
    {
        var root = Scratch();
        try
        {
            Generate(root, Document("""{ "url": "docs/local" }"""));

            Assert.Equal(
                "# Acme.Sdk\n\nTyped client for the Acme API.\n",
                AsLf(File.ReadAllText(Path.Combine(root, "Acme.Sdk", "README.md"))));
            Assert.DoesNotContain(
                "docs/local",
                string.Concat(
                    Directory.GetFiles(root, "*.md", SearchOption.AllDirectories)
                        .Select(File.ReadAllText)),
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Generate(string root, string document)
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
            PackageDescription = "Typed client for the Acme API.",
            PackageContractsDescription = "Models for the Acme client.",
        });

        Assert.Equal(GenerationStatus.Succeeded, result.Status);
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

    private static string Read(string root, string fileName) =>
        File.ReadAllText(
            Directory.GetFiles(root, fileName, SearchOption.AllDirectories).Single());

    private static string AsLf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// A document whose one tag points at a URL, with four operations covering each position: a
    /// tagged operation, an operation writing its own, a tagless one, and one whose URL is relative.
    /// </summary>
    private static string Document(string? rootExternalDocs)
    {
        var listThings = Operation("listThings");
        listThings["tags"] = new JsonArray { "things" };

        var addThing = Operation("addThing");
        addThing["tags"] = new JsonArray { "things" };
        addThing["externalDocs"] = new JsonObject { ["url"] = "https://acme.test/things/add" };

        var pingOther = Operation("pingOther");
        pingOther["tags"] = new JsonArray { "other" };

        var pingBroken = Operation("pingBroken");
        pingBroken["externalDocs"] = new JsonObject { ["url"] = "docs/local" };

        var document = new JsonObject
        {
            ["openapi"] = "3.0.1",
            ["info"] = new JsonObject { ["title"] = "Acme", ["version"] = "2026.3" },
            ["tags"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "things",
                    ["externalDocs"] = new JsonObject { ["url"] = "https://acme.test/things" },
                },
                new JsonObject { ["name"] = "other" },
            },
            ["servers"] = new JsonArray { new JsonObject { ["url"] = "https://acme.test/api/" } },
            ["paths"] = new JsonObject
            {
                ["/things"] = new JsonObject { ["get"] = listThings, ["post"] = addThing },
                ["/other"] = new JsonObject { ["get"] = pingOther },
                ["/broken"] = new JsonObject { ["get"] = pingBroken },
            },
            ["components"] = new JsonObject { ["schemas"] = new JsonObject() },
        };

        if (rootExternalDocs is not null)
        {
            document["externalDocs"] = JsonNode.Parse(rootExternalDocs);
        }

        return document.ToJsonString();
    }

    private static JsonObject Operation(string operationId) => new()
    {
        ["operationId"] = operationId,
        ["responses"] = new JsonObject
        {
            ["204"] = new JsonObject { ["description"] = "done" },
        },
    };
}