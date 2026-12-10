# Ports

> A port is the named port an edge block reaches the outside world through. A binding port (the default) materializes as exactly one Dapr binding component named after the port; an [external port](#external-ports) is reached through the component's own client and has no binding.

## How it works

```mermaid
graph LR
    subgraph system["order-flow"]
        E["order-extractor"]
        L["order-loader"]
    end
    C1["order-extractor-source"] -->|"From"| E
    L -->|"To"| C2["order-loader-destination"]
```

Every edge block reaches the outside world through a port. A binding port runs through Dapr: it becomes exactly one Dapr binding component carrying the port's name, never declared separately.

The name is the port's **whole identity**. The binding's deployed `spec.type` — sftp, blob, http — together with its address and credentials, is environment-owned deployment configuration. The topology deliberately does not repeat it: a fact deployment owns and can edit would drift from a second copy declared here, and a drifting topology is an untrusted one. Locally, F5 runs substitute their own resolution through the development definition — every binding port resolves to a localstorage folder or to a mocked HTTP API (see [Mocking a port](#mocking-a-port)) — so the system runs with zero external configuration.

## Declaring ports

Ports are declared as static fields in a scaffolded `Ports.cs`. They are system-owned and never shared across systems:

```csharp
public static class Ports
{
    public static readonly PortRef OrderExtractorSource =
        PortRef.Define("order-extractor-source");

    public static readonly PortRef OrderLoaderDestination =
        PortRef.Define("order-loader-destination");
}
```

Direction is not part of a port's identity — it follows from usage: `From(port)` reads, `To(port)` writes. Because the name is the identity, two declarations with the same name are the same port by construction; there is nothing left to conflict.

## Port or service?

Both an external HTTP API and a platform service answer requests, so it is tempting to declare the API with `ServiceRef` and `Calls` to get a local mock. Don't: the two edges mean different things.

- **`Calls(service)`** is for a platform service *inside* the cluster, reached by Dapr service invocation on its app ID (the idempotency service, the business-incident service).
- **`From(port)` / `To(port)`** is for a system *outside* — an ERP, a partner API, an SFTP drop. Its address and transport are environment-owned and come from deployment.

Declaring an outside API as a service makes the graph lie (it shows a platform dependency that does not exist) and gives deployment the wrong shape (an app ID to resolve instead of a binding to configure). A port gets the same local mocking a service does.

## Mocking a port

A binding port whose deployed binding reaches an HTTP API can be mocked locally from an OpenAPI contract, exactly like a service:

```csharp
builder.AddLoader("invoice-loader")
    .Subscribes(Messages.Invoices)
    .To(Ports.InvoiceApi);

// In the development definition:
development.Mock(Ports.InvoiceApi).FromOpenApi("mocks/invoice-api.openapi.yaml");
```

The local binding becomes `bindings.http` under the port's own name with Microcks as its `url`, so component code invokes the binding (`post` with a `path`) unchanged; deployed, the binding's type and address come from deployment as for any port. The component waits for the contract to be imported before it starts. `Mock(port)` works on `From` ports too, and a port resolves to a folder or a mock, never both. See the [development reference](model.md) for the contract rules.

## External ports

Some systems are not reached through a binding: a database the component queries or writes, an HTTP API it pages through. Declare such a port with `PortRef.DefineExternal`. The component reaches it through a client or adapter of its own, configured from the port's section, `Ports:<port>`:

```csharp
public static class Ports
{
    public static readonly PortRef CampaignDb = PortRef.DefineExternal("campaign-db");
    public static readonly PortRef CrmDb = PortRef.DefineExternal("crm-db");
}

builder.AddExtractor("campaign-extractor")
    .From(Ports.CampaignDb)          // reads, keeping a cursor between runs
    .Publishes(Messages.Campaigns);

builder.AddLoader("campaign-loader")
    .Subscribes(Messages.Campaigns)
    .To(Ports.CrmDb);                // writes; no cursor
```

- **No binding.** Generation renders no Dapr binding for an external port, and the component config marks the port `"Kind": "External"` instead of naming a Dapr component.
- **A cursor store for readers.** A component that reads an external port (`From`) gets a Dapr state store of its own, `<component>-cursors`, recorded as the component's `CursorStore` and passed to it as `Ports__<port>__CursorStore`. A component that only writes to one gets none.
- **Read, written, or both.** Direction still follows from usage; one external system can be read by one component and written by another.
- **One kind per port.** Declaring the same name with both `PortRef.Define` and `PortRef.DefineExternal` is a validation error.

Locally, an external port has no folder or mock. Its values (a connection string, a base URL) come from the development definition and reach every component that reads or writes it as `Ports__<port>__<key>`; they are never written into generated artifacts:

```csharp
development.Settings(Ports.CampaignDb)
    .Set("ConnectionString", "Server=localhost,1433;Database=Campaigns;...");
```

`CursorStore` is reserved: the host sets it for readers.

## Materialized ports

Each used port folds into a `PortResource` carrying the Dapr component name, its kind, the union of used directions, and the components using it. `Kind` is omitted from the serialized model for a binding port, so systems without external ports serialize unchanged:

```csharp
public sealed record PortResource
{
    public required string Name { get; init; }
    public string DaprComponentName => Name;
    public PortKind Kind { get; init; }      // Binding (default) or External
    public required IReadOnlyList<PortDirection> Directions { get; init; }
    public required IReadOnlyList<string> UsedBy { get; init; }
}
```

## Related

- [Validation](validation.md) — name collisions and usage rules
