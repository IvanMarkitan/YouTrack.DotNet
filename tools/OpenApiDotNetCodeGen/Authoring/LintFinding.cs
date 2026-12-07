using System.Diagnostics;

namespace OpenApiDotNetCodeGen;

/// <summary>How a finding counts against a run.</summary>
public enum LintSeverity
{
    Error,
    Warning,
    Fixed,
}

/// <summary>
/// One lint rule firing at one place, as data rather than as a sentence: each rule is a sealed case
/// carrying what it found, and <see cref="Match"/> — the one read of the hierarchy — decides the
/// severity and the text the run prints. The case is the rule's identity, so a diagnostic id is keyed
/// off the case type instead of off rendered text.
/// </summary>
public abstract record LintFinding
{
    private LintFinding() { }

    /// <summary>
    /// The severity and the printed text of a finding, decided in one place: every case is read here,
    /// so a call site names what it found and never a severity or a sentence.
    /// </summary>
    public (LintSeverity Severity, string Message) Match() => this switch
    {
        VersionMissing => (
            LintSeverity.Error,
            "missing 'openapi' version; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"),
        SwaggerVersion { Version: var version } => (
            LintSeverity.Error,
            $"Swagger {version} documents are not supported; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"),
        VersionUnsupported { Version: var version } => (
            LintSeverity.Error,
            $"unsupported OpenAPI version '{version}'; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"),
        SchemaDialectNotAString => (
            LintSeverity.Error,
            "jsonSchemaDialect is not a string"),
        SchemaDialectNotImplemented { Dialect: var dialect } => (
            LintSeverity.Warning,
            $"jsonSchemaDialect '{dialect}' is not a dialect the generator implements; schemas are read with the JSON Schema 2020-12 vocabulary"),
        InfoBlockMissing => (
            LintSeverity.Warning,
            "no info block; refresh cannot name the spec file"),
        InfoTitleMissing => (
            LintSeverity.Warning,
            "info.title is missing"),
        InfoVersionMissing => (
            LintSeverity.Warning,
            "info.version is missing"),
        SchemasMissing => (
            LintSeverity.Warning,
            "no components.schemas; no component models to generate"),
        ComponentsNotAnObject => (
            LintSeverity.Error,
            "components is not an object"),
        SchemasNotAnObject => (
            LintSeverity.Error,
            "components.schemas is not an object"),
        ComponentSchemaNotAnObject { Name: var name } => (
            LintSeverity.Error,
            $"#/components/schemas/{name}: schema is not an object"),
        SchemaNamesCollide { TypeName: var type, Owners: var owners } => (
            LintSeverity.Error,
            $"schemas {string.Join(", ", owners)} all map to the C# type '{type}'"),
        BooleanSchemaInOpenApi30 { Where: var where } => (
            LintSeverity.Error,
            $"{where}: boolean schemas are not supported by OpenAPI 3.0"),
        FalseSchemaAcceptsNoValue { Where: var where } => (
            LintSeverity.Warning,
            $"{where}: a false schema accepts no value, which no generated type can express"),
        NullableNotBoolean { Where: var where } => (
            LintSeverity.Error,
            $"{where}/nullable is not a boolean"),
        SchemaKeywordNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}/schema is not a schema object"),
        TypeNotAName { Where: var where } => (
            LintSeverity.Error,
            $"{where}/type is not a string or an array of strings"),
        ItemsNotASchema { Where: var where } => (
            LintSeverity.Error,
            $"{where}/items is not a schema object"),
        DiscriminatorNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}/discriminator is not an object"),
        PropertiesNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}/properties is not an object"),
        RequiredNotNames { Where: var where } => (
            LintSeverity.Error,
            $"{where}/required is not an array of strings"),
        ReadOnlyNotBoolean { Where: var where } => (
            LintSeverity.Error,
            $"{where}/readOnly is not a boolean"),
        WriteOnlyNotBoolean { Where: var where } => (
            LintSeverity.Error,
            $"{where}/writeOnly is not a boolean"),
        EnumNotAnArray { Where: var where } => (
            LintSeverity.Error,
            $"{where}/enum is not an array"),
        SchemaMemberNotAnObject { Where: var where, Key: var key, Name: var name } => (
            LintSeverity.Error,
            $"{where}/{key}/{name} is not a schema object"),
        SchemaListItemNotAnObject { Where: var where, Index: var index } => (
            LintSeverity.Error,
            $"{where}[{index}] is not a schema object"),
        SchemaPartNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where} is not a schema object"),
        PathsMissing => (
            LintSeverity.Warning,
            "no paths block; no operations to generate"),
        PathsNotAnObject => (
            LintSeverity.Error,
            "paths is not an object"),
        PathTemplateNotRooted { Path: var path } => (
            LintSeverity.Error,
            $"{path}: a path template must begin with '/'"),
        PathItemNotAnObject { Path: var path } => (
            LintSeverity.Error,
            $"{path}: path item is not an object"),
        ServersNotAnArray { Where: var where } => (
            LintSeverity.Error,
            $"{where}: servers is not an array"),
        PathItemFieldUnknown { Path: var path, Field: var field } => (
            LintSeverity.Warning,
            $"{path}: '{field}' is not a path item field; a method without a fixed field belongs inside additionalOperations"),
        AdditionalOperationsNotAnObject { Path: var path } => (
            LintSeverity.Error,
            $"{path}: additionalOperations is not an object"),
        AdditionalOperationRepeatsMethod { Path: var path, Method: var method } => (
            LintSeverity.Error,
            $"{path}: additionalOperations must not also define '{method}' through a fixed field"),
        AdditionalOperationNotAToken { Path: var path, Method: var method } => (
            LintSeverity.Error,
            $"{path}: additionalOperations key '{method}' is not an HTTP method token"),
        PathItemRefLoops { Path: var path, Reference: var reference } => (
            LintSeverity.Error,
            $"{path}: path item $ref chain loops at '{reference}'"),
        PathItemRefNotAnObject { Path: var path, Reference: var reference } => (
            LintSeverity.Error,
            $"{path}: path item $ref '{reference}' does not name an object"),
        OperationNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: operation is not an object"),
        CallbacksNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: callbacks is not an object"),
        CallbackNotAnObject { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: callback '{name}' is not an object"),
        CallbackDeliveryNotAnObject { Where: var where, Expression: var expression } => (
            LintSeverity.Error,
            $"{where}: callback delivery '{expression}' is not a path item"),
        ParametersNotAnArray { Where: var where } => (
            LintSeverity.Error,
            $"{where}: parameters is not an array"),
        ComponentResponsesNotAnObject => (
            LintSeverity.Error,
            "components.responses is not an object"),
        ComponentResponseNotAnObject { Name: var name } => (
            LintSeverity.Error,
            $"#/components/responses/{name}: response is not an object"),
        ComponentRequestBodiesNotAnObject => (
            LintSeverity.Error,
            "components.requestBodies is not an object"),
        ComponentRequestBodyNotAnObject { Name: var name } => (
            LintSeverity.Error,
            $"#/components/requestBodies/{name}: requestBody is not an object"),
        ComponentLinksNotAnObject => (
            LintSeverity.Error,
            "components.links is not an object"),
        ComponentLinkNotAnObject { Name: var name } => (
            LintSeverity.Error,
            $"#/components/links/{name}: link is not an object"),
        ResponsesNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: responses is not an object"),
        ResponseNotAnObject { Where: var where, Status: var status } => (
            LintSeverity.Error,
            $"{where}: response '{status}' is not an object"),
        RequestBodyNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: requestBody is not an object"),
        ContentMissing { Where: var where } => (
            LintSeverity.Error,
            $"{where}: content is missing"),
        StructuredBodyNotWritten { Where: var where, MediaType: var mediaType } => (
            LintSeverity.Error,
            $"{where}: request body media type '{mediaType}' is not a syntax the generator writes, so its structured schema is refused; declare application/json, a +json suffix, a form, multipart or text"),
        SequenceBodyNotWritten { Where: var where, MediaType: var mediaType } => (
            LintSeverity.Error,
            $"{where}: request body media type '{mediaType}' declares a sequence by its entries, which the generator only writes as JSON; declare application/json, a +json suffix or a wildcard"),
        ItemSchemaNotASchema { Where: var where } => (
            LintSeverity.Error,
            $"{where}: itemSchema is not a schema object"),
        MultipartMediaTypeSubstituted { Where: var where, MediaType: var mediaType } => (
            LintSeverity.Warning,
            $"{where}: '{mediaType}' is sent as multipart/form-data"),
        MultipartSchemaMissing { Where: var where } => (
            LintSeverity.Warning,
            $"{where}: multipart body has no schema; one file part named 'files[0]' is sent"),
        MultipartSchemaNamesNoParts { Where: var where } => (
            LintSeverity.Warning,
            $"{where}: multipart body schema names no parts; one file part named 'files[0]' is sent"),
        MultipartNoParts { Where: var where } => (
            LintSeverity.Warning,
            $"{where}: multipart body declares no parts; the form is sent empty"),
        MultipartEntryCannotBeSplit { Where: var where, Part: var part } => (
            LintSeverity.Warning,
            $"{where}: multipart part '{part}' is an array of items that cannot be sent one part per entry - a file or an entry typed as raw JSON; one JSON part is sent instead"),
        MultipartStyleNotRead { Where: var where, Part: var part, Style: var style } => (
            LintSeverity.Warning,
            $"{where}: multipart part '{part}' encoding style '{style}' is not read"),
        MultipartHeaderNotValued { Where: var where, Part: var part, Header: var header } => (
            LintSeverity.Warning,
            $"{where}: multipart part '{part}' encoding header '{header}' writes no value; it is not sent"),
        MultipartAllowReservedNotRead { Where: var where, Part: var part } => (
            LintSeverity.Warning,
            $"{where}: multipart part '{part}' encoding allowReserved is not read"),
        MultipartContentTypeNotAMediaType { Where: var where, Part: var part, ContentType: var contentType } => (
            LintSeverity.Warning,
            $"{where}: multipart part '{part}' encoding contentType '{contentType}' is not a media type and is not applied"),
        ResponseDescriptionMissing { Where: var where } => (
            LintSeverity.Error,
            $"{where}: description is missing"),
        ResponseHeadersNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: headers is not an object"),
        ResponseHeadersNotGenerated { Where: var where } => (
            LintSeverity.Warning,
            $"{where}: response headers are not generated"),
        ResponseLinksNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: links is not an object"),
        ResponseLinkNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: link is not an object"),
        ResponseLinkNamesNoOperation { Where: var where } => (
            LintSeverity.Error,
            $"{where}: link names no operationId or operationRef"),
        LinkParametersNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: parameters is not an object"),
        RefNamesOtherKind { Where: var where, Reference: var reference, Folder: var folder, Kind: var kind } => (
            LintSeverity.Error,
            $"{where}: $ref '{reference}' names {ComponentNoun(folder)}, not {ComponentNoun(kind)}"),
        RefChainLoops { Where: var where, Reference: var reference } => (
            LintSeverity.Error,
            $"{where}: $ref chain loops at '{reference}'"),
        RefChainTooLong { Where: var where } => (
            LintSeverity.Error,
            $"{where}: $ref chain does not close within eight hops"),
        RefTargetNotAnObject { Where: var where, Reference: var reference } => (
            LintSeverity.Error,
            $"{where}: $ref '{reference}' does not name an object"),
        ContentNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: content is not an object"),
        MediaTypeNotAnObject { Where: var where, MediaType: var mediaType } => (
            LintSeverity.Error,
            $"{where}: media type '{mediaType}' is not an object"),
        ParameterNotAnObject { Where: var where } => (
            LintSeverity.Error,
            $"{where}: parameter is not an object"),
        SwaggerParameterIgnored { Where: var where, Location: var location, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: Swagger 2.0 '{location}' parameter '{name}' is ignored"),
        ParameterLocationMissing { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' has no 'in'"),
        ParameterLocationUnsupported { Where: var where, Name: var name, Location: var location } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' has unsupported location '{location}'"),
        HeaderParameterSetByTransport { Where: var where, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: header parameter '{name}' is ignored; the transport sets it"),
        ParameterContentAndSchema { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' has both 'content' and 'schema'"),
        ParameterAllowReservedNotBoolean { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' allowReserved is not a boolean"),
        ParameterAllowEmptyValueNotBoolean { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' allowEmptyValue is not a boolean"),
        QueryStringParameterNeedsContent { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: querystring parameter '{name}' requires 'content'"),
        PathParameterNotRequired { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: path parameter '{name}' must be required"),
        PathParameterAllowsNull { Where: var where, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: path parameter '{name}' allows null; a route segment must carry a value"),
        DeepObjectNotSerialized { Where: var where, Name: var name, Location: var location } => (
            LintSeverity.Warning,
            $"{where}: deepObject parameter '{name}' is not serialized on a {location} parameter"),
        AllowReservedIgnored { Where: var where, Location: var location, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: allowReserved on {location} parameter '{name}' is ignored; only a query parameter keeps reserved characters"),
        AllowEmptyValueIgnored { Where: var where, Location: var location, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: allowEmptyValue on {location} parameter '{name}' is ignored; only a query parameter sends an empty value"),
        ParameterContentNotAnObject { Where: var where, Name: var name } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' content is not an object"),
        ParameterWithoutSchemaOrContent { Where: var where, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: parameter '{name}' has neither 'schema' nor 'content'"),
        ParameterMediaTypeNotAnObject { Where: var where, Name: var name, MediaType: var mediaType } => (
            LintSeverity.Error,
            $"{where}: parameter '{name}' media type '{mediaType}' is not an object"),
        ParameterContentWithoutSchema { Where: var where, Name: var name } => (
            LintSeverity.Warning,
            $"{where}: parameter '{name}' has 'content' but no schema to read"),
        PathParameterMatchesNoPlaceholder { Where: var where, Name: var name, NearByName: var near } => (
            LintSeverity.Warning,
            $"{where}: path parameter '{name}' matches no placeholder segment in the path{(near is null ? string.Empty : $"; '{near}' differs only in case")}"),
        QueryAndQueryStringCombined { Where: var where } => (
            LintSeverity.Error,
            $"{where}: query and querystring parameters cannot be combined"),
        QueryStringRepeated { Where: var where } => (
            LintSeverity.Error,
            $"{where}: at most one querystring parameter is allowed"),
        DuplicateParameter { Where: var where, Location: var location, Name: var name } => (
            LintSeverity.Error,
            $"{where}: duplicate {location} parameter '{name}'"),
        RefNotAString { Where: var where } => (
            LintSeverity.Error,
            $"{where}: $ref is not a string"),
        ExternalRefNotResolved { Where: var where, Reference: var reference } => (
            LintSeverity.Warning,
            $"{where}: external $ref '{reference}' is not resolved"),
        RefDoesNotResolve { Where: var where, Reference: var reference } => (
            LintSeverity.Error,
            $"{where}: $ref '{reference}' does not resolve"),
        UnionHasNoModel { Where: var where, Kind: var kind, Shape: var shape, ShapeInSingle: var inSingle, Places: var places } => (
            LintSeverity.Warning,
            places == 1
                ? $"{where}: {kind}{(inSingle ? $" [{shape}]" : string.Empty)} has no discriminated base, so the value is raw JSON"
                : $"{where}: {kind} [{shape}] has no discriminated base, so the value is raw JSON at {places} positions"),
        ServerBaseUrlMissing { Fallback: var fallback } => (
            LintSeverity.Warning,
            fallback is null
                ? "no absolute servers[0].url; the client is generated without a default base URL"
                : $"no absolute servers[0].url; the base URL falls back to {fallback}"),
        DocumentServersNotAnArray => (
            LintSeverity.Error,
            "servers is not an array"),
        ServerEntryNotAnObject => (
            LintSeverity.Error,
            "servers[0] is not an object"),
        ServerVariableDefaultMissing { Name: var name } => (
            LintSeverity.Error,
            $"servers[0].variables.{name}.default is missing"),
        ServerVariableDefaultNotAString { Name: var name } => (
            LintSeverity.Error,
            $"servers[0].variables.{name}.default is not a string"),
        ServerUrlStillTemplated => (
            LintSeverity.Error,
            "servers[0].url still carries a template variable after substitution"),
        ServerUrlTailDropped { Tail: var tail } => (
            LintSeverity.Warning,
            $"servers[0].url carries {tail}; the base URL keeps the host and path only"),
        ServerUrlNotHttp { Fallback: var fallback } => (
            LintSeverity.Warning,
            fallback is null
                ? "servers[0].url is not an http or https URL; the client is generated without a default base URL"
                : $"servers[0].url is not an http or https URL; the base URL falls back to {fallback}"),
        ServerUrlRelative { Fallback: var fallback } => (
            LintSeverity.Warning,
            fallback is null
                ? "servers[0].url is relative; it is resolved against an absolute $self, otherwise the client is generated without a default base URL"
                : $"servers[0].url is relative; it is resolved against an absolute $self, otherwise the base URL falls back to {fallback}"),
        WebhooksNotAnObject => (
            LintSeverity.Error,
            "webhooks is not an object"),
        WebhookNotAnObject { Name: var name } => (
            LintSeverity.Error,
            $"webhooks: webhook '{name}' is not an object"),
        NullableRewritten { Where: var where, Type: var type } => (
            LintSeverity.Fixed,
            $"{where}: nullable rewritten as type [{type}, null]"),
        _ => throw new UnreachableException($"No Match arm for {GetType().Name}."),
    };

    /// <summary>The severity a run counts a finding by.</summary>
    public LintSeverity Severity => Match().Severity;

    /// <summary>The text a run prints after the severity label.</summary>
    public string Message => Match().Message;

    public sealed record VersionMissing : LintFinding;

    public sealed record SwaggerVersion(string Version) : LintFinding;

    public sealed record VersionUnsupported(string Version) : LintFinding;

    public sealed record SchemaDialectNotAString : LintFinding;

    public sealed record SchemaDialectNotImplemented(string Dialect) : LintFinding;

    public sealed record InfoBlockMissing : LintFinding;

    public sealed record InfoTitleMissing : LintFinding;

    public sealed record InfoVersionMissing : LintFinding;

    public sealed record SchemasMissing : LintFinding;

    public sealed record ComponentsNotAnObject : LintFinding;

    public sealed record SchemasNotAnObject : LintFinding;

    public sealed record ComponentSchemaNotAnObject(string Name) : LintFinding;

    public sealed record SchemaNamesCollide(string TypeName, IReadOnlyList<string> Owners) : LintFinding;

    public sealed record BooleanSchemaInOpenApi30(string Where) : LintFinding;

    public sealed record FalseSchemaAcceptsNoValue(string Where) : LintFinding;

    public sealed record NullableNotBoolean(string Where) : LintFinding;

    public sealed record SchemaKeywordNotAnObject(string Where) : LintFinding;

    public sealed record TypeNotAName(string Where) : LintFinding;

    public sealed record ItemsNotASchema(string Where) : LintFinding;

    public sealed record DiscriminatorNotAnObject(string Where) : LintFinding;

    public sealed record PropertiesNotAnObject(string Where) : LintFinding;

    public sealed record RequiredNotNames(string Where) : LintFinding;

    public sealed record ReadOnlyNotBoolean(string Where) : LintFinding;

    public sealed record WriteOnlyNotBoolean(string Where) : LintFinding;

    public sealed record EnumNotAnArray(string Where) : LintFinding;

    public sealed record SchemaMemberNotAnObject(string Where, string Key, string Name) : LintFinding;

    public sealed record SchemaListItemNotAnObject(string Where, int Index) : LintFinding;

    public sealed record SchemaPartNotAnObject(string Where) : LintFinding;

    public sealed record PathsMissing : LintFinding;

    public sealed record PathsNotAnObject : LintFinding;

    public sealed record PathTemplateNotRooted(string Path) : LintFinding;

    public sealed record PathItemNotAnObject(string Path) : LintFinding;

    public sealed record ServersNotAnArray(string Where) : LintFinding;

    public sealed record PathItemFieldUnknown(string Path, string Field) : LintFinding;

    public sealed record AdditionalOperationsNotAnObject(string Path) : LintFinding;

    public sealed record AdditionalOperationRepeatsMethod(string Path, string Method) : LintFinding;

    public sealed record AdditionalOperationNotAToken(string Path, string Method) : LintFinding;

    public sealed record PathItemRefLoops(string Path, string Reference) : LintFinding;

    public sealed record PathItemRefNotAnObject(string Path, string Reference) : LintFinding;

    public sealed record OperationNotAnObject(string Where) : LintFinding;

    public sealed record CallbacksNotAnObject(string Where) : LintFinding;

    public sealed record CallbackNotAnObject(string Where, string Name) : LintFinding;

    public sealed record CallbackDeliveryNotAnObject(string Where, string Expression) : LintFinding;

    public sealed record ParametersNotAnArray(string Where) : LintFinding;

    public sealed record ComponentResponsesNotAnObject : LintFinding;

    public sealed record ComponentResponseNotAnObject(string Name) : LintFinding;

    public sealed record ComponentRequestBodiesNotAnObject : LintFinding;

    public sealed record ComponentRequestBodyNotAnObject(string Name) : LintFinding;

    public sealed record ComponentLinksNotAnObject : LintFinding;

    public sealed record ComponentLinkNotAnObject(string Name) : LintFinding;

    public sealed record ResponsesNotAnObject(string Where) : LintFinding;

    public sealed record ResponseNotAnObject(string Where, string Status) : LintFinding;

    public sealed record RequestBodyNotAnObject(string Where) : LintFinding;

    public sealed record ContentMissing(string Where) : LintFinding;

    public sealed record StructuredBodyNotWritten(string Where, string MediaType) : LintFinding;

    public sealed record SequenceBodyNotWritten(string Where, string MediaType) : LintFinding;

    public sealed record ItemSchemaNotASchema(string Where) : LintFinding;

    public sealed record MultipartMediaTypeSubstituted(string Where, string MediaType) : LintFinding;

    public sealed record MultipartSchemaMissing(string Where) : LintFinding;

    public sealed record MultipartSchemaNamesNoParts(string Where) : LintFinding;

    public sealed record MultipartNoParts(string Where) : LintFinding;

    public sealed record MultipartEntryCannotBeSplit(string Where, string Part) : LintFinding;

    public sealed record MultipartStyleNotRead(string Where, string Part, string Style) : LintFinding;

    public sealed record MultipartHeaderNotValued(string Where, string Part, string Header) : LintFinding;

    public sealed record MultipartAllowReservedNotRead(string Where, string Part) : LintFinding;

    public sealed record MultipartContentTypeNotAMediaType(string Where, string Part, string ContentType) : LintFinding;

    public sealed record ResponseDescriptionMissing(string Where) : LintFinding;

    public sealed record ResponseHeadersNotAnObject(string Where) : LintFinding;

    public sealed record ResponseHeadersNotGenerated(string Where) : LintFinding;

    public sealed record ResponseLinksNotAnObject(string Where) : LintFinding;

    public sealed record ResponseLinkNotAnObject(string Where) : LintFinding;

    public sealed record ResponseLinkNamesNoOperation(string Where) : LintFinding;

    public sealed record LinkParametersNotAnObject(string Where) : LintFinding;

    public sealed record RefNamesOtherKind(string Where, string Reference, string Folder, string Kind) : LintFinding;

    public sealed record RefChainLoops(string Where, string Reference) : LintFinding;

    public sealed record RefChainTooLong(string Where) : LintFinding;

    public sealed record RefTargetNotAnObject(string Where, string Reference) : LintFinding;

    public sealed record ContentNotAnObject(string Where) : LintFinding;

    public sealed record MediaTypeNotAnObject(string Where, string MediaType) : LintFinding;

    public sealed record ParameterNotAnObject(string Where) : LintFinding;

    public sealed record SwaggerParameterIgnored(string Where, string Location, string Name) : LintFinding;

    public sealed record ParameterLocationMissing(string Where, string Name) : LintFinding;

    public sealed record ParameterLocationUnsupported(string Where, string Name, string Location) : LintFinding;

    public sealed record HeaderParameterSetByTransport(string Where, string Name) : LintFinding;

    public sealed record ParameterContentAndSchema(string Where, string Name) : LintFinding;

    public sealed record ParameterAllowReservedNotBoolean(string Where, string Name) : LintFinding;

    public sealed record ParameterAllowEmptyValueNotBoolean(string Where, string Name) : LintFinding;

    public sealed record QueryStringParameterNeedsContent(string Where, string Name) : LintFinding;

    public sealed record PathParameterNotRequired(string Where, string Name) : LintFinding;

    public sealed record PathParameterAllowsNull(string Where, string Name) : LintFinding;

    public sealed record DeepObjectNotSerialized(string Where, string Name, string Location) : LintFinding;

    public sealed record AllowReservedIgnored(string Where, string Location, string Name) : LintFinding;

    public sealed record AllowEmptyValueIgnored(string Where, string Location, string Name) : LintFinding;

    public sealed record ParameterContentNotAnObject(string Where, string Name) : LintFinding;

    public sealed record ParameterWithoutSchemaOrContent(string Where, string Name) : LintFinding;

    public sealed record ParameterMediaTypeNotAnObject(string Where, string Name, string MediaType) : LintFinding;

    public sealed record ParameterContentWithoutSchema(string Where, string Name) : LintFinding;

    public sealed record PathParameterMatchesNoPlaceholder(string Where, string Name, string? NearByName) : LintFinding;

    public sealed record QueryAndQueryStringCombined(string Where) : LintFinding;

    public sealed record QueryStringRepeated(string Where) : LintFinding;

    public sealed record DuplicateParameter(string Where, string Location, string Name) : LintFinding;

    public sealed record RefNotAString(string Where) : LintFinding;

    public sealed record ExternalRefNotResolved(string Where, string Reference) : LintFinding;

    public sealed record RefDoesNotResolve(string Where, string Reference) : LintFinding;

    /// <summary>
    /// A union position whose members share no discriminated base, so no model describes it and the
    /// value crosses the wire as the JSON the document wrote.
    /// </summary>
    public sealed record UnionHasNoModel(string Where, string Kind, string Shape, bool ShapeInSingle, int Places) : LintFinding;

    public sealed record ServerBaseUrlMissing(string? Fallback) : LintFinding;

    public sealed record DocumentServersNotAnArray : LintFinding;

    public sealed record ServerEntryNotAnObject : LintFinding;

    public sealed record ServerVariableDefaultMissing(string Name) : LintFinding;

    public sealed record ServerVariableDefaultNotAString(string Name) : LintFinding;

    public sealed record ServerUrlStillTemplated : LintFinding;

    public sealed record ServerUrlTailDropped(string Tail) : LintFinding;

    public sealed record ServerUrlNotHttp(string? Fallback) : LintFinding;

    public sealed record ServerUrlRelative(string? Fallback) : LintFinding;

    public sealed record WebhooksNotAnObject : LintFinding;

    public sealed record WebhookNotAnObject(string Name) : LintFinding;

    public sealed record NullableRewritten(string Where, string Type) : LintFinding;

    /// <summary>Names a <c>components</c> folder the way a message reads it: <c>a schema</c>.</summary>
    private static string ComponentNoun(string folder) => folder switch
    {
        "schemas" => "a schema",
        "responses" => "a response",
        "requestBodies" => "a request body",
        "parameters" => "a parameter",
        "examples" => "an example",
        "headers" => "a header",
        "securitySchemes" => "a security scheme",
        "links" => "a link",
        "callbacks" => "a callback",
        "pathItems" => "a path item",
        _ => "a component of another kind",
    };
}