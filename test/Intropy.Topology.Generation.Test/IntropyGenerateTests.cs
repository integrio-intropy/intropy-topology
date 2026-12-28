using System.Text.Json;

namespace Intropy.Topology.Generation.Test;

public class IntropyGenerateTests
{
    private static readonly System.Reflection.Assembly s_assembly = typeof(OrderSystem).Assembly;

    [Fact]
    public void Run_Check_ShouldReturnZeroForValidSystem()
    {
        // Act
        var (code, _, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["check"]));

        // Assert
        Assert.Equal(0, code);
    }

    [Fact]
    public void Run_Graph_ShouldEmitTopologyV1Document()
    {
        // Act
        var (code, output, error) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;

        // Assert
        Assert.Equal(0, code);
        Assert.Equal(string.Empty, error);
        Assert.Equal("topology.intropy.io/v1", root.GetProperty("apiVersion").GetString());
        Assert.Equal("SystemTopology", root.GetProperty("kind").GetString());
        Assert.Equal("order-fulfillment", root.GetProperty("system").GetString());
        Assert.False(root.TryGetProperty("systemName", out _));
    }

    [Fact]
    public void Run_Graph_ShouldEmitTheV1WiringAndLookupTables()
    {
        // Act
        var (_, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;
        var extractor = root.GetProperty("components").EnumerateArray()
            .Single(component => component.GetProperty("name").GetString() == "order-extractor");
        var rawTopic = root.GetProperty("topics").EnumerateArray()
            .Single(topic => topic.GetProperty("topic").GetString() == "order-raw");
        var webshop = root.GetProperty("ports").EnumerateArray()
            .Single(port => port.GetProperty("name").GetString() == "webshop");

        // Assert
        Assert.Equal("extractor", extractor.GetProperty("kind").GetString());
        Assert.False(extractor.TryGetProperty("schedule", out _));
        Assert.False(extractor.TryGetProperty("subscribes", out _));
        Assert.Equal("erp", extractor.GetProperty("ports")[0].GetProperty("port").GetString());
        Assert.Equal("in", extractor.GetProperty("ports")[0].GetProperty("direction").GetString());
        Assert.Equal("pubsub-a", extractor.GetProperty("publishes")[0].GetProperty("pubsub").GetString());
        Assert.False(extractor.GetProperty("publishes")[0].TryGetProperty("pubSub", out _));
        Assert.Equal("pubsub-a", rawTopic.GetProperty("pubsub").GetString());
        Assert.False(rawTopic.TryGetProperty("pubSub", out _));
        Assert.False(rawTopic.TryGetProperty("contract", out _));
        Assert.Equal(["order-raw"], rawTopic.GetProperty("messages").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["order-extractor"], rawTopic.GetProperty("publishers").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["order-loader", "raw-audit"], rawTopic.GetProperty("subscribers").EnumerateArray().Select(value => value.GetString()));
        Assert.False(webshop.TryGetProperty("transport", out _));
        Assert.Equal(["out"], webshop.GetProperty("directions").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["order-loader", "price-sync"], webshop.GetProperty("usedBy").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public void Run_Graph_ShouldEmit_MessageGroupsAlongsideTopics()
    {
        // Act
        var (_, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;

        // Assert — message groups are always emitted, even alongside an unchanged topics view
        var group = Assert.Single(root.GetProperty("messagegroups").EnumerateArray());
        Assert.Equal("order-fulfillment", group.GetProperty("name").GetString());
        var message = group.GetProperty("messages").EnumerateArray()
            .Single(message => message.GetProperty("name").GetString() == "order-raw");
        Assert.Equal("Intropy.Topology.Generation.Test.RawOrder", message.GetProperty("contract").GetString());
        Assert.Equal("pubsub-a", message.GetProperty("channel").GetProperty("pubsub").GetString());
        Assert.Equal("order-raw", message.GetProperty("channel").GetProperty("topic").GetString());
        Assert.Equal(["order-extractor"], message.GetProperty("publishers").EnumerateArray().Select(value => value.GetString()));
        Assert.Equal(["order-loader", "raw-audit"], message.GetProperty("subscribers").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public void Run_Graph_ShouldEmitTheSchemaOfAPinnedMessageOnly()
    {
        // Act
        var (_, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var messages = Assert.Single(json.RootElement.GetProperty("messagegroups").EnumerateArray())
            .GetProperty("messages").EnumerateArray()
            .ToDictionary(message => message.GetProperty("name").GetString()!);

        // Assert — a registry message names its pinned version; an internal one has no schema key
        Assert.Equal(OrderSystem.FulfillmentSchemaXid, messages["order-fulfillment"].GetProperty("schema").GetString());
        Assert.False(messages["order-raw"].TryGetProperty("schema", out _));
    }

    [Fact]
    public void GraphJson_ShouldEmitOwnershipOfAnExternalTopicOnly()
    {
        // Arrange: one topic another system publishes to, one this system does
        var builder = SystemBuilder.Create("orders");
        builder.AddLoader("external-loader").Subscribes(OrderSystem.Fulfillment);
        builder.AddExtractor("raw-extractor").Publishes(OrderSystem.Raw);
        builder.AddLoader("raw-loader").Subscribes(OrderSystem.Raw);

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development: null));
        var topics = json.RootElement.GetProperty("topics").EnumerateArray()
            .ToDictionary(topic => topic.GetProperty("topic").GetString()!);

        // Assert
        Assert.Equal("external", topics["order-fulfillment"].GetProperty("ownership").GetString());
        Assert.False(topics["order-raw"].TryGetProperty("ownership", out _));
    }

    [Fact]
    public void Run_Graph_ShouldEmitEachSubscriptionsRoutesAndDefault()
    {
        // Act
        var (_, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var loader = json.RootElement.GetProperty("components").EnumerateArray()
            .Single(component => component.GetProperty("name").GetString() == "order-loader");
        var subscription = Assert.Single(loader.GetProperty("subscribes").EnumerateArray());

        // Assert
        var route = Assert.Single(subscription.GetProperty("routes").EnumerateArray());
        Assert.Equal("order-raw", route.GetProperty("message").GetString());
        Assert.False(route.TryGetProperty("when", out _));
        Assert.Equal("dead-letter", subscription.GetProperty("default").GetString());
        Assert.False(subscription.TryGetProperty("messages", out _));
        Assert.False(subscription.TryGetProperty("conditions", out _));
        Assert.False(subscription.TryGetProperty("unhandled", out _));
    }

    [Fact]
    public void GraphJson_ShouldListRoutesInDeclarationOrderWithTheirFilters()
    {
        // Arrange
        var placed = MessageRef<OrderPlaced>.Define("fluxia.orders.order-placed", topic: "orders");
        var cancelled = MessageRef<OrderCancelled>.Define("fluxia.orders.order-cancelled", topic: "orders");
        var builder = SystemBuilder.Create("orders");
        builder.AddExtractor("order-extractor").Publishes(placed);
        builder.AddExtractor("cancellation-extractor").Publishes(cancelled);
        builder.AddLoader("fulfillment").Subscribes(placed, configure: sub => sub
            .AlsoHandles(cancelled, when: "event.data.reason != 'fraud-review'")
            .IgnoreOthers());

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development: null));
        var root = json.RootElement;
        var subscription = root.GetProperty("components").EnumerateArray()
            .Single(component => component.GetProperty("name").GetString() == "fulfillment")
            .GetProperty("subscribes")[0];
        var topic = Assert.Single(root.GetProperty("topics").EnumerateArray());

        // Assert
        var routes = subscription.GetProperty("routes").EnumerateArray().ToArray();
        Assert.Equal(["fluxia.orders.order-placed", "fluxia.orders.order-cancelled"],
            routes.Select(r => r.GetProperty("message").GetString()));
        Assert.False(routes[0].TryGetProperty("when", out _));
        Assert.Equal("event.data.reason != 'fraud-review'", routes[1].GetProperty("when").GetString());
        Assert.Equal("ignore", subscription.GetProperty("default").GetString());
        // The rendered Subscription, as SubscriptionRouting writes it for a local run.
        Assert.Equal("event.type == 'fluxia.orders.order-placed'", routes[0].GetProperty("match").GetString());
        Assert.Equal("/fluxia.orders.order-placed", routes[0].GetProperty("path").GetString());
        Assert.Equal("event.type == 'fluxia.orders.order-cancelled' && (event.data.reason != 'fraud-review')",
            routes[1].GetProperty("match").GetString());
        Assert.Equal("fulfillment-subscription", subscription.GetProperty("resource").GetString());
        Assert.Equal("/unhandled", subscription.GetProperty("defaultPath").GetString());
        Assert.False(subscription.TryGetProperty("bulk", out _));
        Assert.False(topic.TryGetProperty("contract", out _));
        Assert.Equal(["fluxia.orders.order-cancelled", "fluxia.orders.order-placed"],
            topic.GetProperty("messages").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public void GraphJson_ShouldEmitAGatewaysKindAndEndpoints()
    {
        // Arrange
        var placed = MessageRef<OrderPlaced>.Define("order-placed");
        var builder = SystemBuilder.Create("orders");
        builder.AddGateway("order-gateway")
            .Exposes(EndpointRef.Define("order-gateway-endpoint", "/order-placed"))
            .Publishes(placed);
        builder.AddLoader("order-loader").Subscribes(placed);

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development: null));
        var components = json.RootElement.GetProperty("components").EnumerateArray().ToArray();
        var gateway = components.Single(c => c.GetProperty("name").GetString() == "order-gateway");
        var loader = components.Single(c => c.GetProperty("name").GetString() == "order-loader");

        // Assert
        Assert.Equal("gateway", gateway.GetProperty("kind").GetString());
        var endpoint = Assert.Single(gateway.GetProperty("endpoints").EnumerateArray());
        Assert.Equal("order-gateway-endpoint", endpoint.GetProperty("name").GetString());
        Assert.Equal("/order-placed", endpoint.GetProperty("path").GetString());
        Assert.Equal("order-placed", gateway.GetProperty("channel").GetProperty("topic").GetString());
        Assert.False(gateway.TryGetProperty("ports", out _));
        Assert.False(loader.TryGetProperty("endpoints", out _));
        Assert.False(json.RootElement.TryGetProperty("ports", out _));
        Assert.False(endpoint.TryGetProperty("consumers", out _));
    }

    [Fact]
    public void GraphJson_WithEndpointConsumers_ShouldEmitThemOnTheEndpoint()
    {
        // Arrange
        var placed = MessageRef<OrderPlaced>.Define("order-placed");
        var builder = SystemBuilder.Create("orders");
        builder.AddGateway("order-gateway")
            .Exposes(EndpointRef.Define("order-gateway-endpoint", "/order-placed"), ConsumerRef.Define("web-shop"))
            .Publishes(placed);
        builder.AddLoader("order-loader").Subscribes(placed);

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development: null));
        var gateway = json.RootElement.GetProperty("components").EnumerateArray()
            .Single(c => c.GetProperty("name").GetString() == "order-gateway");

        // Assert
        var endpoint = Assert.Single(gateway.GetProperty("endpoints").EnumerateArray());
        Assert.Equal(["web-shop"], endpoint.GetProperty("consumers").EnumerateArray().Select(c => c.GetString()));
    }

    [Fact]
    public void GraphJson_ShouldEmitAJobsKindWithoutAChannel()
    {
        // Arrange
        var builder = SystemBuilder.Create("orders");
        builder.AddJob("nightly-cleanup").Calls(ServiceRef.Define("business-incident-service"));

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development: null));
        var job = Assert.Single(json.RootElement.GetProperty("components").EnumerateArray());

        // Assert
        Assert.Equal("job", job.GetProperty("kind").GetString());
        Assert.Equal(["business-incident-service"], job.GetProperty("uses").EnumerateArray().Select(u => u.GetString()));
        Assert.False(job.TryGetProperty("channel", out _));
        Assert.False(job.TryGetProperty("ports", out _));
        Assert.False(job.TryGetProperty("publishes", out _));
        Assert.False(job.TryGetProperty("subscribes", out _));
    }

    [Fact]
    public void Run_Graph_ShouldEmit_InternalQueueForTransactionalIntegrationsOnly()
    {
        // Act
        var (_, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var components = json.RootElement.GetProperty("components").EnumerateArray().ToArray();
        var ti = components.Single(component => component.GetProperty("name").GetString() == "price-sync");

        // Assert
        Assert.Equal("order-fulfillment-pubsub", ti.GetProperty("internalQueue").GetProperty("pubsub").GetString());
        Assert.Equal("internal-price-sync", ti.GetProperty("internalQueue").GetProperty("topic").GetString());
        Assert.Equal("price-sync-subscription", ti.GetProperty("internalQueue").GetProperty("resource").GetString());
        Assert.Equal("/unhandled", ti.GetProperty("internalQueue").GetProperty("defaultPath").GetString());
        foreach (var component in components.Where(c => c.GetProperty("name").GetString() != "price-sync"))
        {
            Assert.False(component.TryGetProperty("internalQueue", out _));
        }
    }

    [Fact]
    public void Run_Graph_ShouldEmit_TheChannelEachComponentRunsOn()
    {
        // Act
        var (_, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var channels = json.RootElement.GetProperty("components").EnumerateArray().ToDictionary(
            c => c.GetProperty("name").GetString()!,
            c => c.GetProperty("channel"));

        // Assert — what a deployment passes in INTROPY_PUBSUB_NAME and INTROPY_TOPIC_NAME
        Assert.Equal("pubsub-a", channels["order-extractor"].GetProperty("pubsub").GetString());
        Assert.Equal("order-raw", channels["order-extractor"].GetProperty("topic").GetString());
        Assert.Equal("pubsub-b", channels["fulfillment-loader"].GetProperty("pubsub").GetString());
        Assert.Equal("order-fulfillment", channels["fulfillment-loader"].GetProperty("topic").GetString());
        Assert.Equal("order-fulfillment-pubsub", channels["price-sync"].GetProperty("pubsub").GetString());
        Assert.Equal("internal-price-sync", channels["price-sync"].GetProperty("topic").GetString());
    }

    [Fact]
    public void GraphJson_WithServiceAndPortMocks_ShouldKeyEachBySubject()
    {
        // Arrange
        var message = MessageRef<string>.Define("created", pubSub: "orders");
        var service = ServiceRef.Define("idempotency-service");
        var builder = SystemBuilder.Create("orders");
        builder.AddExtractor("extractor").Publishes(message).Calls(service);
        builder.AddLoader("loader").Subscribes(message).To(PortRef.Define("invoice-api"));
        var development = new DevelopmentManifest(
            [
                new OpenApiMock("idempotency-service", "/tmp/idempotency.yaml", "Idempotency Service", "1.0.0"),
                new OpenApiMock("invoice-api", "/tmp/invoice-api.yaml", "Invoice API", "1.0.0", MockTarget.Port)
            ],
            [],
            []);

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development));

        // Assert: a service mock keeps its appId key; a port mock names its port instead.
        var mocks = json.RootElement.GetProperty("development").GetProperty("mocks").EnumerateArray().ToArray();
        Assert.Equal("idempotency-service", mocks[0].GetProperty("appId").GetString());
        Assert.False(mocks[0].TryGetProperty("port", out _));
        Assert.Equal("invoice-api", mocks[1].GetProperty("port").GetString());
        Assert.False(mocks[1].TryGetProperty("appId", out _));
        Assert.Equal("http://localhost:8585/rest/Invoice%20API/1.0.0", mocks[1].GetProperty("baseUri").GetString());
    }

    [Fact]
    public void Run_Graph_WithoutDevelopmentFlag_ShouldOmitDevelopmentSection()
    {
        // Act
        var (code, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);

        // Assert
        Assert.Equal(0, code);
        Assert.False(json.RootElement.TryGetProperty("development", out _));
    }

    [Fact]
    public void Run_Graph_WithDevelopmentFlag_ShouldEmitDevelopmentSection()
    {
        // Act
        var (code, output, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["graph", "--development"]));
        using var json = JsonDocument.Parse(output);
        var development = json.RootElement.GetProperty("development");

        // Assert: no mocks declared in this assembly; both ports resolve to ./test folders
        Assert.Equal(0, code);
        Assert.False(development.TryGetProperty("mocks", out _));
        var files = development.GetProperty("files").EnumerateArray().ToArray();
        Assert.Equal(2, files.Length);
        var webshop = files.Single(file => file.GetProperty("port").GetString() == "webshop");
        Assert.Equal(Path.Combine("test", "webshop"), webshop.GetProperty("rootPath").GetString());
        var erp = files.Single(file => file.GetProperty("port").GetString() == "erp");
        Assert.Equal(Path.Combine("test", "erp"), erp.GetProperty("rootPath").GetString());
    }

    [Fact]
    public void Run_Graph_WhenSystemDiscoveryFails_ShouldWriteOnlyToStandardError()
    {
        // Act
        var (code, output, error) = Capture(() => IntropyGenerate.Run(typeof(IntropyGenerate).Assembly, ["graph"]));

        // Assert
        Assert.Equal(1, code);
        Assert.Equal(string.Empty, output);
        Assert.Contains("error: No ISystemDefinition", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_Generate_ShouldWriteArtifactsToDirectory()
    {
        // Arrange
        var dir = Path.Combine(Path.GetTempPath(), "intropy-gen-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Act
            var (code, _, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["generate", dir]));

            // Assert
            Assert.Equal(0, code);
            Assert.True(File.Exists(Path.Combine(dir, "components", "pubsub-a.yaml")));
            Assert.True(File.Exists(Path.Combine(dir, "config", "order-extractor.intropy.json")));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Run_Graph_WithOneSidedTopic_ShouldEmitGraphAndWarn()
    {
        // Act
        var (code, output, error) = Capture(() => IntropyGenerate.Run(WipSystemFixture.Assembly, ["graph"]));
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;

        // Assert — stdout stays pure JSON; the one-sided topic warns on stderr
        Assert.Equal(0, code);
        Assert.Equal("wip-system", root.GetProperty("system").GetString());
        Assert.Contains("warning: ", error, StringComparison.Ordinal);
        Assert.Contains("no component subscribes", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_Graph_WipSystemWithDevelopmentFlag_ShouldEmitDevelopmentSection()
    {
        // Act
        var (code, output, _) = Capture(() => IntropyGenerate.Run(WipSystemFixture.Assembly, ["graph", "--development"]));
        using var json = JsonDocument.Parse(output);
        var files = json.RootElement.GetProperty("development").GetProperty("files").EnumerateArray().ToArray();

        // Assert
        Assert.Equal(0, code);
        var placeholder = Assert.Single(files);
        Assert.Equal("placeholder", placeholder.GetProperty("port").GetString());
    }

    [Fact]
    public void Run_UnknownVerb_ShouldReturnNonZero()
    {
        // Act
        var (code, _, _) = Capture(() => IntropyGenerate.Run(s_assembly, ["wat"]));

        // Assert
        Assert.Equal(2, code);
    }

    [Fact]
    public void Run_GenerateWithExtraPositionalArguments_ShouldReturnTwo()
    {
        // Act
        var (code, _, error) = Capture(() => IntropyGenerate.Run(s_assembly, ["generate", "./out", "extra-arg"]));

        // Assert
        Assert.Equal(2, code);
        Assert.Contains("unrecognized arguments", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_WithInvariantViolation_ShouldThrowRatherThanExit()
    {
        // Arrange: a manifest mock no topology service matches — a programming error,
        // not user input, so it must crash rather than surface as exit code 1.
        var message = MessageRef<string>.Define("created", pubSub: "orders");
        var builder = SystemBuilder.Create("orders");
        builder.AddExtractor("extractor").Publishes(message);
        builder.AddLoader("loader").Subscribes(message);
        var manifest = new DevelopmentManifest(
            [new OpenApiMock("ghost-service", "/tmp/ghost.yaml", "Ghost", "1")],
            [],
            []);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            TopologyGenerator.Generate(builder.Build(), manifest, Directory.GetCurrentDirectory()));
    }

    private static (int Code, string Output, string Error) Capture(Func<int> run)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var code = run();
            return (code, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    [Fact]
    public void GraphJson_ShouldCarryABulkSubscriptionsBatching()
    {
        // Arrange
        var placed = MessageRef<OrderPlaced>.Define("fluxia.orders.order-placed", topic: "orders");
        var builder = SystemBuilder.Create("orders");
        builder.AddExtractor("order-extractor").Publishes(placed);
        builder.AddLoader("fulfillment").Subscribes(placed, configure: sub => sub.InBatches(100, TimeSpan.FromSeconds(2)));

        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(builder.Build(), development: null));
        var bulk = json.RootElement.GetProperty("components").EnumerateArray()
            .Single(component => component.GetProperty("name").GetString() == "fulfillment")
            .GetProperty("subscribes")[0].GetProperty("bulk");

        // Assert
        Assert.Equal(100, bulk.GetProperty("maxMessagesCount").GetInt32());
        Assert.Equal(2000, bulk.GetProperty("maxAwaitDurationMs").GetInt64());
    }
}
