using Sentier.Modeles.Enumerations;
namespace Sentier;

internal sealed class NoeudAttenteTemps(string id) : Noeud(id)
{
    public TimeSpan? Duree { get; init; }
    public Variable<DateTime>? Date { get; init; }
    /// <summary>Requête <see cref="IRequete{DateTime}"/> qui fournit l'échéance.</summary>
    public AppelHandler? Requete { get; init; }

    public override TypeAttente? Attente => TypeAttente.Temps;
}
