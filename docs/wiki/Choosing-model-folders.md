# Choosing model folders

`--model-domains` decides which folder under `Models/` a generated class is written to. The
namespaces never change — every model sits in `<contracts-namespace>` whatever its folder — so this
is a question of how the tree reads, not of what it compiles to.

Two folders come before the policy and need no option: a schema an operation names as its JSON
request body and nowhere as a response goes to `Models/Requests/`, one it names only as a response
to `Models/Responses/`, and a schema used both ways keeps the folder the policy chose, since one
class serves both directions. Only the roots move; a property type usually belongs to both sides.
`Models/Requests/` also holds the `<Operation>Parameters` records an operation with four or more
query and header parameters takes; those are request types the run synthesizes, not schemas, so no
rule names them and the model count leaves them out.

## The default

`prefix` needs nothing from the caller. It takes the leading word of the C# type name, skipping a
leading version word the same way a path is grouped:

| Type name | Folder |
| --- | --- |
| `InvoiceLine` | `Invoice` |
| `PaymentIntent` | `Payment` |
| `V2BillingMeterEvent` | `Billing` |
| `V2rayNodes` | `V2ray` (not a version) |
| `V1` | `V1` (only a version) |

`flat` puts every model in `--fallback-model-domain` (default `Shared`), and a JSON file supplies a
curated layout.

## What the default produces

Measured with this generator on 2026-12-05, direction folders included:

| Document | Models | Folders | Folders holding one model | Largest |
| --- | --- | --- | --- | --- |
| YouTrack 2026.3 | 232 | 92 | 47 | `Issue`, 16 |
| Stripe | 3474 | 106 | 40 | `Error`, 737 |
| YouTrack, hand-grouped | 232 | 20 | 3 | `CustomFields`, 56 |

The third row is the checked-in `specs/YouTrack.model-domains.json`. The first two are what the
default gives for the same documents.

Two things are worth reading off that table. A leading word is a word, not a domain: `Multi`, `Single`,
`All` and `Base` are modifiers that group together only because the names share a prefix, and a
version run such as `V2` groups nothing at all — before the version skip landed, 1186 of Stripe's
models sat in one `V2` folder. And a real product's areas are richer than its type names: the hand
layout puts `Payment` and `Invoice` types beside the settings they belong to instead of splitting
them by the first word.

The default is therefore a starting point, not a verdict. Every run says what it did:

```
models:     232
operations: 281
policy:     87 rule(s) in F:\...\specs\YouTrack.model-domains.json, 9 root model(s) by direction
folders:    20 folder(s), 3 holding one (largest CustomFields, 56)
```

A folder count near the model count, or a `largest` that swallows a third of the document, is the
signal to curate. On the default policy the same document reports 92 folders.

## Where the file lives

A rule file belongs beside the document, not in the generated tree: it is an input a reviewer edits,
it describes the product rather than one export, and `refresh` pairs the next version with it. The
name is the spec stem without its `_<version>` tail, plus `.model-domains.json` —
`YouTrack_2026.3.json` gives `YouTrack.model-domains.json`, and `refresh` writing
`YouTrack_2027.1.json` lands beside the same rules. `--write-model-domains` with no path writes that
file, `--model-domains beside` reads it, and an explicit path still names a file elsewhere.

## Curating a layout

1. Run with the default and capture it: `--write-model-domains --compact-model-domains`
2. Edit the file it wrote beside the document, `specs/YouTrack.model-domains.json` here: rename
   folders, merge a `Multi` and a `Single` into the area they belong to, and add `exact` rules for
   the exceptions.
3. Regenerate with `--model-domains beside`. Keep `--strict-model-domains` in CI so a model the
   file no longer matches fails the run instead of landing in `Shared`.

The rule file is an ordered list, first match wins, each entry naming one of `exact`, `prefix`,
`suffix` or `contains` and the folder it selects:

```json
{
  "rules": [
    { "prefix": "V2Error", "folder": "Errors" },
    { "exact": "InvoiceLine", "folder": "Billing" },
    { "prefix": "Billing", "folder": "Billing" }
  ]
}
```

`--compact-model-domains` writes one `prefix` rule per leading name run a folder holds, and an
`exact` rule for any model a prefix would take from its folder, so the file reproduces the layout it
was captured from. Measured sizes:

| Layout captured | Models | Rules |
| --- | --- | --- |
| YouTrack, `prefix` default | 232 | 93 |
| Stripe, `prefix` default | 3474 | 126 |
| YouTrack, hand-grouped | 232 | 200 |

The last row is the honest limit: a hand-grouped layout is not leading-word shaped, so most of its
rules are `exact` and compact saves only a little. Without `--compact-model-domains`,
`--write-model-domains` writes one `exact` rule per model — 232 and 3474 lines — which is the form
to use when the point is to pin an existing layout exactly. Either way the file lands beside the
document unless a path is given.

## What was rejected

Grouping by anything cleverer than the leading word was measured and dropped: modifier stop-word
lists are language-specific and never complete; a two-word run makes both documents more fragmented
rather than less; the head noun of a compound gives `Field`, `Value` and `Type`; and folding small
folders into `Shared` trades forty-seven one-model folders for one folder of forty-seven models
without adding meaning. Nothing in the generator knows a product's areas, so the file does.

## See also

- [Regenerating](Regenerating.md) — the command, the policy flags and what a run touches.
- [Models](Models.md) — what a model class contains.