namespace Sentier;

/// <summary>
/// Rendu des processus : diagrammes Mermaid et pages HTML, des définitions comme des instances. Ne lit jamais la
/// base : une définition vient du code, une instance des données passées en paramètre (celles de
/// <see cref="ISuiviSentier.ListerInstancesAsync"/> et <see cref="ISuiviSentier.LireHistoriqueAsync"/>, ou
/// d'une autre source, un export par exemple). Enregistrée en singleton, utilisable hors de tout scope et de
/// toute transaction.
/// </summary>
public interface IVisualisationSentier
{
    /// <summary>Clés des définitions enregistrées.</summary>
    IReadOnlyList<string> ClesDefinitions { get; }

    /// <summary>Diagramme Mermaid (flowchart) d'une définition, horizontal par défaut.</summary>
    /// <param name="deplierSousProcessus">
    /// Chaque sous-processus est rendu en cadre contenant ses propres nœuds, à toute profondeur ; ses fins mènent
    /// aux sorties que le moteur prendrait. Un appel récursif reste un simple nœud.
    /// </param>
    string DiagrammeDefinition(string cleDefinition, OrientationDiagramme orientation = OrientationDiagramme.Horizontale,
        bool deplierSousProcessus = false);

    /// <summary>
    /// Page HTML autonome d'une définition : son diagramme Mermaid, ses nœuds avec leurs sorties, ses
    /// correspondances, et les définitions qui l'appellent. Un bouton déplie les sous-processus dans le diagramme ;
    /// un sous-processus mène à sa page selon <see cref="OptionsSentier.ModeleLienDefinition"/>. Le navigateur
    /// charge Mermaid à l'adresse <see cref="OptionsSentier.UrlMermaid"/>.
    /// </summary>
    string PageDefinition(string cleDefinition);

    /// <summary>
    /// Pages HTML de toutes les définitions enregistrées, par clé : à écrire dans un même dossier sous le nom
    /// <c>{clé}.html</c> pour que les liens entre elles fonctionnent (voir <see cref="OptionsSentier.ModeleLienDefinition"/>).
    /// </summary>
    IReadOnlyDictionary<string, string> PagesDefinitions();

    /// <summary>
    /// Diagramme Mermaid d'un arbre d'instances : la définition de la tête et celle de chaque sous-processus en
    /// cours, avec le nœud courant en évidence et les nœuds présents dans <paramref name="historique"/> colorés.
    /// </summary>
    /// <param name="instances">Les instances d'une clé de corrélation, tête comprise, dans n'importe quel ordre.</param>
    /// <param name="historique">Facultatif : sans lui, seul le nœud courant est en évidence.</param>
    /// <exception cref="ArgumentException">Aucune instance de tête dans <paramref name="instances"/>.</exception>
    string DiagrammeInstance(IReadOnlyList<InstanceProcessus> instances, IReadOnlyList<EvenementHistorique>? historique = null,
        OrientationDiagramme orientation = OrientationDiagramme.Horizontale);

    /// <summary>
    /// Page HTML autonome d'un arbre d'instances : son diagramme Mermaid, l'état de chaque instance, les variables
    /// et les nœuds de l'instance active, et l'historique s'il est fourni.
    /// </summary>
    /// <exception cref="ArgumentException">Aucune instance de tête dans <paramref name="instances"/>.</exception>
    string PageInstance(IReadOnlyList<InstanceProcessus> instances, IReadOnlyList<EvenementHistorique>? historique = null);
}
