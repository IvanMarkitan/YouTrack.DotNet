# Vendored OpenAPI JSON Schemas

`SpecSchemaValidator` embeds these files so `validate` and `--validate` check a document against
the schema the OpenAPI Initiative publishes for its version, not against a local approximation.

| File | Source | Dialect |
| --- | --- | --- |
| `openapi-3.0.json` | <https://spec.openapis.org/oas/3.0/schema/2024-10-18> | JSON Schema 2020-12, converted from the published draft-04 schema |
| `openapi-3.1.json` | <https://spec.openapis.org/oas/3.1/schema/2022-10-07> | JSON Schema 2020-12 |
| `openapi-3.2.json` | <https://spec.openapis.org/oas/3.2/schema/2025-09-17> | JSON Schema 2020-12 |

The 3.0 conversion is limited to what the dialect change requires: `$schema`, `id` to `$id`, and the
boolean `exclusiveMinimum` on the Schema Object's `multipleOf` becomes numeric. `definitions` is left
alone because `$ref` pointers still resolve through it and renaming it would also rename the OpenAPI
Schema Object's own `definitions` field.

Refresh the files, or verify that they match the published sources, from the repository root:

```
python tools/vendor_openapi_schemas.py
python tools/vendor_openapi_schemas.py --check
```

The schemas are published with the OpenAPI Specification under the Apache License 2.0; see
<https://github.com/OAI/OpenAPI-Specification>.