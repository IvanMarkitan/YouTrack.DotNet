using System.Text.Json;

namespace YouTrack.DotNet.Generator;

internal sealed class BodyInfo
{
    public required string ContentType { get; init; }

    public required JsonElement Schema { get; init; }

    public BodyKind Kind => MediaTypes.KindOf(ContentType);

    public bool IsMultipart => Kind == BodyKind.Multipart;
}