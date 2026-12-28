# Messages

> Messages are typed refs declared as static fields; the backing pubsub resource materializes from usage — there is no `AddTopic`.

## How it works

```mermaid
graph LR
    E["order-extractor"] -->|"Publishes"| M["orders on pubsub"]
    M -->|"Subscribes"| L["order-loader"]
```

A `MessageRef<T>` is the asynchronous interface between components. One declaration carries three things:

- **Identity** — the message's logical name (e.g. `orders`)
- **Channel** — the Dapr pubsub component and topic it travels on; the topic name defaults to the message name
- **Contract** — the payload type `T`

Publishing (`Publishes`) or subscribing (`Subscribes`) to a message is what brings its channel — the topic and its pubsub — into the model.

A component may publish several distinct messages, and several of them may share one channel. Publishing the same message twice throws `InvalidOperationException` at the declaration call: it is a redundant edge. The core model warns when a message has only one side — published with no subscriber, or subscribed with no publisher — so partial systems can still run locally; deployment validation can treat those warnings as errors.

## Declaring messages

Messages are declared as static fields — in a scaffolded `Messages.cs` for system-internal messages, or in a shared `Integrio.Contracts.*` package for cross-system messages:

```csharp
public static class Messages
{
    /// <summary>Order messages (pubsub 'pubsub'); the topic name defaults to the message name.</summary>
    public static readonly MessageRef<Order> Orders = MessageRef<Order>.Define("orders");
}
```

The message, pubsub, and topic names are DNS-1123 names, validated at `Define`. A message that names no pubsub travels on the system's own, `<system>-pubsub`, resolved when the topology is built: several systems share an environment's namespace and broker, so each owns a pubsub component, scoped to its components and carrying its own broker credentials. Local runs materialize a pubsub component with exactly the resolved name, and deployment configuration consumes it rather than maintaining its own copy. Use `Define(name, topic: "…")` when the topic name must differ from the message name, or `pubSub:` only to reach a pubsub component the system does not own; the channel defaults to `<system>-pubsub/<name>`.

These names describe the *inter-component* vocabulary. The one channel a component never declares here is a transactional integration's internal queue — minted by the model on the system's pubsub as the topic `internal-<component>`, never declarable via `MessageRef`. The `internal-` prefix keeps queue topics apart from message topics, and the component name keeps each integration's queue apart from the others'.

## The contract type

The type parameter is the message's event contract. It flows into the materialized model as `ContractTypeName` (the type's full name) and pins both halves of the declaration: one message name carrying two different contract types is rejected at `Build()`. A channel may carry several messages, each with its own contract — a consumer handles the ones it needs (see [Subscriptions](subscriptions.md)).

## Registry messages

A message the registry defines is used across systems, and its contract is a schema version in
the registry rather than a type one system owns. The system pins one version, and its contract
type is built from that version. `WithSchemaVersion` records the pin on the declaration:

```csharp
public static class Messages
{
    /// <summary>Order-shipped messages, pinned to version 2 of the registry schema.</summary>
    public static readonly MessageRef<OrderShipped> OrderShipped =
        MessageRef<OrderShipped>.Define("io.example.orders.shipped")
            .WithSchemaVersion("io.example.orders", "order-shipped", "2");
}
```

The parts compose into the schema version's root-relative xRegistry xid,
`/schemagroups/io.example.orders/schemas/order-shipped/versions/2`, which is what the pin
materializes as. The version is one immutable version, never "the latest"; an xRegistry version
identifier need not be numeric. Only the parts' shape is checked, at the call; the topology
never reads the registry. `WithSchemaVersion` returns a new message and leaves the one it is
called on unchanged.

A pin changes three things:

- **The materialized message carries it** as `Schema`, and the graph record as `schema`, so a
  reader of the graph knows which contract a system's components were built against without the
  workspace beside it.
- **The one-sided topic warnings skip it.** The publisher or the subscribers of a registry
  message may belong to another system. A topic that carries only registry messages is not
  reported as unpublished or unsubscribed; a topic that also carries a message without a pin is.
- **A topic the system only subscribes to is external.** When every message on it is a registry
  message and no component publishes to it, the topic belongs to another system. See
  [Topic ownership](#topic-ownership).

The pin is not typed by hand. `intropy sys update` writes it from the system's contracts lock,
which is where a system's pins are decided. See [ADR 0017](../decisions/0017-registry-messages-carry-their-schema-pin.md).

## Materialized messages and topics

At `Build()`, each used message folds into a `MessageResource` with both sides of the edge precomputed, grouped under one `MessageGroupResource` named after the system:

```csharp
public sealed record MessageResource
{
    public required string Name { get; init; }
    public required string ContractTypeName { get; init; }
    public string? Schema { get; init; }            // null unless pinned; omitted when serialized
    public required MessageChannel Channel { get; init; }
    public required IReadOnlyList<string> Publishers { get; init; }
    public required IReadOnlyList<string> Subscribers { get; init; }
}
```

The channel keeps materializing as a `TopicResource` alongside it — deployment consumes topics, and a message's channel is exactly one topic:

```csharp
public sealed record TopicResource
{
    public required string PubSubName { get; init; }
    public required string TopicName { get; init; }
    public IReadOnlyList<string> Messages { get; init; }
    public TopicOwnership Ownership { get; init; }  // omitted when serialized, unless External
    public required IReadOnlyList<string> Publishers { get; init; }
    public required IReadOnlyList<string> Subscribers { get; init; }
}
```

`Publishers` and `Subscribers` feed the generated Dapr pubsub component's `scopes`.

## Topic ownership

A topic is owned by the system that publishes to it. `Build()` derives the ownership; it is never
declared:

| In this system | `Ownership` |
|---|---|
| A component publishes to the topic | `Owned` |
| Only subscribers, every message pinned | `External` |
| Only subscribers, any message without a pin | `Owned`, with the unpublished-topic warning |

The graph record's topic carries `"ownership": "external"` for an external topic and no
`ownership` for an owned one. It does not name the owner: that is a fact of another system. The
owner is responsible for the topic's name and contents; nothing here creates the topic on the
broker. See [ADR 0018](../decisions/0018-topics-have-one-owning-system.md).

## Related

- [Components](components.md) — `Publishes` and `Subscribes` per block kind
- [Materialization](materialization.md) — how usage folds into resources
- [Validation](validation.md) — message completeness warnings, channel, contract and schema conflicts, and name collisions
