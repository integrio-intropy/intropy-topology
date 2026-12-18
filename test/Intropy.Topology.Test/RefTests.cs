namespace Intropy.Topology.Test.Refs;

public class PortRefTests
{
    [Fact]
    public void Define_WithValidName_ShouldExposeProperties()
    {
        // Act
        var port = PortRef.Define("pim");

        // Assert
        Assert.Equal("pim", port.Name);
    }

    [Theory]
    [InlineData("Pim")]
    [InlineData("order.pim")]
    [InlineData("-pim")]
    [InlineData("")]
    public void Define_WithInvalidLabel_ShouldThrowArgumentException(string name)
    {
        // Act & Assert: Define carries [ConstantExpected] (CA1857 fires on this non-constant
        // argument, proving the attribute works); suppressed here to test the runtime guard.
#pragma warning disable CA1857
        Assert.Throws<ArgumentException>(() => PortRef.Define(name));
#pragma warning restore CA1857
    }

    [Fact]
    public void Equals_WithSameName_ShouldBeEqual()
    {
        // Arrange
        var first = PortRef.Define("pim");
        var second = PortRef.Define("pim");

        // Assert
        Assert.Equal(first, second);
    }
}

public class MessageRefTests
{
    [Fact]
    public void Define_WithDefaultsOnly_ShouldLeaveThePubSubToTheSystemAndDefaultTopicToName()
    {
        // Act
        var message = MessageRef<RawEvent>.Define("raw-events");

        // Assert
        Assert.Equal("raw-events", message.Name);
        Assert.Null(message.PubSubName);
        Assert.Equal("raw-events", message.TopicName);
        Assert.Equal(typeof(RawEvent), message.ContractType);
    }

    [Fact]
    public void Define_WithPubSubOnly_ShouldDefaultTopicToName()
    {
        // Act
        var message = MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub");

        // Assert
        Assert.Equal("raw-events", message.Name);
        Assert.Equal("test-pubsub", message.PubSubName);
        Assert.Equal("raw-events", message.TopicName);
        Assert.Equal(typeof(RawEvent), message.ContractType);
    }

    [Fact]
    public void Define_WithTopicOnly_ShouldLeaveThePubSubToTheSystem()
    {
        // Act
        var message = MessageRef<RawEvent>.Define("raw-events", topic: "raw-events-topic");

        // Assert
        Assert.Equal("raw-events", message.Name);
        Assert.Null(message.PubSubName);
        Assert.Equal("raw-events-topic", message.TopicName);
        Assert.Equal(typeof(RawEvent), message.ContractType);
    }

    [Fact]
    public void Define_WithPubSubAndTopic_ShouldExposeProperties()
    {
        // Act
        var message = MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub", topic: "raw-events-topic");

        // Assert
        Assert.Equal("raw-events", message.Name);
        Assert.Equal("test-pubsub", message.PubSubName);
        Assert.Equal("raw-events-topic", message.TopicName);
        Assert.Equal(typeof(RawEvent), message.ContractType);
    }

    [Theory]
    [InlineData("Bad-Name", "pubsub", "topic")]
    [InlineData("name", "Bad-PubSub", "topic")]
    [InlineData("name", "pubsub", "Bad-Topic")]
    [InlineData("", "pubsub", "topic")]
    [InlineData("name", "", "topic")]
    [InlineData("name", "pubsub", "")]
    [InlineData("pub sub", "pubsub", "topic")]
    public void Define_WithInvalidName_ShouldThrowArgumentException(string name, string pubSubName, string topicName)
    {
        // Act & Assert: [ConstantExpected] suppressed to test the runtime guard
#pragma warning disable CA1857
        Assert.Throws<ArgumentException>(() => MessageRef<RawEvent>.Define(name, pubSub: pubSubName, topic: topicName));
#pragma warning restore CA1857
    }

    [Fact]
    public void Define_WithNameOver253Characters_ShouldThrowArgumentException()
    {
        // Arrange
        var longName = string.Join('.', Enumerable.Repeat("abcdefghij", 26));

        // Act & Assert: [ConstantExpected] suppressed to test the runtime guard
#pragma warning disable CA1857
        Assert.Throws<ArgumentException>(() => MessageRef<RawEvent>.Define(longName, pubSub: "pubsub"));
#pragma warning restore CA1857
    }

    [Fact]
    public void Equals_WithSameNamesAndContract_ShouldBeEqual()
    {
        // Arrange
        var first = MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub");
        var second = MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub");

        // Assert
        Assert.Equal(first, second);
    }

    [Fact]
    public void Equals_WithSameNamesButDifferentContract_ShouldNotBeEqual()
    {
        // Arrange
        MessageRef first = MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub");
        MessageRef second = MessageRef<EnrichedEvent>.Define("raw-events", pubSub: "test-pubsub");

        // Assert
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Define_WithoutSchema_ShouldLeaveTheMessageUnpinned()
    {
        // Act
        var message = MessageRef<RawEvent>.Define("raw-events");

        // Assert
        Assert.Null(message.Schema);
    }

    [Fact]
    public void WithSchema_WithVersionXid_ShouldPinACopyAndLeaveTheOriginalUnpinned()
    {
        // Arrange
        var unpinned = MessageRef<RawEvent>.Define("raw-events", pubSub: "test-pubsub", topic: "raw-topic");

        // Act
        var pinned = unpinned.WithSchema(TestMessages.ShippedSchema);

        // Assert: the pin is the only difference
        Assert.Equal(TestMessages.ShippedSchema, pinned.Schema);
        Assert.Equal("raw-events", pinned.Name);
        Assert.Equal("test-pubsub", pinned.PubSubName);
        Assert.Equal("raw-topic", pinned.TopicName);
        Assert.Equal(typeof(RawEvent), pinned.ContractType);
        Assert.Null(unpinned.Schema);
        Assert.NotEqual(unpinned, pinned);
    }

    [Theory]
    [InlineData("")]
    [InlineData("order-shipped")]
    [InlineData("/schemagroups/io.example.orders/schemas/order-shipped")]
    [InlineData("/schemagroups/io.example.orders/schemas/order-shipped/versions/")]
    [InlineData("/schemagroups//schemas/order-shipped/versions/2")]
    [InlineData("schemagroups/io.example.orders/schemas/order-shipped/versions/2")]
    [InlineData("/messagegroups/io.example.orders/messages/shipped/versions/2")]
    [InlineData("/schemagroups/io.example.orders/schemas/order-shipped/versions/2/extra")]
    [InlineData("/schemagroups/io.example.orders/schemas/order shipped/versions/2")]
    [InlineData("https://registry.example.com/schemagroups/io.example.orders/schemas/order-shipped/versions/2")]
    public void WithSchema_WithAnythingButAVersionXid_ShouldThrowArgumentException(string schema)
    {
        // Arrange
        var message = MessageRef<RawEvent>.Define("raw-events");

        // Act & Assert: [ConstantExpected] suppressed to test the runtime guard
#pragma warning disable CA1857
        Assert.Throws<ArgumentException>(() => message.WithSchema(schema));
#pragma warning restore CA1857
    }
}

public class EndpointRefTests
{
    [Fact]
    public void Define_WithValidNameAndPath_ShouldExposeProperties()
    {
        // Act
        var endpoint = EndpointRef.Define("order-gateway-endpoint", "/api/orders.v1");

        // Assert
        Assert.Equal("order-gateway-endpoint", endpoint.Name);
        Assert.Equal("/api/orders.v1", endpoint.Path);
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("")]
    [InlineData("/orders?x=1")]
    [InlineData("/order s")]
    public void Define_WithInvalidPath_ShouldThrowArgumentException(string path)
    {
        // Act & Assert
#pragma warning disable CA1857
        Assert.Throws<ArgumentException>(() => EndpointRef.Define("orders", path));
#pragma warning restore CA1857
    }

    [Fact]
    public void Define_WithInvalidLabel_ShouldThrowArgumentException()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => EndpointRef.Define("Orders", "/orders"));
    }
}

public class ConsumerRefTests
{
    [Fact]
    public void Define_WithValidName_ShouldExposeName()
    {
        // Act
        var consumer = ConsumerRef.Define("web-shop");

        // Assert
        Assert.Equal("web-shop", consumer.Name);
    }

    [Theory]
    [InlineData("WebShop")]
    [InlineData("web.shop")]
    [InlineData("")]
    public void Define_WithInvalidLabel_ShouldThrowArgumentException(string name)
    {
        // Act & Assert
#pragma warning disable CA1857
        Assert.Throws<ArgumentException>(() => ConsumerRef.Define(name));
#pragma warning restore CA1857
    }
}
