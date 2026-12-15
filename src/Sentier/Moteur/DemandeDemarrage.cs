namespace Sentier;

public sealed record DemandeDemarrage(string CleDefinition, long IdAffaire, string CleCorrelation, string Acteur)
{
    /// <summary>Variables initiales, par nom ; chaque valeur est versée dans les variables de l'instance.</summary>
    public IReadOnlyDictionary<string, object?>? Variables { get; init; }

    /// <summary>
    /// La tâche créée par cet appel, s'il en crée une, est assignée à l'acteur (<see cref="DemandeTache.AssignerA"/>),
    /// quelle que soit la règle d'assignation du nœud. Le bassin reste maître de l'assignation.
    /// </summary>
    public bool AssignerPremiereTache { get; init; }
}
