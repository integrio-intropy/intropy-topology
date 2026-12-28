using Intropy.Topology.Model;

namespace Intropy.Topology.Test.Building;

public class MaterializationTests
{
    [Fact]
    public void Build_ShouldPreserveComponentDeclarationOrder()
    {
        // Arrange
        var s = SystemBuilder.Create("test-system");
        s.AddExtractor("extractor").Publishes(TestMessages.Raw);
        s.AddTransactionalIntegration("ti").From(TestPorts.Pim).To(TestPorts.Erp);
        s.AddLoader("loader").Subscribes(TestMessages.Raw).To(TestPorts.Erp);

        // Act
        var topology = s.Build();

        // Assert
        Assert.Equal(["extractor", "ti", "loader"], topology.Components.Select(c => c.Name));
    }

    [Fact]
    public void Build_WithSharedTopic_ShouldMaterializeOneTopicResourceWithBothSides()
    {
        // Arrange
        var s = SystemBuilder.Create("test-system");
        s.AddExtractor("extractor").Publishes(TestMessages.Raw);
        s.AddLoader("sink").Subscribes(TestMessages.Raw);

        // Act
        var topology = s.Build();

        // Assert
        var raw = Assert.Single(topology.Topics);
        Assert.Equal("test-pubsub", raw.PubSubName);
        Assert.Equal("raw-events", raw.TopicName);
        Assert.Equal(["raw-events"], raw.Messages);
        Assert.Equal(["extractor"], raw.Publishers);
        Assert.Equal(["sink"], raw.Subscribers);
    }

    [Fact]
    public void Build_WithSharedMessage_ShouldMaterializeOneMessageGroupWithBothSides()
    {
        // Arrange
        var s = SystemBuilder.Create("test-system");
        s.AddExtractor("extractor").Publishes(TestMessages.Raw);
        s.AddLoader("sink").Subscribes(TestMessages.Raw);

        // Act
        var topology = s.Build();

        // Assert
        var group = Assert.Single(topology.MessageGroups);
        Assert.Equal("test-system", group.Name);
        var message = Assert.Single(group.Messages);
        Assert.Equal("raw-events", message.Name);
        Assert.Equal(typeof(RawEvent).FullName, message.ContractTypeName);
        Assert.Equal("test-pubsub", message.Channel.PubSubName);
        Assert.Equal("raw-events", message.Channel.TopicName);
        Assert.Equal(["extractor"], message.Publishers);
        Assert.Equal(["sink"], message.Subscribers);
        Assert.Null(message.Schema);
    }

    [Fact]
    public void Build_WithPinnedMessage_ShouldMaterializeItsSchema()
    {
        // Arrange: a registry message another system publishes
        var s = SystemBuilder.Create("test-system");
        s.AddLoader("sink").Subscribes(TestMessages.Shipped);

        // Act
        var topology = s.Build();

        // Assert
        var message = Assert.Single(Assert.Single(topology.MessageGroups).Messages);
        Assert.Equal("io.example.orders.shipped", message.Name);
        Assert.Equal(TestMessages.ShippedSchemaXid, message.Schema);
        Assert.Empty(message.Publishers);
        Assert.Equal(["sink"], message.Subscribers);
    }

    [Fact]
    public void Build_WithPinnedMessageOnlySubscribed_ShouldMaterializeExternalTopic()
    {
        // Arrange: a registry message another system publishes
        var s = SystemBuilder.Create("test-system");
        s.AddLoader("sink").Subscribes(TestMessages.Shipped);

        // Act
        var topic = Assert.Single(s.Build().Topics);

        // Assert
        Assert.Equal(TopicOwnership.External, topic.Ownership);
    }

    [Fact]
    public void Build_WithPinnedMessagePublished_ShouldMaterializeOwnedTopic()
    {
        // Arrange: the publishing system owns the topic, whether or not it also subscribes
        var s = SystemBuilder.Create("test-system");
        s.AddExtractor("extractor").Publishes(TestMessages.Shipped);
        s.AddLoader("sink").Subscribes(TestMessages.Shipped);

        // Act
        var topic = Assert.Single(s.Build().Topics);

        // Assert
        Assert.Equal(TopicOwnership.Owned, topic.Ownership);
    }

    [Fact]
    public void Build_WithUnpinnedMessageOnlySubscribed_ShouldMaterializeOwnedTopic()
    {
        // Arrange: a system-internal message whose publisher is not declared yet
        var s = SystemBuilder.Create("test-system");
        s.AddLoader("sink").Subscribes(TestMessages.Raw);

        // Act
        var topic = Assert.Single(s.Build().Topics);

        // Assert
        Assert.Equal(TopicOwnership.Owned, topic.Ownership);
    }

    [Fact]
    public void Build_WithPinnedAndUnpinnedMessagesOnlySubscribed_ShouldMaterializeOwnedTopic()
    {
        // Arrange: one message on the topic is this system's own to publish
        var pinned = MessageRef<ShippedEvent>.Define("shipped", topic: "orders")
            .WithSchemaVersion("io.example.orders", "order-shipped", "2");
        var unpinned = MessageRef<RawEvent>.Define("raw", topic: "orders");
        var s = SystemBuilder.Create("test-system");
        s.AddLoader("sink").Subscribes(pinned, configure: sub => sub.AlsoHandles(unpinned));

        // Act
        var topic = Assert.Single(s.Build().Topics);

        // Assert
        Assert.Equal(["raw", "shipped"], topic.Messages);
        Assert.Equal(TopicOwnership.Owned, topic.Ownership);
    }

    [Fact]
    public void Build_WithSamePortInBothDirections_ShouldMaterializeOneResourceWithBothDirections()
    {
        // Arrange
        var s = SystemBuilder.Create("test-system");
        s.AddTransactionalIntegration("ti")
            .From(TestPorts.Pim)
            .To(TestPorts.Pim);

        // Act
        var port = s.Build().Ports.Single();

        // Assert
        Assert.Equal("pim", port.Name);
        Assert.Equal("pim", port.DaprComponentName);
        Assert.Equal([PortDirection.In, PortDirection.Out], port.Directions);
        Assert.Equal(["ti"], port.UsedBy);
    }

    [Fact]
    public void Build_WithDuplicateSameDirectionPortCalls_ShouldDedupeSilently()
    {
        // Arrange
        var s = SystemBuilder.Create("test-system");
        s.AddTransactionalIntegration("ti")
            .From(TestPorts.Pim)
            .From(TestPorts.Pim)
            .To(TestPorts.Erp);

        // Act
        var topology = s.Build();

        // Assert: the duplicate From collapsed to one edge; the declared To stays.
        Assert.Equal(
            [("pim", PortDirection.In), ("erp", PortDirection.Out)],
            topology.Components.Single().Ports.Select(c => (c.PortName, c.Direction)));
        Assert.Equal(2, topology.Ports.Count);
        Assert.Empty(s.Validate());
    }

    [Fact]
    public void Build_ShouldSortResourcesDeterministically()
    {
        // Arrange: declare in non-alphabetical order
        var erp = PortRef.Define("erp");
        var s = SystemBuilder.Create("test-system");
        s.AddExtractor("zeta")
            .Publishes(MessageRef<RawEvent>.Define("zzz-topic", pubSub: "test-pubsub"))
            .From(TestPorts.Pim);
        s.AddExtractor("alpha")
            .Publishes(MessageRef<RawEvent>.Define("aaa-topic", pubSub: "test-pubsub"))
            .From(erp);
        s.AddLoader("sink-a").Subscribes(MessageRef<RawEvent>.Define("aaa-topic", pubSub: "test-pubsub"));
        s.AddLoader("sink-z").Subscribes(MessageRef<RawEvent>.Define("zzz-topic", pubSub: "test-pubsub"));

        // Act
        var topology = s.Build();

        // Assert
        Assert.Equal(["aaa-topic", "zzz-topic"], topology.Topics.Select(t => t.TopicName));
        Assert.Equal(["erp", "pim"], topology.Ports.Select(c => c.Name));
    }

    [Fact]
    public void Build_ShouldMint_InternalQueueForTransactionalIntegrations()
    {
        // Arrange
        var s = SystemBuilder.Create("test-system");
        s.AddTransactionalIntegration("price-sync").From(TestPorts.Pim).To(TestPorts.Erp);
        s.AddExtractor("extractor").Publishes(TestMessages.Raw);
        s.AddLoader("loader").Subscribes(TestMessages.Raw);

        // Act
        var topology = s.Build();

        // Assert
        var ti = topology.Components.Single(c => c.Name == "price-sync");
        Assert.Equal("test-system-pubsub", ti.InternalQueue?.PubSubName);
        Assert.Equal("internal-price-sync", ti.InternalQueue?.TopicName);
        Assert.Null(topology.Components.Single(c => c.Name == "extractor").InternalQueue);
        Assert.Null(topology.Components.Single(c => c.Name == "loader").InternalQueue);

        // The queue is workload shape, not an inter-component edge: it never enters Topics.
        Assert.DoesNotContain(topology.Topics, t => t.TopicName == "internal-price-sync");
    }

    [Fact]
    public void Build_WithAMessageNamingNoPubSub_ShouldResolveItToTheSystemsPubSub()
    {
        // Arrange
        var orders = MessageRef<RawEvent>.Define("orders");
        var s = SystemBuilder.Create("order-flow");
        s.AddExtractor("extractor").Publishes(orders);
        s.AddLoader("loader").Subscribes(orders);

        // Act
        var topology = s.Build();

        // Assert
        Assert.Equal("order-flow-pubsub", Assert.Single(topology.Topics).PubSubName);
        Assert.Equal("order-flow-pubsub",
            Assert.Single(topology.Components.Single(c => c.Name == "extractor").Publishes).PubSubName);
        Assert.Equal("order-flow-pubsub",
            Assert.Single(topology.Components.Single(c => c.Name == "loader").Subscribes).PubSubName);
        Assert.Equal("order-flow-pubsub",
            Assert.Single(Assert.Single(topology.MessageGroups).Messages).Channel.PubSubName);
    }

    // A second edge that a block cannot legally have is a compile error: the block
    // builders expose only that block's legal edge methods.
}
