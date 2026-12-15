using System.Globalization;
using System.Text;

namespace Sentier;

/// <summary>Rend une définition en flowchart Mermaid. Les nœuds reçoivent un identifiant neutre ; le leur est dans le libellé.</summary>
internal static class DiagrammeMermaid
{
    private const string STYLES = """
            classDef visite fill:#e6f4ea,stroke:#34a853,color:#000
            classDef courant fill:#fde293,stroke:#e37400,stroke-width:3px,color:#000
        """;

    private static string Entete(OrientationDiagramme orientation) => orientation == OrientationDiagramme.Horizontale ? "LR" : "TD";

    public static string Definition(DefinitionProcessus definition, OrientationDiagramme orientation)
    {
        var sortie = new StringBuilder($"flowchart {Entete(orientation)}\n");
        Ecrire(sortie, definition, "n", "    ", null, new HashSet<string>());
        return sortie.ToString();
    }

    /// <param name="arbre">De la tête à la feuille : chaque instance, sa définition et les nœuds qu'elle a traversés.</param>
    public static string Instance(
        IReadOnlyList<(string Titre, DefinitionProcessus Definition, string? Courant, IReadOnlySet<string> Visites)> arbre,
        OrientationDiagramme orientation)
    {
        var sortie = new StringBuilder($"flowchart {Entete(orientation)}\n");
        for (var i = 0; i < arbre.Count; i++)
        {
            var (titre, definition, courant, visites) = arbre[i];
            sortie.Append($"    subgraph i{i}[\"{Texte(titre)}\"]\n");
            sortie.Append($"        direction {Entete(orientation)}\n");
            Ecrire(sortie, definition, $"i{i}n", "        ", courant, visites);
            sortie.Append("    end\n");
        }
        sortie.Append(STYLES).Append('\n');
        return sortie.ToString();
    }

    private static void Ecrire(StringBuilder sortie, DefinitionProcessus definition, string prefixe, string retrait,
        string? courant, IReadOnlySet<string> visites)
    {
        var noeuds = definition.ListeNoeuds;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < noeuds.Count; i++) ids[noeuds[i].Id] = $"{prefixe}{i}";

        foreach (var noeud in noeuds)
        {
            var classe = noeud.Id == courant ? ":::courant" : visites.Contains(noeud.Id) ? ":::visite" : "";
            sortie.Append($"{retrait}{ids[noeud.Id]}{Forme(noeud)}{classe}\n");
        }

        foreach (var noeud in noeuds)
            foreach (var (libelle, cible, pointille) in Sorties(noeud))
            {
                var fleche = pointille ? "-.->" : "-->";
                var etiquette = libelle is null ? "" : $"|\"{Texte(libelle)}\"|";
                sortie.Append($"{retrait}{ids[noeud.Id]} {fleche}{etiquette} {ids[cible]}\n");
            }
    }

    /// <summary>
    /// Forme du nœud et son identifiant. Commande, requête, tâche et définition appelée sont dans la table des nœuds ;
    /// seuls le délai d'une attente et le nom d'une fin, qui changent la lecture du chemin, sont ajoutés.
    /// </summary>
    private static string Forme(Noeud noeud) => noeud switch
    {
        NoeudDecision => $"{{\"{Libelle(noeud, null)}\"}}",
        NoeudInteractif => $"[/\"{Libelle(noeud, null)}\"/]",
        NoeudAttenteSignal => $"([\"{Libelle(noeud, null)}\"])",
        NoeudAttenteTemps temps => $"{{{{\"{Libelle(noeud, temps.Duree is { } duree ? Duree(duree) : null)}\"}}}}",
        NoeudSousProcessus => $"[[\"{Libelle(noeud, null)}\"]]",
        NoeudFin fin => $"(((\"{Libelle(noeud, fin.NomFin)}\")))",
        _ => $"[\"{Libelle(noeud, null)}\"]",
    };

    /// <summary>Sorties d'un nœud : libellé de la flèche, nœud visé, et pointillé pour une escalade ou une interruption.</summary>
    internal static IEnumerable<(string? Libelle, string Cible, bool Pointille)> Sorties(Noeud noeud)
    {
        switch (noeud)
        {
            case NoeudDecision decision:
                foreach (var (valeur, cible) in decision.Branches)
                    yield return (Convert.ToString(valeur, CultureInfo.InvariantCulture), cible, false);
                yield return ("sinon", decision.Sinon!, false);
                yield break;

            case NoeudAttenteSignal signal:
                foreach (var (nom, cible) in signal.Signaux) yield return (nom, cible ?? signal.Suivant!, false);
                foreach (var (nom, cible) in signal.Transitions) yield return (nom, cible, false);
                break;

            case NoeudInteractif interactif:
                yield return (null, interactif.Suivant!, false);
                foreach (var (nom, cible) in interactif.Transitions) yield return (nom, cible, false);
                break;

            case NoeudSousProcessus sousProcessus:
                yield return (null, sousProcessus.Suivant!, false);
                foreach (var (nom, cible) in sousProcessus.Sorties) yield return (nom, cible, false);
                break;

            case NoeudFin:
                yield break;

            default:
                yield return (null, noeud.Suivant!, false);
                break;
        }

        if (noeud.EscaladeDuNoeud is { } escalade)
            yield return ($"échéance {(escalade.Duree is { } duree ? Duree(duree) : escalade.Date!.ToString())}", escalade.Noeud, true);
        if (noeud.Interruption is { } interruption) yield return ("interruption", interruption, true);
    }

    /// <summary>L'identifiant du nœud, puis son détail sur une seconde ligne s'il dit autre chose.</summary>
    private static string Libelle(Noeud noeud, string? detail)
        => detail is null || string.Equals(detail, noeud.Id, StringComparison.OrdinalIgnoreCase)
            ? Texte(noeud.Id)
            : $"{Texte(noeud.Id)}<br/>{Texte(detail)}";

    internal static string Duree(TimeSpan duree)
        => duree.Ticks % TimeSpan.TicksPerDay == 0 ? $"{duree.Days} j"
            : duree.Ticks % TimeSpan.TicksPerHour == 0 ? $"{(long)duree.TotalHours} h"
            : duree.ToString("c", CultureInfo.InvariantCulture);

    /// <summary>Texte sûr entre guillemets dans Mermaid.</summary>
    private static string Texte(string texte)
        => texte.Replace("&", "#amp;").Replace("\"", "#quot;").Replace("<", "#lt;").Replace(">", "#gt;");
}
