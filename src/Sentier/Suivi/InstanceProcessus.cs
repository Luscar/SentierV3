using Sentier.Modeles.Enumerations;
namespace Sentier;

/// <summary>
/// Une instance de l'arbre d'une clé de corrélation : la tête (<see cref="IdInstanceParent"/> nul) ou un
/// sous-processus, en cours, terminé ou annulé.
/// </summary>
public sealed record InstanceProcessus
{
    public required long IdInstance { get; init; }
    /// <summary>Instance qui a lancé ce sous-processus ; nul pour la tête.</summary>
    public long? IdInstanceParent { get; init; }
    public required long IdAffaire { get; init; }
    public required string CleCorrelation { get; init; }
    public required string CleDefinition { get; init; }
    /// <summary>Nœud où l'instance est arrêtée, ou sa fin si elle est terminée.</summary>
    public required string NoeudCourant { get; init; }
    public required StatutInstance Statut { get; init; }
    public string? NomFin { get; init; }
    public bool EnCours => Statut == StatutInstance.EN_COURS;
    public bool EstTete => IdInstanceParent is null;
    public TypeAttente? TypeAttente { get; init; }
    public long? RefTache { get; init; }
    public DateTime? DateEcheance { get; init; }
    public string? GroupeSignal { get; init; }
    public required string ActeurDemarrage { get; init; }
    public required DateTime DateDemarrage { get; init; }
    public DateTime? DateFin { get; init; }
    public required Variables Variables { get; init; }
}
