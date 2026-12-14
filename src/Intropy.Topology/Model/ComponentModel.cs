using System.Text.Json.Serialization;

namespace Intropy.Topology.Model;

/// <summary>
/// One component in the system: an integration block or a container service, together
/// with all of its edges. Everything about the workload shape (hosting model, activation,
/// ports, process lifetime) lives in the component's own scaffold, not in the topology.
/// </summary>
public sealed record ComponentModel
{
    /// <summary>The component's name (K8s resource name / Dapr app-id): the declared name,
    /// qualified as <c>&lt;prefix&gt;-&lt;declared name&gt;</c> when the system declares a prefix
    /// (<see cref="SystemBuilder.QualifyComponentsWith"/>). Every other name in the model that
    /// refers to a component — publishers, subscribers, port users, service consumers — is this
    /// one.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The name the component was declared with, when the system qualifies component names and
    /// <see cref="Name"/> therefore differs from it; <see langword="null"/> otherwise, and then
    /// omitted when serializing, so systems that do not qualify serialize unchanged. It names the
    /// component's folder by the run backend's convention and its resource in the local
    /// dashboard, and nothing deployed.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DeclaredName { get; init; }

    /// <summary>The component kind this component was declared as.</summary>
    public required ComponentKind Kind { get; init; }

    /// <summary>Topics the component subscribes to.</summary>
    public required IReadOnlyList<TopicSubscription> Subscribes { get; init; }

    /// <summary>Topics the component publishes to, by output port.</summary>
    public required IReadOnlyList<PublishEdge> Publishes { get; init; }

    /// <summary>Ports the component uses (explicit From/To usage).</summary>
    public required IReadOnlyList<PortEdge> Ports { get; init; }

    /// <summary>External platform-service app IDs the component invokes.</summary>
    public required IReadOnlyList<string> Uses { get; init; }

    /// <summary>
    /// The internal receive-to-send queue of a transactional integration, minted by the
    /// materializer; <see langword="null"/> for other kinds. This is workload shape, not an
    /// inter-component edge: nothing declares it, and it never appears in
    /// <see cref="SystemTopology.Topics"/>. It is minted here (not derived per backend) so
    /// every consumer — local generation, Aspire, deployment tooling — agrees on the name.
    /// </summary>
    public required InternalQueue? InternalQueue { get; init; }

    /// <summary>
    /// The endpoints a gateway serves, in declaration order; <see langword="null"/> for other
    /// kinds, and then omitted when serializing, so the models of systems without a gateway
    /// serialize unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EndpointEdge>? Endpoints { get; init; }

    /// <summary>
    /// The Dapr state store the component keeps its read cursors in, minted by the
    /// materializer as <c>&lt;component&gt;-cursors</c> when it reads an external port;
    /// <see langword="null"/> otherwise, and then omitted when serializing. One store per
    /// component: the framework keys each cursor record by component and port.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CursorStore { get; init; }

    /// <summary>The cursor store's name for <paramref name="componentName"/>.</summary>
    public static string CursorStoreNameFor(string componentName) => $"{componentName}-cursors";
}
