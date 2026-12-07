using Microsoft.CodeAnalysis;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// The incremental generator a consumer's compilation loads. Its pipeline is empty for now: no
/// document input is declared yet, and the sources it will answer come from the core's parse and
/// emit path.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class OpenApiSourceGenerator : IIncrementalGenerator
{
    /// <summary>Registers the incremental pipeline.</summary>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
    }
}