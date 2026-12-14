using System.Text.Json;
using Intropy.Topology.Model;

namespace Intropy.Topology.Test.Building;

public class QualifiedComponentNameTests
{
    private static readonly PortRef s_campaigns = PortRef.DefineExternal("campaigns");
    private static readonly ServiceRef s_idempotency = ServiceRef.Define("idempotency-service");

    private static SystemTopology SalesSystem(bool qualify = true)
    {
        var s = SystemBuilder.Create("sales");
        if (qualify)
        {
            s.QualifyComponentsWith(s.SystemName);
        }

        s.AddExtractor("pim-extractor").From(TestPorts.Pim).Publishes(TestMessages.Raw).Calls(s_idempotency);
        s.AddLoader("erp-loader").Subscribes(TestMessages.Raw).To(TestPorts.Erp);
        s.AddTransactionalIntegration("order-sync").From(s_campaigns).To(TestPorts.Erp);
        return s.Build();
    }

    [Fact]
    public void Build_WithPrefix_ShouldQualifyNameAndRecordDeclaredName()
    {
        // Act
        var topology = SalesSystem();

        // Assert
        Assert.Equal(
            ["sales-pim-extractor", "sales-erp-loader", "sales-order-sync"],
            topology.Components.Select(c => c.Name));
        Assert.Equal(
            ["pim-extractor", "erp-loader", "order-sync"],
            topology.Components.Select(c => c.DeclaredName));
    }

    [Fact]
    public void Build_WithPrefix_ShouldMintEveryComponentIdentityFromTheQualifiedName()
    {
        // Act
        var topology = SalesSystem();

        // Assert — every name that refers to a component is the qualified one.
        var topic = Assert.Single(topology.Topics);
        Assert.Equal(["sales-pim-extractor"], topic.Publishers);
        Assert.Equal(["sales-erp-loader"], topic.Subscribers);
        var message = Assert.Single(Assert.Single(topology.MessageGroups).Messages);
        Assert.Equal(["sales-pim-extractor"], message.Publishers);
        Assert.Equal(["sales-erp-loader"], message.Subscribers);
        Assert.Equal(["sales-erp-loader", "sales-order-sync"], topology.Ports.Single(p => p.Name == "erp").UsedBy);
        Assert.Equal(["sales-pim-extractor"], Assert.Single(topology.Services).Consumers);
        var integration = topology.Components.Single(c => c.DeclaredName == "order-sync");
        Assert.Equal("internal-sales-order-sync", integration.InternalQueue!.TopicName);
        Assert.Equal("sales-order-sync-cursors", integration.CursorStore);
    }

    [Fact]
    public void Build_WithoutPrefix_ShouldKeepDeclaredNamesAndLeaveDeclaredNameUnset()
    {
        // Act
        var topology = SalesSystem(qualify: false);

        // Assert
        Assert.Equal(["pim-extractor", "erp-loader", "order-sync"], topology.Components.Select(c => c.Name));
        Assert.All(topology.Components, c => Assert.Null(c.DeclaredName));
        Assert.Equal(["pim-extractor"], Assert.Single(topology.Topics).Publishers);
    }

    [Fact]
    public void QualifyComponentsWith_AfterComponentsAreAdded_ShouldStillQualifyThem()
    {
        // Arrange
        var s = SystemBuilder.Create("sales");
        s.AddExtractor("pim-extractor").Publishes(TestMessages.Raw);

        // Act
        s.QualifyComponentsWith("sales");

        // Assert
        Assert.Equal("sales-pim-extractor", Assert.Single(s.Build().Components).Name);
    }

    [Fact]
    public void QualifyComponentsWith_CalledTwice_ShouldThrow()
    {
        // Arrange
        var s = SystemBuilder.Create("sales").QualifyComponentsWith("sales");

        // Act
        var ex = Assert.Throws<InvalidOperationException>(() => s.QualifyComponentsWith("price"));

        // Assert
        Assert.Contains("'sales'", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("sales-")]
    [InlineData("")]
    public void QualifyComponentsWith_InvalidLabel_ShouldThrowArgumentException(string prefix)
    {
        // Arrange
        var s = SystemBuilder.Create("sales");

        // Act
        var ex = Assert.Throws<ArgumentException>(() => s.QualifyComponentsWith(prefix));

        // Assert
        Assert.Equal(nameof(prefix), ex.ParamName);
    }

    [Fact]
    public void Build_WithQualifiedNameLongerThanALabel_ShouldReportIt()
    {
        // Arrange — the prefix and the component name are each valid labels; only their join is too long.
        var s = SystemBuilder.Create("sales").QualifyComponentsWith(new string('p', 40));
        s.AddExtractor(new string('e', 30)).Publishes(TestMessages.Raw);
        s.AddLoader("loader").Subscribes(TestMessages.Raw);

        // Act
        var diagnostics = s.Validate();

        // Assert
        var error = Assert.Single(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains("not a DNS-1123 label of at most 63 characters", error.Message, StringComparison.Ordinal);
        Assert.Contains($"'{new string('e', 30)}'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_WithLongNamesWithoutPrefix_ShouldNotReportIt()
    {
        // Arrange — the same names, unqualified, are each within a label.
        var s = SystemBuilder.Create(new string('s', 40));
        s.AddExtractor(new string('e', 30)).Publishes(TestMessages.Raw);
        s.AddLoader("loader").Subscribes(TestMessages.Raw);

        // Act & Assert
        Assert.DoesNotContain(s.Validate(), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Serialize_ShouldCarryDeclaredNameOnlyWhenQualified()
    {
        // Act
        var qualifiedJson = JsonSerializer.Serialize(SalesSystem().Components[0]);
        var keptJson = JsonSerializer.Serialize(SalesSystem(qualify: false).Components[0]);

        // Assert
        Assert.Contains("\"DeclaredName\":\"pim-extractor\"", qualifiedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("DeclaredName", keptJson, StringComparison.Ordinal);
    }
}
