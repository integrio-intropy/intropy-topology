# Components

> Every component is declared through a block builder that exposes only its legal edges — illegal topology is a compile error.

## How it works

```mermaid
graph LR
    A["AddExtractor(name)"] --> C["ExtractorBuilder"]
    C -->|"From / Publishes"| C
```

Each `Add*` call on `SystemBuilder` returns the block's builder directly, whose members are exactly that block's legal edges. A method that would be illegal for the block type does not exist on its builder type, so the compiler rejects it before validation ever runs. All component builders also expose `Calls(service)` for platform-service invocations — synchronous request/response calls through the Dapr sidecar. The topology records the edges *between* components and platform services. Everything about the workload shape (hosting model, activation, ports, process lifetime) lives in the component's own scaffold — a cron schedule is deployment-owned configuration the topology deliberately does not repeat.

Underneath, every declaration is a **`Component`** — the shared substance each builder records into, mirroring `Pipeline`'s role in `intropy-framework`. Each block kind is a sealed subclass (`ExtractorComponent`, `LoaderComponent`, `TransactionalIntegrationComponent`, `GatewayComponent`, `JobComponent`), and the builder exposes it via its `Component` property:

```csharp
ExtractorComponent orders = s.AddExtractor("order-extractor")
    .From(Ports.OrderExtractorSource)
    .Publishes(Messages.Orders)
    .Component;                       // optional typed handle — Name, Kind
```

Holding the handle is opt-in; chains that don't need it are unchanged. The component exposes `Name` and `Kind`; the recorded edges stay internal until `Build()` materializes them into the model.

## Component kinds

Each kind exposes only its own legal edges:

| Kind | Subscribes | Publishes | Port | Services | Required |
|------|-----------|-----------|------|----------|----------|
| Extractor | — | messages | `From(port)` | `Calls(service)` | `Publishes` |
| Loader | one channel (one or more messages on it) | messages | `To(port)` | `Calls(service)` | `Subscribes` |
| Transactional integration | — | — | `From` / `To(port)` | `Calls(service)` | `From` and `To` |
| Gateway | — | messages | — (serves `Exposes(endpoint, consumers…)`) | `Calls(service)` | `Exposes` |
| Job | — | — | — | `Calls(service)` | — |

`Subscribes`/`Publishes` are the asynchronous (message) edges; `From`/`To` are the edges out through ports; `Calls` records Dapr service app IDs the component invokes — platform services inside the cluster; a system outside it is a port (see [Port or service?](ports.md#port-or-service)). A gateway's `Exposes` may name the endpoint's known consumers, which appear in the graph and generate nothing. A component may publish several distinct messages — several may share one channel; publishing the same message twice throws `InvalidOperationException` at the declaration. See [Messages](messages.md), [Ports](ports.md), and the [Model and DSL Reference](model.md).

## Declaring components

```csharp
var s = SystemBuilder.Create("order-flow");

s.AddExtractor("order-extractor")
    .From(Ports.OrderExtractorSource)
    .Publishes(Messages.Orders);
```

Component names are DNS-1123 labels, validated at the call site with an `ArgumentException`.

### Qualified names

Kubernetes, Dapr and the catalog see every system's components side by side, so a component's identity must be unique across systems, while inside its own system a short name reads better. `QualifyComponentsWith(prefix)` gives both: components are declared with short names, and the system qualifies each one as `<prefix>-<declared name>`. The system's name is the conventional prefix, and the one the templates render.

```csharp
public void Define(SystemBuilder builder)
{
    builder.QualifyComponentsWith(SystemName);     // "ecom-price-sync"

    builder.AddExtractor("m3-extractor")           // the component ecom-price-sync-m3-extractor
        .From(Ports.M3ExtractorSource)
        .Publishes(Messages.PriceList);
}
```

The qualified name is the component's `Name` in the model, so it is everything deployed or generated: the Dapr app-id, the Kubernetes resource name, the scopes it appears in, its `Subscription` resource, cursor store and internal queue, its runtime config, and `INTROPY__COMPONENT`. The declared name is recorded as `DeclaredName`, and names only what is local to the machine: the component's folder by the run backend's convention (`../m3-extractor/`) and its resource in the Aspire dashboard. The prefix is declared once per system (a second call throws) and applies to every component, whatever the order of the calls; a qualified name longer than a DNS-1123 label (63 characters) fails `Build()`. A system that declares no prefix keeps its declared names as its identities, and its model serializes unchanged.

## Minted identities

The names in the topology — component names, service app-ids, pubsub names, the derived binding names — are facts the topology *mints*: the local run backend materializes them, generated artifacts carry them, and deployment honors them. They are not copies of deployment configuration, so they cannot drift from it; breaking one (renaming a deployed app-id without updating the topology) fails loudly at runtime. Deployment treats these names as owned by the topology, never as values to maintain a second copy of.

One qualification: a `ServiceRef` app-id is unqualified, while Dapr service resolution in a cluster is namespace-scoped. The minted identity holds within the system's own namespace; invoking a service across namespaces would need qualified app-ids, which the model does not express today.

A second minted identity is derived rather than declared: a transactional integration's `InternalQueue` (the system's `<system>-pubsub` pubsub, `internal-<component>` topic) — the queue joining its receive and send pipelines. It is workload shape, not an inter-component edge, so it never enters `SystemTopology.Topics` and the DSL exposes nothing for it. It is minted in the model so every backend materializes the same names (locally: the system's Redis pubsub, with the integration in its scopes); the framework runner derives the same names from the system name and its component name. The topic is unique per integration because brokers keep queues apart by topic, not by Dapr component.

## What the compiler rejects

```csharp
s.AddLoader("l").From(port);              // loaders reach the outside world through To
s.AddExtractor("e").Subscribes(topic);    // extractors read ports, not topics
```

A loader *can* publish (`s.AddLoader("l").Subscribes(a).Publishes(b)` compiles). The common
case is a **receipt**: the loader writes to an external system, gets back an id or
confirmation, and publishes that as a message a different component subscribes to. A rarer
case is a **self-trigger**: the loader publishes a message and also `AlsoHandles` it on the
same channel it subscribes to, so the trigger runs through the same ack/retry-backed pipeline
as everything else, rather than being invoked in-process out of band. See
[Model and DSL Reference](model.md#loader) for both, worked out.

Only what types cannot check — and what no single declaration line can decide — is validated at `Build()`. Invariants local to one declaration chain throw at the call site: a second `Subscribes` on one loader, a repeated `Calls` or `Publishes` channel, a handled message twice or off the subscription's channel. `Build()` validates what spans components: completeness (a required output that was never declared, a missing subscription, a topic with only one side) and cross-component conflicts. A loader needs no `To`: its destination may stay a private local component. See [Validation](validation.md).

## Related

- [Model and DSL Reference](model.md) — the complete DSL grammar and output model
- [Messages](messages.md) — the asynchronous `Subscribes` / `Publishes` edges
- [Ports](ports.md) — the `From` / `To` edges out of the system
- [Validation](validation.md) — what remains for Build-time rules
