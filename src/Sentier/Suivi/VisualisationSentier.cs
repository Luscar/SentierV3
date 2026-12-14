namespace Sentier;

/// <summary>Rendu des processus, sans accès à la base. Une seule instance pour l'application, comme le registre.</summary>
public sealed class VisualisationSentier(RegistreDefinitions registre, OptionsSentier options) : IVisualisationSentier
{
    public IReadOnlyList<string> ClesDefinitions => registre.Definitions.Select(d => d.Cle).ToArray();

    public string DiagrammeDefinition(string cleDefinition, OrientationDiagramme orientation = OrientationDiagramme.Horizontale)
        => DiagrammeMermaid.Definition(registre.Obtenir(cleDefinition), orientation);

    public string PageDefinition(string cleDefinition) => PageHtml.Definition(registre.Obtenir(cleDefinition), options.UrlMermaid);

    public string DiagrammeInstance(IReadOnlyList<InstanceProcessus> instances, IReadOnlyList<EvenementHistorique>? historique = null,
        OrientationDiagramme orientation = OrientationDiagramme.Horizontale)
        => Diagramme(Arbre(instances), historique ?? [], orientation);

    public string PageInstance(IReadOnlyList<InstanceProcessus> instances, IReadOnlyList<EvenementHistorique>? historique = null)
    {
        var arbre = Arbre(instances);
        historique ??= [];
        return PageHtml.Instance(arbre, Diagramme(arbre, historique, OrientationDiagramme.Horizontale), historique, options.UrlMermaid);
    }

    /// <summary>De la tête à la feuille : la tête, puis ses sous-processus en cours si elle l'est aussi.</summary>
    private List<(InstanceProcessus Instance, DefinitionProcessus Definition, string? Courant)> Arbre(IReadOnlyList<InstanceProcessus> instances)
    {
        ArgumentNullException.ThrowIfNull(instances);
        var tete = instances.FirstOrDefault(i => i.EstTete)
            ?? throw new ArgumentException("La liste ne contient pas d'instance de tête (IdInstanceParent nul).", nameof(instances));

        var retenues = new List<InstanceProcessus> { tete };
        if (tete.EnCours)
            retenues.AddRange(instances.Where(i => !i.EstTete && i.EnCours).OrderBy(i => i.IdInstance));

        return retenues.Select(i =>
        {
            var definition = registre.Obtenir(i.CleDefinition);
            return (i, definition, definition.Resoudre(i.NoeudCourant));
        }).ToList();
    }

    private static string Diagramme(List<(InstanceProcessus Instance, DefinitionProcessus Definition, string? Courant)> arbre,
        IReadOnlyList<EvenementHistorique> historique, OrientationDiagramme orientation)
        => DiagrammeMermaid.Instance(arbre.Select(a => (
                $"{a.Definition.Cle} — instance {a.Instance.IdInstance} ({a.Instance.Statut.Libelle.ToLowerInvariant()})",
                a.Definition,
                a.Courant,
                (IReadOnlySet<string>)historique.Where(e => e.IdInstance == a.Instance.IdInstance)
                    .Select(e => e.Noeud).ToHashSet(StringComparer.Ordinal)))
            .ToList(), orientation);
}
