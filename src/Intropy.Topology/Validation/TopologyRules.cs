using Intropy.Topology.Model;

namespace Intropy.Topology.Validation;

/// <summary>Runs every topology rule and collects the diagnostics.</summary>
internal static class TopologyRules
{
    private static readonly IModelRule[] ModelRules =
    [
        new Rules.DuplicateComponentNameRule(),
        new Rules.QualifiedComponentNameRule(),
        new Rules.EmptySystemRule(),
        new Rules.MissingRequiredOutputRule(),
        new Rules.MissingRequiredSubscriptionRule(),
        new Rules.MissingRequiredPortRule(),
        new Rules.MissingRequiredEndpointRule(),
        new Rules.UnconsumedTopicRule(),
        new Rules.UnproducedTopicRule(),
        new Rules.UnhandledChannelMessagesRule(),
        new Rules.NoEdgesRule(),
        new Rules.PubSubPortNameCollisionRule(),
        new Rules.ServiceAppIdCollisionRule(),
        new Rules.EndpointNameCollisionRule(),
        new Rules.CursorStoreNameCollisionRule(),
    ];

    private static readonly IDeclarationRule[] DeclarationRules =
    [
        new Rules.MessageChannelConflictRule(),
        new Rules.MessageContractConflictRule(),
        new Rules.MessageSchemaConflictRule(),
        new Rules.PortKindConflictRule(),
    ];

    public static IReadOnlyList<TopologyDiagnostic> Run(SystemBuilder builder, SystemTopology topology)
    {
        return
        [
            .. ModelRules.SelectMany(rule => rule.Evaluate(topology)),
            .. DeclarationRules.SelectMany(rule => rule.Evaluate(builder)),
        ];
    }
}
