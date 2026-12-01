# Polymorphism

YouTrack tags most objects with a `$type` property that names the concrete schema, for example
`"$type":"CreatedDeletedActivityItem"`. The OpenAPI document models this as one discriminator per
root schema; 39 schemas in the document have a discriminator plus at least one descendant, with
between 1 and 27 subtypes each.

## What the generator emits

A schema that has both a discriminator and descendants becomes

```csharp
[YouTrackDiscriminator("$type",
    "CreatedDeletedActivityItem", typeof(CreatedDeletedActivityItem),
    "CommentActivityItem", typeof(CommentActivityItem),
    /* ... */)]
public partial class ActivityItem
{
    public string? Id { get; set; }
    // ...
}
```

The attribute takes a property name followed by alternating `value`/`Type` pairs. The schema's own
`$type` property is **not** emitted on such a class, because the converter owns that member.

Schemas without descendants keep a normal `public string Type { get; set; }` property bound to
`$type` — `Issue` is an example.

## Reading

`YouTrackDiscriminatorConverterFactory` installs a converter for every type carrying the attribute.
On read it:

1. parses the whole object into a `JsonDocument` first,
2. looks up `$type` wherever it appears in that object,
3. maps the value to a CLR type and deserializes the same JSON into that type,
4. if `$type` is missing or unknown, deserializes into the declared type instead.

```csharp
var activities = await client.GetIssuesByIdActivitiesAsync("DEMO-1");
// elements are CreatedDeletedActivityItem, CommentActivityItem, ... depending on $type
```

Because the object is buffered before dispatch, the discriminator may be the **last** property.
That is not optional: YouTrack returns it late, and `System.Text.Json`'s built-in
`[JsonPolymorphic]` rejects exactly that shape (see below).

## Writing

On write the converter serializes the runtime type, then emits `{ "$type": "...", ...properties }`
with the discriminator first. The value written is the schema name from the attribute map, so a
`CommentActivityItem` sent back to the server carries `"$type":"CommentActivityItem"`.

```json
{"$type":"CreatedDeletedActivityItem","id":"a-1","timestamp":123}
```

Members that are `null` are dropped by the shared options (`DefaultIgnoreCondition = WhenWritingNull`),
and the discriminator is never duplicated.

## Why not `[JsonPolymorphic]`

`[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]` requires the discriminator to be the
**first** property of every object. A live `GET /issues` failed with

```
System.Text.Json.JsonException: The metadata property is either not supported by the type
or is not the first property in the deserialized JSON object. Path: $[0].updater.$type
```

even though a hand-written stub with `$type` first worked. The converter removes the ordering
constraint and additionally tolerates a missing discriminator, which the built-in support does not.

## Caveats

* **Unknown `$type` values** deserialize as the declared base class. The base properties are
  populated and the subtype's own properties are discarded. If YouTrack returns a type the spec
  does not list, extend the attribute map in the generator — not in the generated file.
* **Nested objects** go through the converter only when the declaring property uses a type that
  carries the attribute. A property typed `JsonElement?` keeps raw JSON by design.
* **Serialization of a derived instance through a base-typed variable** still uses the runtime
  type, because the converter serializes `value.GetType()` before writing.
* A converter is registered only for types with the attribute (`inherit: false`), so derived
  classes without their own `[YouTrackDiscriminator]` are serialized by the default contract —
  their inherited `$type` is not written, and the base's converter is not applied to them.

See [Models](Models) for the list of roots and their subtype counts, and the
[test suite](Testing) for the regression tests covering both the late-discriminator and
missing-discriminator paths.