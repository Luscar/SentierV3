using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sentier;

/// <summary>Rend une définition en flowchart Mermaid. Les nœuds reçoivent un identifiant neutre ; le leur est dans le libellé.</summary>
internal static class DiagrammeMermaid
{
    /// <summary>Couleurs des types de nœud : les mêmes que les puces de la table des nœuds.</summary>
    private const string TYPES = """
            classDef tSysteme fill:#dbeafe,stroke:#1d4ed8,color:#1d4ed8
            classDef tDecision fill:#fef3c7,stroke:#b45309,color:#b45309
            classDef tInteractif fill:#eef2ff,stroke:#4f46e5,color:#4f46e5
            classDef tSignal fill:#fce7f3,stroke:#be185d,color:#be185d
            classDef tTemps fill:#cffafe,stroke:#0e7490,color:#0e7490
            classDef tSous fill:#ede9fe,stroke:#6d28d9,color:#6d28d9
            classDef tFin fill:#fee2e2,stroke:#b91c1c,color:#b91c1c
        """;

    /// <summary>Parcours d'une instance : seule la bordure change, la couleur du type reste.</summary>
    private const string PARCOURS = """
            classDef visite stroke:#15803d,stroke-width:3px
            classDef courant stroke:#e37400,stroke-width:5px
        """;

    private static string Entete(OrientationDiagramme orientation) => orientation == OrientationDiagramme.Horizontale ? "LR" : "TD";

    /// <param name="deplier">
    /// Si fourni, chaque sous-processus dont il donne la définition est rendu en cadre contenant ses nœuds : les flèches
    /// qui l'atteignent vont à son premier nœud et chacune de ses fins mène à la sortie que le moteur prendrait.
    /// Une définition déjà ouverte plus haut (appel récursif) reste un simple nœud.
    /// </param>
    /// <param name="sousProcessus">Si fourni, reçoit l'identifiant Mermaid de chaque nœud ou cadre de sous-processus et la clé appelée.</param>
    public static string Definition(DefinitionProcessus definition, OrientationDiagramme orientation,
        Func<string, DefinitionProcessus?>? deplier = null, IDictionary<string, string>? sousProcessus = null)
    {
        var sortie = new StringBuilder($"flowchart {Entete(orientation)}\n");
        new Redacteur(sortie, Entete(orientation), deplier, sousProcessus)
            .Ecrire(definition, "n", "    ", null, new HashSet<string>(), true);
        sortie.Append(TYPES).Append('\n');
        return sortie.ToString();
    }

    /// <param name="arbre">De la tête à la feuille : chaque instance, sa définition et les nœuds qu'elle a traversés.</param>
    public static string Instance(
        IReadOnlyList<(string Titre, DefinitionProcessus Definition, string? Courant, IReadOnlySet<string> Visites)> arbre,
        OrientationDiagramme orientation)
    {
        var sortie = new StringBuilder($"flowchart {Entete(orientation)}\n");
        var redacteur = new Redacteur(sortie, Entete(orientation), null, null);
        for (var i = 0; i < arbre.Count; i++)
        {
            var (titre, definition, courant, visites) = arbre[i];
            sortie.Append($"    subgraph i{i}[\"{Texte(titre)}\"]\n");
            sortie.Append($"        direction {Entete(orientation)}\n");
            redacteur.Ecrire(definition, $"i{i}n", "        ", courant, visites, true);
            sortie.Append("    end\n");
        }
        sortie.Append(TYPES).Append('\n').Append(PARCOURS).Append('\n');
        // Après les types : la bordure du parcours l'emporte sur celle du type.
        if (redacteur.Visites.Count > 0) sortie.Append($"    class {string.Join(',', redacteur.Visites)} visite\n");
        if (redacteur.Courants.Count > 0) sortie.Append($"    class {string.Join(',', redacteur.Courants)} courant\n");
        return sortie.ToString();
    }

    private sealed class Redacteur(StringBuilder sortie, string direction,
        Func<string, DefinitionProcessus?>? deplier, IDictionary<string, string>? sousProcessus)
    {
        private static readonly IReadOnlySet<string> AUCUN = new HashSet<string>();
        private readonly HashSet<string> ouvertes = new(StringComparer.Ordinal);
        public List<string> Visites { get; } = [];
        public List<string> Courants { get; } = [];

        /// <param name="debut">Dessine le nœud de début, un disque plein sans texte, relié au premier nœud.</param>
        /// <returns>L'identifiant Mermaid du premier nœud, et celui de chaque fin avec son nom.</returns>
        public (string Entree, List<(string Id, string NomFin)> Fins) Ecrire(DefinitionProcessus definition, string prefixe,
            string retrait, string? courant, IReadOnlySet<string> visites, bool debut)
        {
            ouvertes.Add(definition.Cle);
            var noeuds = definition.ListeNoeuds;
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < noeuds.Count; i++) ids[noeuds[i].Id] = $"{prefixe}{i}";
            var deplies = new Dictionary<string, (string Entree, List<(string Id, string NomFin)> Fins)>(StringComparer.Ordinal);

            foreach (var noeud in noeuds)
            {
                var id = ids[noeud.Id];
                if (noeud is NoeudSousProcessus appel)
                {
                    sousProcessus?.TryAdd(id, appel.CleDefinition);
                    if (!ouvertes.Contains(appel.CleDefinition) && deplier?.Invoke(appel.CleDefinition) is { } enfant)
                    {
                        sortie.Append($"{retrait}subgraph {id}[\"{Texte(noeud.Id)} · {Texte(enfant.Cle)}\"]\n")
                            .Append($"{retrait}    direction {direction}\n");
                        deplies[noeud.Id] = Ecrire(enfant, $"{id}s", retrait + "    ", null, AUCUN, false);
                        sortie.Append($"{retrait}end\n");
                        continue;
                    }
                }
                if (noeud.Id == courant) Courants.Add(id);
                else if (visites.Contains(noeud.Id)) Visites.Add(id);
                sortie.Append($"{retrait}{id}{Forme(noeud)}{(Type(noeud) is { } type ? $":::{type}" : "")}\n");
            }

            string Entree(string noeud) => deplies.TryGetValue(noeud, out var d) ? d.Entree : ids[noeud];

            if (debut)
            {
                // Mermaid ignore classe et style sur cette forme : la page lui donne sa couleur.
                sortie.Append($"{retrait}{prefixe}d@{{ shape: sm-circ }}\n");
                Fleche(retrait, $"{prefixe}d", null, Entree(definition.Debut), false);
            }

            foreach (var noeud in noeuds)
            {
                var source = ids[noeud.Id];
                var sorties = Sorties(noeud);
                if (deplies.TryGetValue(noeud.Id, out var deplie))
                {
                    // Les fins de l'enfant mènent où le moteur irait ; échéance et interruption partent du cadre.
                    var appel = (NoeudSousProcessus)noeud;
                    foreach (var (fin, nomFin) in deplie.Fins)
                        Fleche(retrait, fin, null, Entree(appel.Sorties.TryGetValue(nomFin, out var cible) ? cible : appel.Suivant!), false);
                    sorties = sorties.Where(s => s.Pointille);
                }
                foreach (var (libelle, cible, pointille) in sorties) Fleche(retrait, source, libelle, Entree(cible), pointille);
            }

            ouvertes.Remove(definition.Cle);
            return (Entree(definition.Debut), noeuds.OfType<NoeudFin>().Select(f => (ids[f.Id], f.NomFin)).ToList());
        }

        private void Fleche(string retrait, string source, string? libelle, string cible, bool pointille)
        {
            var fleche = pointille ? "-.->" : "-->";
            var etiquette = libelle is null ? "" : $"|\"{Texte(libelle)}\"|";
            sortie.Append($"{retrait}{source} {fleche}{etiquette} {cible}\n");
        }
    }

    /// <summary>
    /// Forme du nœud et son identifiant. Commande, requête, tâche et définition appelée sont dans la table des nœuds ;
    /// le délai d'une attente, qui change la lecture du chemin, est ajouté. Une fin ne montre que son nom.
    /// </summary>
    private static string Forme(Noeud noeud) => noeud switch
    {
        NoeudDecision => $"{{\"{Lignes(Mots(noeud.Id))}\"}}",
        NoeudInteractif => $"[/\"{Libelle(noeud, null)}\"/]",
        NoeudAttenteSignal => $"([\"{Libelle(noeud, null)}\"])",
        NoeudAttenteTemps temps => $"{{{{\"{Libelle(noeud, temps.Duree is { } duree ? Duree(duree) : null)}\"}}}}",
        NoeudSousProcessus => $"[[\"{Libelle(noeud, null)}\"]]",
        NoeudFin fin => $"(((\"{Lignes(fin.NomFin)}\")))",
        _ => $"[\"{Libelle(noeud, null)}\"]",
    };

    /// <summary>Classe de couleur du type de nœud, comme la puce de la table des nœuds.</summary>
    private static string? Type(Noeud noeud) => noeud switch
    {
        NoeudSysteme => "tSysteme",
        NoeudDecision => "tDecision",
        NoeudInteractif => "tInteractif",
        NoeudAttenteSignal => "tSignal",
        NoeudAttenteTemps => "tTemps",
        NoeudSousProcessus => "tSous",
        NoeudFin => "tFin",
        _ => null,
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
                if (interactif.Suivant is not null) yield return (null, interactif.Suivant, false);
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

    /// <summary>L'identifiant du nœud coupé en mots, puis son détail sur une seconde ligne s'il dit autre chose.</summary>
    private static string Libelle(Noeud noeud, string? detail)
        => detail is null || string.Equals(detail, noeud.Id, StringComparison.OrdinalIgnoreCase)
            ? Texte(Mots(noeud.Id))
            : $"{Texte(Mots(noeud.Id))}<br/>{Texte(detail)}";

    /// <summary>Un nom de fin coupé aux espaces en lignes courtes : le cercle, dont le diamètre suit le libellé, reste petit.</summary>
    private static string Lignes(string texte)
    {
        var lignes = new List<string>();
        foreach (var mot in texte.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (lignes.Count > 0 && lignes[^1].Length + 1 + mot.Length <= 12) lignes[^1] += " " + mot;
            else lignes.Add(mot);
        return string.Join("<br/>", lignes.Select(Texte));
    }

    /// <summary>
    /// Un identifiant en camel case coupé en mots : ObtenirMontantDossier donne « Obtenir montant dossier ».
    /// Le premier mot et les sigles (PDF, TVA) gardent leur casse.
    /// </summary>
    internal static string Mots(string nom)
    {
        if (nom.IndexOf('`') is >= 0 and var arite) nom = nom[..arite];
        // Espace aux frontières du camel case seulement : tirets et soulignés restent tels quels.
        var coupe = Regex.Replace(nom, @"(?<=[\p{Ll}\d])(?=\p{Lu})|(?<=\p{Lu})(?=\p{Lu}\p{Ll})|(?<=\p{L})(?=\d)", " ");
        return string.Join(" ", coupe.Split(' ').Select((mot, i) =>
            i > 0 && mot.Length > 1 && char.IsUpper(mot[0]) && char.IsLower(mot[1]) ? char.ToLowerInvariant(mot[0]) + mot[1..] : mot));
    }

    internal static string Duree(TimeSpan duree)
        => duree.Ticks % TimeSpan.TicksPerDay == 0 ? $"{duree.Days} j"
            : duree.Ticks % TimeSpan.TicksPerHour == 0 ? $"{(long)duree.TotalHours} h"
            : duree.ToString("c", CultureInfo.InvariantCulture);

    /// <summary>Texte sûr entre guillemets dans Mermaid.</summary>
    private static string Texte(string texte)
        => texte.Replace("&", "#amp;").Replace("\"", "#quot;").Replace("<", "#lt;").Replace(">", "#gt;");
}
