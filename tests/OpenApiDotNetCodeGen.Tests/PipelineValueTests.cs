using System.Reflection;
using System.Text.Json;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// The values a pipeline may hold: an emit-only run answers its files without touching the disk, and
/// every node of the intermediate representation compares by value, so a rebuild that reads the same
/// document can reuse the step rather than emit it again.
/// </summary>
public sealed class PipelineValueTests
{
    [Fact]
    public void GenerateText_AnswersEveryFileAndWritesNothing()
    {
        var root = Scratch();
        try
        {
            // The document is never written: the run reads the text it was handed, and the path only
            // names the run and the folder its files are answered under.
            var result = CodeGenerator.GenerateText(
                new GenerationOptions
                {
                    SpecPath = Path.Combine(root, "petstore.openapi.json"),
                    SdkDirectory = root,
                },
                PetStore);

            Assert.True(result.Succeeded);
            Assert.NotEmpty(result.Files);
            Assert.All(
                result.Files,
                file => Assert.StartsWith(root + Path.DirectorySeparatorChar, file.Path));
            Assert.Contains(
                result.Files,
                file => file.Path.EndsWith(
                    Path.Combine("Models", "Pet", "Pet.cs"),
                    StringComparison.Ordinal));
            Assert.Contains(
                result.Files,
                file => file.Path.EndsWith(
                    Path.Combine("Transport", "ApiResponse.cs"),
                    StringComparison.Ordinal));

            // The DI extension needs a package a compilation cannot add, so a source-only answer
            // leaves it out and the rest compiles against the base framework.
            Assert.DoesNotContain(
                result.Files,
                file => file.Path.EndsWith(
                    "ServiceCollectionExtensions.cs",
                    StringComparison.Ordinal));

            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Spec_EveryNodeHoldingASchemaComparesByValue()
    {
        var nodes = Reachable(typeof(Spec))
            .Where(type => type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Any(static property =>
                    property.PropertyType == typeof(JsonElement) ||
                    property.PropertyType == typeof(JsonElement?)))
            .ToList();

        // The nodes that keep the document's element: a schema, a property, a parameter, a
        // response and a body. A new one that forgot its equality would hold a rebuild hostage.
        Assert.NotEmpty(nodes);
        Assert.All(
            nodes,
            node =>
            {
                Assert.Equal(
                    node,
                    node.GetMethod(nameof(Equals), [typeof(object)])?.DeclaringType);
                Assert.Equal(
                    node,
                    node.GetMethod(nameof(GetHashCode), Type.EmptyTypes)?.DeclaringType);
            });
    }

    /// <summary>Every node type a value of <paramref name="root"/> reaches, through its properties.</summary>
    private static IEnumerable<Type> Reachable(Type root)
    {
        var seen = new HashSet<Type>();
        var pending = new Stack<Type>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var type = pending.Pop();
            if (!seen.Add(type))
            {
                continue;
            }

            yield return type;

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                foreach (var reached in Shapes(property.PropertyType))
                {
                    if (reached.Namespace == typeof(Spec).Namespace &&
                        reached is { IsClass: true, IsAbstract: false })
                    {
                        pending.Push(reached);
                    }
                }
            }
        }
    }

    /// <summary>A property's type and whatever it is a collection or a nullable of.</summary>
    private static IEnumerable<Type> Shapes(Type type)
    {
        if (type.IsArray)
        {
            return Shapes(type.GetElementType()!);
        }

        if (!type.IsGenericType)
        {
            return [type];
        }

        return type.GetGenericArguments().SelectMany(Shapes);
    }

    [Fact]
    public void Spec_IsTheSamePipelineValueForTheSameDocument()
    {
        var first = SpecLoader.Load(JsonDocument.Parse(PetStore));
        var second = SpecLoader.Load(JsonDocument.Parse(PetStore));

        var comparer = EqualityComparer<Spec>.Default;

        Assert.NotSame(first, second);
        Assert.True(comparer.Equals(first, second));
        Assert.Equal(comparer.GetHashCode(first), comparer.GetHashCode(second));
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private const string PetStore =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Petstore", "version": "1.0.0" },
          "servers": [ { "url": "https://petstore.example.com/api" } ],
          "paths": {
            "/pets": {
              "get": {
                "tags": [ "Pets" ],
                "summary": "List pets",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } }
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
                "required": [ "id" ],
                "properties": {
                  "id": { "type": "string" },
                  "name": { "type": "string" }
                }
              }
            }
          }
        }
        """;
}