namespace Sentier;

/// <summary>Toutes les définitions de l'application, construites et validées une fois.</summary>
public sealed class RegistreDefinitions
{
    private readonly Dictionary<string, DefinitionProcessus> definitions = new(StringComparer.Ordinal);

    public RegistreDefinitions(IEnumerable<IDefinitionProcessus> definitions)
    {
        foreach (var definition in definitions)
        {
            var construite = DefinitionProcessus.Construire(definition);
            if (!this.definitions.TryAdd(construite.Cle, construite))
                throw new SentierException($"Deux définitions ont la clé « {construite.Cle} ».");
        }

        foreach (var definition in this.definitions.Values)
        {
            var inconnus = definition.ListeNoeuds.OfType<NoeudSousProcessus>()
                .Where(n => !this.definitions.ContainsKey(n.CleDefinition))
                .Select(n => $"Le nœud « {n.Id} » appelle le sous-processus « {n.CleDefinition} », qui n'existe pas.")
                .ToArray();
            if (inconnus.Length > 0) throw new DefinitionInvalideException(definition.Cle, inconnus);
        }
    }

    public IReadOnlyCollection<DefinitionProcessus> Definitions => definitions.Values;

    internal DefinitionProcessus? Trouver(string cle) => definitions.GetValueOrDefault(cle);

    public DefinitionProcessus Obtenir(string cle)
        => definitions.TryGetValue(cle, out var definition) ? definition : throw new DefinitionInconnueException(cle);
}
