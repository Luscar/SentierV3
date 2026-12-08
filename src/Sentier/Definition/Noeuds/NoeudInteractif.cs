using Sentier.Modeles.Enumerations;
namespace Sentier;

internal sealed class NoeudInteractif(string id, string codeTache, string codeRole) : Noeud(id)
{
    public string CodeTache { get; } = codeTache;
    public string CodeRole { get; } = codeRole;
    public AppelHandler? Avant { get; set; }
    public AppelHandler? Apres { get; set; }
    public Dictionary<string, string> Transitions { get; } = new(StringComparer.Ordinal);
    public Escalade? Escalade { get; set; }
    public Assignation? Assignation { get; set; }
    public bool Revision { get; set; }
    public override Escalade? EscaladeDuNoeud => Escalade;

    public override TypeAttente? Attente => TypeAttente.Tache;

    public override IEnumerable<string> Cibles => base.Cibles.Concat(Transitions.Values).Concat(Escalade is null ? [] : [Escalade.Noeud]);
}
