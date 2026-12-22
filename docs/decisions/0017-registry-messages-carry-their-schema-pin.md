# 0017 — Registry messages carry their schema pin

## Status

Proposed (2026-12-17). Applies the ownership test of [0010](0010-only-minted-facts.md) to a
fact the topology did not carry before.

## Context

A message used across systems is defined in the registry, and its contract is a schema with
immutable versions. A system pins one version in its contracts project's `contracts.lock.json`;
the shared contract type every component compiles against is built from that version.

Two things followed from the topology knowing nothing about this.

**The graph could not say which contract a system runs.** The graph record names a message's
contract type, a .NET type name. For a registry message that name says nothing a reader outside
the workspace can use: deployment tooling ordering a publisher and its subscribers, and a
catalog showing which version runs where, both need the schema version.

**The one-sided topic warnings were wrong for these messages.** A loader that subscribes to
another system's message has no publisher in its own topology, and never will. The warning that
exists to catch a half-built system fired on a finished one, and deployment validation may
promote it to an error.

0010 says the topology carries only facts it mints, and asks of any other fact whether it is
produced here and consumed by deployment, or owned elsewhere and merely repeated. The pin is
owned by the lock file. Carrying it in the declaration is a repetition, which is what 0010
warns against.

## Decision

- **A message may carry a pin: `MessageRef<T>.WithSchemaVersion(schemaGroup, schema, version)`.**
  The parts compose into the schema version's root-relative xRegistry xid,
  `/schemagroups/<group>/schemas/<schema>/versions/<version>`. A message with a pin is a registry
  message.
- **The pin is written by tooling, never by hand.** `intropy sys update` renders it into the
  SystemHost from the lock file, and reports a declaration whose pin has fallen behind. This is
  what makes the repetition acceptable under 0010: the fact has one home, the lock file, and the
  declaration is a generated projection of it, as the SystemHost already is of the scaffold
  records.
- **The topology checks the shape and nothing else.** It never reads the registry or the lock
  file, so it cannot know whether the version exists. That check belongs to the tooling that
  owns the pin.
- **The pin materializes** as `MessageResource.Schema` and as `schema` on the graph record's
  message. Both are omitted for a message without one.
- **One message, one pin.** A message name declared with two schema versions, or with a pin in
  one declaration and none in another, is an error at `Build()`.
- **A topic carrying only registry messages is exempt from the one-sided warnings.** A topic
  that also carries a message without a pin keeps them: that message's missing side is this
  system's to declare.

## Alternatives considered

- **Read the pin from an attribute on the contract type.** The build that generates the type
  would stamp it, and the topology would read it by reflection, so nothing is repeated. It ties
  the topology to how one language's build marks a type, and the pin stops being visible in the
  declaration a developer reads.
- **Keep the pin out of the topology and let tooling join the graph with the lock file.** The
  graph record then cannot stand alone, and the one-sided warnings still have no way to tell a
  registry message from an unfinished one.

## Consequences

- A hand-edited pin can drift from the lock file. `intropy sys update` detects it; nothing in
  this library does.
- The exemption trusts the declaration. A registry message whose other side is expected in the
  same system and is missing is no longer reported.
- The graph record gains an optional field. Readers that ignore unknown fields are unaffected.
- The channel of a registry message is still the declaring system's own: its pubsub and, by
  default, a topic named after the message. This record does not settle how a subscriber learns
  a topic its publisher's system overrides.
