namespace Sentier;

/// <summary>
/// Rendu des définitions : diagrammes Mermaid et pages HTML. Ne lit que le code des définitions, jamais la base :
/// aucune instance, aucune donnée. Enregistrée en singleton, utilisable hors de tout scope et de toute transaction,
/// par exemple pour produire la documentation à la compilation ou servir un écran de consultation.
/// </summary>
public interface IVisualisationSentier
{
    /// <summary>Clés des définitions enregistrées.</summary>
    IReadOnlyList<string> ClesDefinitions { get; }

    /// <summary>Diagramme Mermaid (flowchart) d'une définition, horizontal par défaut.</summary>
    string DiagrammeDefinition(string cleDefinition, OrientationDiagramme orientation = OrientationDiagramme.Horizontale);

    /// <summary>
    /// Page HTML autonome d'une définition : son diagramme Mermaid, ses nœuds avec leurs sorties et ses
    /// correspondances. Le navigateur charge Mermaid à l'adresse <see cref="OptionsSentier.UrlMermaid"/>.
    /// </summary>
    string PageDefinition(string cleDefinition);
}
