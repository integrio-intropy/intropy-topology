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

    /// <summary>The registry schema <see cref="Shipped"/> is pinned to, by parts and as the
    /// composed xRegistry xid the pin materializes as.</summary>
    public const string ShippedSchemaGroup = "io.example.orders";
    public const string ShippedSchemaName = "order-shipped";
    public const string ShippedSchemaVersion = "2";
    public const string ShippedSchemaXid =
        $"/schemagroups/{ShippedSchemaGroup}/schemas/{ShippedSchemaName}/versions/{ShippedSchemaVersion}";

    /// <summary>A registry message: pinned to a schema version, its other side possibly in another system.</summary>
    public static readonly MessageRef<ShippedEvent> Shipped =
        MessageRef<ShippedEvent>.Define("io.example.orders.shipped", pubSub: "test-pubsub")
            .WithSchemaVersion(ShippedSchemaGroup, ShippedSchemaName, ShippedSchemaVersion);
}

public static class TestPorts
{
    public static readonly PortRef Pim =
        PortRef.Define("pim");

    public static readonly PortRef Erp =
        PortRef.Define("erp");
}
