using System.Text.Json;
using Intropy.Topology;
using Intropy.Topology.Model;

namespace Intropy.Topology.Generation.Test;

public class QualifiedComponentGenerationTests
{
    private sealed record PriceChanged(string Item);

    private static readonly MessageRef<PriceChanged> s_changed = MessageRef<PriceChanged>.Define("price-changed");
    private static readonly PortRef s_m3 = PortRef.Define("m3");
    private static readonly PortRef s_omnium = PortRef.Define("omnium");

    private static SystemTopology Topology(bool qualify = true)
    {
        var builder = SystemBuilder.Create("price");
        if (qualify)
        {
            builder.QualifyComponentsWith(builder.SystemName);
        }

        builder.AddExtractor("m3-extractor").From(s_m3).Publishes(s_changed);
        builder.AddLoader("omnium-loader").Subscribes(s_changed).To(s_omnium);
        return builder.Build();
    }

    private static DevelopmentBuilder Development(SystemTopology topology)
    {
        var development = new DevelopmentBuilder(topology, Directory.GetCurrentDirectory());
        development.Files(s_m3).RootPath("./test/m3");
        development.Files(s_omnium).RootPath("./test/omnium");
        return development;
    }

    private static string Content(GeneratedArtifacts artifacts, string path) =>
        Assert.Single(artifacts.Files, f => f.RelativePath == path).Content;

    [Fact]
    public void Generate_WithQualifiedComponents_ShouldScopeAndNameEverythingByTheQualifiedName()
    {
        // Arrange
        var topology = Topology();

        // Act
        var artifacts = TopologyGenerator.Generate(topology, Development(topology).Build(), Directory.GetCurrentDirectory());

        // Assert
        var pubsub = Content(artifacts, "components/price-pubsub.yaml");
        Assert.Contains("- \"price-m3-extractor\"\n- \"price-omnium-loader\"\n", pubsub, StringComparison.Ordinal);
        Assert.Contains("- \"price-m3-extractor\"\n", Content(artifacts, "components/m3.yaml"), StringComparison.Ordinal);
        var subscription = Content(artifacts, "components/price-omnium-loader-subscription.yaml");
        Assert.Contains("- \"price-omnium-loader\"\n", subscription, StringComparison.Ordinal);
        var config = Content(artifacts, "config/price-omnium-loader.intropy.json");
        Assert.Contains("\"Component\": \"price-omnium-loader\"", config, StringComparison.Ordinal);
        Assert.DoesNotContain(artifacts.Files, f => f.Content.Contains("\"m3-extractor\"", StringComparison.Ordinal));
    }

    [Fact]
    public void GraphJson_WithQualifiedComponents_ShouldCarryTheDeclaredName()
    {
        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(Topology(), development: null));
        var extractor = json.RootElement.GetProperty("components")[0];

        // Assert
        Assert.Equal("price-m3-extractor", extractor.GetProperty("name").GetString());
        Assert.Equal("m3-extractor", extractor.GetProperty("declaredName").GetString());
    }

    [Fact]
    public void GraphJson_WithoutPrefix_ShouldOmitTheDeclaredName()
    {
        // Act
        using var json = JsonDocument.Parse(IntropyGenerate.GraphJson(Topology(qualify: false), development: null));
        var extractor = json.RootElement.GetProperty("components")[0];

        // Assert
        Assert.Equal("m3-extractor", extractor.GetProperty("name").GetString());
        Assert.False(extractor.TryGetProperty("declaredName", out _));
    }

    [Theory]
    [InlineData("m3-extractor")]
    [InlineData("price-m3-extractor")]
    public void Rerun_ByDeclaredOrQualifiedName_ShouldRecordTheQualifiedName(string name)
    {
        // Arrange
        var development = Development(Topology());
        development.Rerun(name).AfterEachRun(TimeSpan.FromSeconds(30));

        // Act
        var rerun = Assert.Single(development.Build().Reruns);

        // Assert
        Assert.Equal("price-m3-extractor", rerun.ComponentName);
    }

    [Fact]
    public void Rerun_ByBothNamesOfOneComponent_ShouldThrow()
    {
        // Arrange
        var development = Development(Topology());
        development.Rerun("m3-extractor").AfterEachRun(TimeSpan.FromSeconds(30));

        // Act
        var exception = Assert.Throws<DevelopmentValidationException>(() => development.Rerun("price-m3-extractor"));

        // Assert
        Assert.Contains("more than one re-run declaration", exception.Message, StringComparison.Ordinal);
    }
}
