using Sentier.Modeles.Enumerations;
using Sentier.Persistance;

namespace Sentier;

/// <summary>Suivi et exploitation, à part du pilotage. Une instance par scope du client, comme le moteur.</summary>
public sealed class SuiviSentier : ISuiviSentier
{
    private readonly RegistreDefinitions registre;
    private readonly Depot depot;
    private readonly MoteurSentier moteur;
    private readonly VisualisationSentier visualisation;

    /// <param name="moteur">Le moteur du même scope : le repositionnement exécute les nœuds par lui.</param>
    public SuiviSentier(RegistreDefinitions registre, IAccesBDSentier bd, OptionsSentier options, MoteurSentier moteur,
        TimeProvider? horloge = null)
    {
        this.registre = registre;
        this.moteur = moteur;
        visualisation = new VisualisationSentier(registre, options);
        depot = new Depot(bd, new NomsSentier(options), horloge ?? TimeProvider.System);
    }

    public async Task<IReadOnlyList<InstanceOrpheline>> VerifierInstancesAsync(CancellationToken cancellationToken = default)
    {
        var orphelines = new List<InstanceOrpheline>();
        foreach (var arret in await depot.ArretsAsync(cancellationToken))
            if (Examiner(arret) is { Raison: { } raison })
                await AjouterOrphelinesAsync(orphelines, arret, raison, cancellationToken);
        return orphelines;
    }

    public async Task<ResultatMigration> MigrerInstancesAsync(CancellationToken cancellationToken = default)
    {
        var migrations = new List<MigrationNoeud>();
        var orphelines = new List<InstanceOrpheline>();
        foreach (var arret in await depot.ArretsAsync(cancellationToken))
        {
            var (nouveau, raison) = Examiner(arret);
            if (raison is not null)
                await AjouterOrphelinesAsync(orphelines, arret, raison, cancellationToken);
            else if (nouveau != arret.NoeudCourant)
                migrations.Add(new MigrationNoeud(arret.CleDefinition, arret.NoeudCourant, nouveau!,
                    await depot.DeplacerAsync(arret, nouveau!, cancellationToken)));
        }
        return new ResultatMigration(migrations, orphelines);
    }

    public Task<EtatInstance> RepositionnerAsync(string cleCorrelation, string noeud, string acteur, IReadOnlyDictionary<string, object?>? variables = null,
        CancellationToken cancellationToken = default)
        => moteur.RepositionnerAsync(cleCorrelation, noeud, acteur, variables, cancellationToken);

    public async Task<IReadOnlyList<InstanceProcessus>> ListerInstancesAsync(string cleCorrelation, CancellationToken cancellationToken = default)
        => (await depot.ChargerArbreAsync(cleCorrelation, cancellationToken))
            .Select(i => new InstanceProcessus
            {
                IdInstance = i.Id,
                IdInstanceParent = i.IdParent,
                IdAffaire = i.IdAffaire,
                CleCorrelation = i.CleCorrelation,
                CleDefinition = i.CleDefinition,
                NoeudCourant = i.NoeudCourant,
                Statut = i.Statut,
                NomFin = i.NomFin,
                TypeAttente = i.Attente,
                RefTache = i.RefTache,
                DateEcheance = i.DateEcheance,
                GroupeSignal = i.GroupeSignal,
                ActeurDemarrage = i.ActeurDemarrage,
                DateDemarrage = i.DateDemarrage,
                DateFin = i.DateFin,
                Variables = i.Variables,
            })
            .ToArray();

    public async Task<IReadOnlyList<EvenementHistorique>> LireHistoriqueAsync(string cleCorrelation, CancellationToken cancellationToken = default)
        => (await depot.HistoriqueAsync(cleCorrelation, cancellationToken))
            .Select(l => new EvenementHistorique(l.IdInstance, l.CleDefinition, l.Noeud, l.Evenement, l.Transition, l.Acteur, l.DateEvenement))
            .ToArray();

    public async Task<string?> DiagrammeInstanceAsync(string cleCorrelation, OrientationDiagramme orientation = OrientationDiagramme.Horizontale,
        CancellationToken cancellationToken = default)
        => await ListerInstancesAsync(cleCorrelation, cancellationToken) is { Count: > 0 } instances
            ? visualisation.DiagrammeInstance(instances, await LireHistoriqueAsync(cleCorrelation, cancellationToken), orientation)
            : null;

    public async Task<string?> PageInstanceAsync(string cleCorrelation, CancellationToken cancellationToken = default)
        => await ListerInstancesAsync(cleCorrelation, cancellationToken) is { Count: > 0 } instances
            ? visualisation.PageInstance(instances, await LireHistoriqueAsync(cleCorrelation, cancellationToken))
            : null;

    /// <summary>Nœud de la définition où l'arrêt se résout, ou la raison pour laquelle les instances sont orphelines.</summary>
    private (string? Noeud, string? Raison) Examiner(LigneArret arret)
    {
        var definition = registre.Definitions.FirstOrDefault(d => d.Cle == arret.CleDefinition);
        if (definition is null) return (null, $"La définition « {arret.CleDefinition} » n'existe plus.");

        var id = definition.Resoudre(arret.NoeudCourant);
        if (id is null) return (null, $"Le nœud « {arret.NoeudCourant} » n'existe plus et n'a pas de correspondance.");

        var attendue = TypeAttente.DeNullable(arret.TypeAttente);
        var nature = definition.Noeud(id).Attente;
        return nature == attendue
            ? (id, null)
            : (null, $"L'instance attend « {attendue?.Libelle} », mais le nœud « {id} » est de nature « {nature?.Libelle ?? "sans attente"} ».");
    }

    private async Task AjouterOrphelinesAsync(List<InstanceOrpheline> orphelines, LigneArret arret, string raison, CancellationToken ct)
        => orphelines.AddRange((await depot.ArretesSurAsync(arret, ct))
            .Select(i => new InstanceOrpheline(i.Id, i.CleCorrelation, i.CleDefinition, i.NoeudCourant, raison)));
}
