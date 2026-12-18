using Intropy.Topology.Model;

namespace Intropy.Topology.Validation.Rules;

/// <summary>
/// Block kinds with a required output must declare it — extractors and gateways must publish.
/// The block builders prevent illegal calls but cannot force missing ones. A loader's
/// destination may stay a private local component, so a loader without a <c>To</c> call
/// is legal.
/// </summary>
internal sealed class MissingRequiredOutputRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        foreach (var component in topology.Components)
        {
            var missing = component.Kind switch
            {
                ComponentKind.Extractor when component.Publishes.Count == 0 =>
                    "Extractor components must publish to at least one topic; add a Publishes call.",
                ComponentKind.Gateway when component.Publishes.Count == 0 =>
                    "Gateway components must publish to at least one topic; add a Publishes call.",
                _ => null,
            };

            if (missing is not null)
            {
                yield return new TopologyDiagnostic(DiagnosticSeverity.Error, missing, component.Name);
            }
        }
    }
}

/// <summary>
/// A loader must subscribe to a channel. The declaration site already rejects a second
/// subscription and any handled message off the subscription's one channel, so what remains
/// for Build-time validation is the loader that never calls <c>Subscribes</c> at all. A
/// loader's destination may stay a private local component, so a missing <c>To</c> is legal.
/// </summary>
internal sealed class MissingRequiredSubscriptionRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        foreach (var component in topology.Components)
        {
            var message = component.Kind switch
            {
                ComponentKind.Loader when component.Subscribes.Count == 0 =>
                    "Loader components must subscribe to a channel; add a Subscribes call.",
                _ => null,
            };

            if (message is not null)
            {
                yield return new TopologyDiagnostic(DiagnosticSeverity.Error, message, component.Name);
            }
        }
    }
}

/// <summary>
/// A transactional integration must declare both port directions: at least one
/// <c>From</c> (the receive side reads a source) and at least one <c>To</c> (the send
/// side writes a destination). Several ports per direction are legal — a run may
/// touch several sources or destinations — so the rule checks presence, not count.
/// The builder exposes both methods but cannot force the calls.
/// </summary>
internal sealed class MissingRequiredPortRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        foreach (var component in topology.Components)
        {
            if (component.Kind is not ComponentKind.TransactionalIntegration)
            {
                continue;
            }

            if (!component.Ports.Any(c => c.Direction is PortDirection.In))
            {
                yield return new TopologyDiagnostic(
                    DiagnosticSeverity.Error,
                    "Transactional integration components must read from at least one port; add a From call.",
                    component.Name);
            }

            if (!component.Ports.Any(c => c.Direction is PortDirection.Out))
            {
                yield return new TopologyDiagnostic(
                    DiagnosticSeverity.Error,
                    "Transactional integration components must write to at least one port; add a To call.",
                    component.Name);
            }
        }
    }
}

/// <summary>
/// A gateway must serve at least one endpoint: without one, nothing can reach it. The builder
/// exposes <c>Exposes</c> but cannot force the call.
/// </summary>
internal sealed class MissingRequiredEndpointRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        foreach (var component in topology.Components
            .Where(c => c.Kind is ComponentKind.Gateway && (c.Endpoints is null || c.Endpoints.Count == 0)))
        {
            yield return new TopologyDiagnostic(
                DiagnosticSeverity.Error,
                "Gateway components must expose at least one endpoint; add an Exposes call.",
                component.Name);
        }
    }
}

/// <summary>
/// Every published topic should have a subscriber. A message published into the
/// system with no consumer is a broken contract, not a fan-out reserve — but the
/// consumer may simply not exist yet, so the rule warns and local runs proceed.
/// Deployment validation is where an unconsumed topic becomes an error. A topic that
/// carries only registry messages is exempt: its subscribers may belong to another system,
/// which this topology cannot see.
/// </summary>
internal sealed class UnconsumedTopicRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        var registryMessages = RegistryMessages.NamesIn(topology);
        foreach (var topic in topology.Topics.Where(t => t.Subscribers.Count == 0 && !RegistryMessages.AreAllOf(t, registryMessages)))
        {
            yield return new TopologyDiagnostic(
                DiagnosticSeverity.Warning,
                $"The topic '{topic.TopicName}' on pubsub '{topic.PubSubName}' is published but no component subscribes to it.",
                topic.TopicName);
        }
    }
}

/// <summary>
/// Every subscribed topic should have a publisher. A subscription nothing publishes
/// to will never receive a message — but the publisher may simply not exist yet,
/// so the rule warns and local runs proceed. Deployment validation is where an
/// unproduced topic becomes an error. A topic that carries only registry messages is
/// exempt: its publisher may belong to another system, which this topology cannot see.
/// </summary>
internal sealed class UnproducedTopicRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        var registryMessages = RegistryMessages.NamesIn(topology);
        foreach (var topic in topology.Topics.Where(t => t.Publishers.Count == 0 && !RegistryMessages.AreAllOf(t, registryMessages)))
        {
            yield return new TopologyDiagnostic(
                DiagnosticSeverity.Warning,
                $"The topic '{topic.TopicName}' on pubsub '{topic.PubSubName}' is subscribed to but no component publishes it.",
                topic.TopicName);
        }
    }
}

/// <summary>
/// The registry messages of a topology: the ones pinned to a schema version. Their other side
/// may live in another system, so one-sidedness says nothing about them.
/// </summary>
file static class RegistryMessages
{
    public static HashSet<string> NamesIn(SystemTopology topology) =>
        topology.MessageGroups
            .SelectMany(group => group.Messages)
            .Where(message => message.Schema is not null)
            .Select(message => message.Name)
            .ToHashSet(StringComparer.Ordinal);

    // A topic that also carries a system-internal message keeps its warning: that message's
    // missing side is this system's to declare.
    public static bool AreAllOf(TopicResource topic, HashSet<string> registryMessages) =>
        topic.Messages.Count > 0 && topic.Messages.All(registryMessages.Contains);
}
