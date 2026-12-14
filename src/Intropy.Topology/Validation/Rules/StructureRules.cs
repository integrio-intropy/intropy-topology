using Intropy.Topology.Model;

namespace Intropy.Topology.Validation.Rules;

/// <summary>Every component needs a unique name.</summary>
internal sealed class DuplicateComponentNameRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        var duplicates = topology.Components
            .GroupBy(c => c.Name, StringComparer.Ordinal)
            .Where(g => g.Count() > 1);

        foreach (var group in duplicates)
        {
            yield return new TopologyDiagnostic(
                DiagnosticSeverity.Error,
                $"The component name '{group.Key}' is declared {group.Count()} times; component names must be unique.",
                group.Key);
        }
    }
}

/// <summary>A system must declare at least one component.</summary>
internal sealed class EmptySystemRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        if (topology.Components.Count == 0)
        {
            yield return new TopologyDiagnostic(
                DiagnosticSeverity.Error,
                "The system declares no components.",
                topology.SystemName);
        }
    }
}

/// <summary>A qualified component name must still be a DNS-1123 label: it is the component's
/// Dapr app-id and Kubernetes resource name. The declared name and the prefix are each checked
/// where they are declared; only their join can be too long.</summary>
internal sealed class QualifiedComponentNameRule : IModelRule
{
    public IEnumerable<TopologyDiagnostic> Evaluate(SystemTopology topology)
    {
        foreach (var component in topology.Components.Where(c => c.DeclaredName is not null))
        {
            if (!NameRules.IsValidLabel(component.Name))
            {
                yield return new TopologyDiagnostic(
                    DiagnosticSeverity.Error,
                    $"The qualified name '{component.Name}' of component '{component.DeclaredName}' is not a DNS-1123 label of at most 63 characters; shorten the component's name or the system's prefix.",
                    component.Name);
            }
        }
    }
}
