namespace Sentier;

/// <summary>Rendu des définitions, sans accès à la base. Une seule instance pour l'application, comme le registre.</summary>
public sealed class VisualisationSentier(RegistreDefinitions registre, OptionsSentier options) : IVisualisationSentier
{
    public IReadOnlyList<string> ClesDefinitions => registre.Definitions.Select(d => d.Cle).ToArray();

    public string DiagrammeDefinition(string cleDefinition, OrientationDiagramme orientation = OrientationDiagramme.Horizontale)
        => DiagrammeMermaid.Definition(registre.Obtenir(cleDefinition), orientation);

    public string PageDefinition(string cleDefinition) => PageHtml.Definition(registre.Obtenir(cleDefinition), options.UrlMermaid);
}
