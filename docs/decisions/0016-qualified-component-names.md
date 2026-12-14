# 0016 — Qualified component names

## Status

Accepted (2026-12-14). Lifts the "known limitation" of [0010](0010-only-minted-facts.md) for
component names; `ServiceRef` app-ids stay unqualified.

## Context

A component's name was its one identity: its folder, its Dapr app-id, its Kubernetes resource
name, and its name in every generated artifact. Systems share a namespace, a broker and a
catalog, and the catalog requires component names to be unique across systems — yet two systems
can both have an `m3-gateway` and an `omnium-loader`. Systems began declaring prefixed names
(`price-m3-extractor`), and the prefix then had to appear in the folder too, because the run
backend finds a component's project by its name: a system whose folders kept the short names
stopped starting locally. Long names in every declaration and folder are what made them hard to
read in the first place.

## Decision

A system may declare a prefix, `QualifyComponentsWith(prefix)`. Components are declared with short
names; the materializer mints each one's identity as `<prefix>-<declared name>`, recorded as
`ComponentModel.Name`, with the declared name beside it as `DeclaredName`.

- The qualified name is the identity, so it is the model's `Name`, not an extra field next to it:
  every reference to a component in the model, every generated resource, and every consumer of the
  model (deployment, the catalog) gets the unique name without translating. A new consumer cannot
  forget to qualify.
- The declared name names only what is local to a machine: the folder the run backend resolves the
  project from, and the Aspire resource (and so the dashboard and the toolkit's sidecar
  executable). Nothing deployed carries it.
- Qualifying is opt-in and the prefix is explicit. The system's name is the convention — the
  system's pubsub is already `<system>-pubsub` for the same reason — and the templates render
  `QualifyComponentsWith(SystemName)`, so new systems get it without anyone choosing a prefix.
  Keeping it a declaration rather than a default makes it visible in `Define()`, keeps systems
  that do not declare it unchanged, and lets a system already deployed under another prefix keep
  its names.

## Consequences

- Upgrading changes nothing for a system that declares no prefix: `DeclaredName` is omitted when it
  equals `Name`, so its model and artifacts are unchanged.
- Declaring a prefix on a deployed system renames every app-id, scope, subscription, cursor store,
  internal queue topic and runtime config, unless the prefix reproduces the names it already
  deploys; a component reading an external port then starts from an empty cursor store.
- A qualified name longer than a DNS-1123 label fails `Build()`; the declared name and the prefix
  are each validated where they are declared.
- `Rerun` accepts either name; the development manifest records the qualified one.
