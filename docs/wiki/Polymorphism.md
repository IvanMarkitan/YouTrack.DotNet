# Polymorphism

YouTrack tags most objects with a `$type` property that names the concrete schema, for example
`"$type":"CreatedDeletedActivityItem"`. The OpenAPI document models this as one discriminator per
root schema; 39 schemas in the document have a discriminator plus at least one descendant, with
between 1 and 27 subtypes each.

## What the generator emits

A schema that has both a discriminator and descendants becomes

```csharp
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(ActivityItem), "ActivityItem")]
[JsonDerivedType(typeof(CreatedDeletedActivityItem), "CreatedDeletedActivityItem")]
[JsonDerivedType(typeof(CommentActivityItem), "CommentActivityItem")]
// one line per schema in the hierarchy
public partial record ActivityItem
{
    public string? Id { get; init; }
    // ...
}
```

The list names every schema in the hierarchy, **the base first**: YouTrack writes the base's own name
on a base-typed value (`"$type":"User"` on a `User` property), so the base has to answer to that
value. The list is flattened, not just the direct children — the deepest subtype is declared on the
root as well as on its nearest polymorphic base, so a payload can be read through either type.

A polymorphic record does not emit the schema's own `$type` property; `System.Text.Json` owns that
member. Schemas without descendants keep a normal `public string Type { get; init; } = default!;`
property bound to `$type` — `Issue` is an example. It is read-only in the document, so it is not
`required`: a caller never writes it and a response may leave it out.

## Reading

`YouTrackJson.Options` sets `AllowOutOfOrderMetadataProperties = true`, so the discriminator may be
the **last** property of the object:

```json
{"id":"a-1","timestamp":123,"$type":"CreatedDeletedActivityItem"}
```

That setting is not optional. Without it `System.Text.Json` rejects exactly the shape YouTrack sends;
a live `GET /issues` failed with

```
System.Text.Json.JsonException: The metadata property is either not supported by the type
or is not the first property in the deserialized JSON object. Path: $[0].updater.$type
```

A payload with **no** `$type` deserializes into the declared type, which is what a field selection
that omits `$type` produces.

```csharp
var activities = await client.GetIssuesByIdActivitiesAsync("DEMO-1");
// elements are CreatedDeletedActivityItem, CommentActivityItem, ... depending on $type
```

## Writing

Serializing through a base-typed variable writes the runtime type's discriminator first:

```json
{"$type":"CreatedDeletedActivityItem","id":"a-1","timestamp":123}
```

`null` members are dropped by the shared options (`DefaultIgnoreCondition = WhenWritingNull`), and
`$type` is never duplicated.

## Reading without the client

The attributes are the contract, so a caller can deserialize a payload with its own options:

```csharp
var options = new JsonSerializerOptions
{
    TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    AllowOutOfOrderMetadataProperties = true,
};

var activity = JsonSerializer.Deserialize<ActivityItem>(json, options);
```

Both lines matter: the first keeps reflection-based metadata available when the app defaults to
trimming or AOT, and the second lifts the discriminator-order rule. The client's own options already
do both.

## Caveats

* **Unknown `$type` values throw.** `System.Text.Json` raises `JsonException: Read unrecognized type
  discriminator id '...'` when the value names no declared type. The client used to fall back to the
  base class instead. If YouTrack returns a type the spec does not list, extend the generated
  hierarchy — change the document and regenerate, never the generated file.
* **Nested objects** dispatch only where the declaring property's type is one of these classes. A
  property typed `JsonElement?` keeps raw JSON by design.
* **A property typed as a base class** dispatches on its own `$type`; a property typed as a concrete
  subtype does not look at the discriminator at all.

See [Models](Models) for the list of roots and their subtype counts, and the
[test suite](Testing) for the regression tests covering the late-discriminator and
missing-discriminator paths.