namespace Intropy.Topology.Test;

public sealed record RawEvent;

public sealed record EnrichedEvent;

public sealed record ShippedEvent;

public static class TestMessages
{
    public static readonly MessageRef<RawEvent> Raw =
        MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub");

    public static readonly MessageRef<EnrichedEvent> Enriched =
        MessageRef<EnrichedEvent>.Define("enriched-events", pubSub: "test-pubsub");

    /// <summary>The schema version <see cref="Shipped"/> is pinned to.</summary>
    public const string ShippedSchema = "/schemagroups/io.example.orders/schemas/order-shipped/versions/2";

    /// <summary>A registry message: pinned to a schema version, its other side possibly in another system.</summary>
    public static readonly MessageRef<ShippedEvent> Shipped =
        MessageRef<ShippedEvent>.Define("io.example.orders.shipped", pubSub: "test-pubsub").WithSchema(ShippedSchema);
}

public static class TestPorts
{
    public static readonly PortRef Pim =
        PortRef.Define("pim");

    public static readonly PortRef Erp =
        PortRef.Define("erp");
}
