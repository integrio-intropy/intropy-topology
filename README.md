# Intropy.Topology

A typed, fluent DSL for declaring integration-system topologies in .NET, and two backends that turn
a declaration into something you can run or deploy.

A system is a class implementing `ISystemDefinition`: it declares components (extractors, loaders,
transactional integrations), the edges between them (topics, ports), the platform services they invoke,
and optional system-wide telemetry export. `Build()` validates the declaration and produces an immutable,
serializable `SystemTopology`. From that one validated model,
the backends generate Dapr components / runtime config, or translate it into a live .NET Aspire
application for local F5.

> This is the **minimal model**: exactly the surface the system tutorial and `intropy sys create`
> use. The full model (aggregators, APIs, named publish ports) is preserved on the
> `full-topology` branch.

## Why?

The shape of an integration system — which components exist, which topics and external systems they
touch — is usually buried across Kubernetes manifests and Dapr YAML, where nothing checks it.
Intropy.Topology moves that declaration into typed code: each `Add*` call returns a block-specific
builder that exposes only the edges legal for that block. *Illegal topology is a compile error, not
a validation diagnostic*; invariants local to one declaration chain throw at the declaration call,
and `Build()` validates what spans components (completeness and cross-component conflicts).

The topology records the edges **between** components — subscriptions, publishes, and ports
out to the outside world. Everything about the workload shape, including activation (a cron
schedule is deployment-owned configuration), lives in the component's own scaffold.

## Packages

| Package | Description |
|---------|-------------|
| [Intropy.Topology](https://www.nuget.org/packages/Intropy.Topology) | Staged builders, refs, discovery, the immutable topology model, and validation |
| Intropy.Topology.Generation | `SystemTopology` → Dapr component YAML + per-component runtime config; the `check`/`graph`/`generate` verbs |
| Intropy.Topology.Aspire | Translates a discovered topology into a live .NET Aspire application (Redis-backed pub/sub, Dapr sidecars) |

## Quick start

Declare the system as an `ISystemDefinition`:

```csharp
public sealed class OrderFlowSystem : ISystemDefinition
{
    public string SystemName => "order-flow";

    public void Define(SystemBuilder builder)
    {
        builder.AddExtractor("order-extractor")
            .From(Ports.OrderExtractorSource)
            .Publishes(Messages.Orders);

        builder.AddLoader("order-loader")
            .Subscribes(Messages.Orders)
            .To(Ports.OrderLoaderDestination);
    }
}
```

Messages and ports are declared as static fields; the backing resources materialize from usage
(there is no `AddTopic`). A message names its logical identity, its channel (pubsub + topic —
the topic defaults to the message name), and its contract type. The Dapr binding component
takes the port's name unchanged (`order-extractor-source`), never declared separately:

```csharp
public static class Messages
{
    public static readonly MessageRef<Order> Orders = MessageRef<Order>.Define("orders");
}

public static class Ports
{
    public static readonly PortRef OrderExtractorSource =
        PortRef.Define("order-extractor-source");
    public static readonly PortRef OrderLoaderDestination =
        PortRef.Define("order-loader-destination");
}
```

A binding port (`PortRef.Define`) runs through Dapr as one binding component named after the
port. The port's name is its whole identity; the deployed binding's `spec.type`, address, and
credentials are environment-owned deployment configuration the topology deliberately does not
repeat. Local runs resolve every binding port to a folder on the host through the development
definition, so the system runs with zero external configuration.

An external port (`PortRef.DefineExternal`) is a database or API the component reaches through a
client of its own, with no Dapr binding. Its local values come from `development.Settings(port)`,
and a component that reads one gets its own Dapr state store for cursors.

## One model, two backends

The SystemHost has a single entry point; the same discovered, validated topology feeds either backend:

```csharp
var assembly = Assembly.GetExecutingAssembly();
return args is ["run", ..] or []
    ? await IntropyAspire.RunAsync(assembly, args)   // → .NET Aspire + DCP (local F5)
    : await IntropyGenerate.RunAsync(assembly, args); // → generate | check | graph
```

```bash
dotnet run --project examples/OrderFlow.SystemHost                     # Aspire dashboard (needs Docker + `dapr init`)
dotnet run --project examples/OrderFlow.SystemHost -- check            # validate the topology
dotnet run --project examples/OrderFlow.SystemHost -- graph            # print the topology.intropy.io/v1 JSON document
# `dotnet run` prints its own build and launch-profile messages before starting the host. For a machine-readable stream (still rebuilds when sources change):
dotnet run -v q --no-launch-profile --project examples/OrderFlow.SystemHost -- graph  # JSON only on stdout
# `--no-build` also works on an already-built tree, but can run stale code when sources changed:
dotnet run --no-build --no-launch-profile --project examples/OrderFlow.SystemHost -- graph
dotnet run --project examples/OrderFlow.SystemHost -- generate ./out   # write Dapr YAML + per-component config
```

The Aspire backend is a one-way **translator**: it discovers the model, generates the system's Dapr
components, and speaks Aspire's language (`AddProject`, `AddContainer`, `WithDaprSidecar`) to build
the resource graph DCP runs — Redis behind pub/sub, one project with a Dapr sidecar per component,
subscribers started before their publishers. Each sidecar loads a staged overlay: the integration's
own `local/dapr-components/` plus the generated system components, where a generated component with
the same `metadata.name` replaces the local one. Aspire never sees the model — the same one-way
relationship Generation has with Dapr YAML, targeting a live object model instead of files. So F5
and `kubectl apply` become two backends of the same generated truth.

A complete, runnable example lives in [`examples/OrderFlow.SystemHost`](examples/OrderFlow.SystemHost/).
It maps each component to a sibling worker project by folder convention (`order-extractor` →
`../order-extractor/`), and its declaration files mirror `intropy sys create` output verbatim.

## Illegal topology does not compile

The block-specific builders expose only each block's legal edges, so these are compile errors — the
method simply does not exist:

```csharp
builder.AddLoader("l").From(p);          // loaders reach the outside world through To
builder.AddExtractor("e").Subscribes(t); // extractors read ports, not topics
```

Per block: extractors read a port (`From`) and publish messages; loaders subscribe to one
channel, may write through a port (a private local destination needs no declared edge), and
may also publish — most often a receipt for another component, occasionally a message they
also subscribe to, self-triggering their own work the same way everything else arrives;
transactional integrations read/write ports. Every message should have both sides: `Build()`
warns when a published message has no subscriber or a subscription has no publisher, while
deployment validation can treat those incomplete channels as errors.

## Requirements

- .NET 10 or later
- For the Aspire `run` backend: Docker and the Dapr CLI (`dapr init`)

## Documentation

Full documentation lives in [`docs/`](docs/index.md):

- [Getting Started](docs/getting-started.md) — declare a complete order-flow topology
- [System Model](docs/concepts/system-model.md) — concepts and relationships, with a diagram
- [Topology Declaration Language](docs/concepts/declaration-language.md) — allowed statements and rules, independent of implementation
- [Model and DSL Reference](docs/concepts/model.md) — C# implementation, runtime mappings, and output model
- [Components](docs/concepts/components.md) — component kinds and block builders
- [Messages](docs/concepts/messages.md) and [Ports](docs/concepts/ports.md) — refs, materialize-from-usage
- [Validation](docs/concepts/validation.md) — the validation rules and Build/TryBuild/Validate
- [Materialization](docs/concepts/materialization.md) — the immutable, deterministic output model

## Build and test

```bash
dotnet build Intropy.Topology.slnx
dotnet test Intropy.Topology.slnx
```

## License

[FSL-1.1-ALv2](LICENSE) © Integrio — Functional Source License, converting to Apache 2.0 two years after each release.
