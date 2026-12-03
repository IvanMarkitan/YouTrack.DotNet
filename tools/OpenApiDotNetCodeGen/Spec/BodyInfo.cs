using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class BodyInfo
{
    public required string ContentType { get; init; }

    public required JsonElement Schema { get; init; }

    public BodyKind Kind => MediaTypes.KindOf(ContentType, Schema);

    public bool IsMultipart => Kind == BodyKind.Multipart;
}