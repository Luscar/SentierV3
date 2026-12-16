using Sentier.Modeles.Enumerations;
using Sentier.Persistance;

namespace Sentier;

/// <summary>Moteur passif : aucun état statique, aucun fil d'arrière-plan. Une instance du moteur par scope du client.</summary>
public sealed class MoteurSentier : IMoteurSentier
{
    /// <summary>Transition consignée dans l'historique quand un nœud est quitté par son échéance d'escalade.</summary>
    public const string TRANSITION_ECHEANCE = "echeance";

    /// <summary>Transition consignée dans l'historique quand un nœud est quitté par un repositionnement.</summary>
    public const string TRANSITION_REPOSITIONNEMENT = "repositionnement";

    /// <summary>Transition consignée dans l'historique quand une attente est quittée par une interruption.</summary>
    public const string TRANSITION_INTERRUPTION = "interruption";

    private static readonly ResultatSollicitation NON_TRAITEE = new(false, null);

    private readonly RegistreDefinitions registre;
    private readonly IResolveurSentier resolveur;
    private readonly IBassinTaches bassin;
    private readonly IEcouteurFinProcessus[] ecouteurs;
    private readonly OptionsSentier options;
    private readonly Depot depot;

    public MoteurSentier(
        RegistreDefinitions registre,
        IAccesBDSentier bd,
        IResolveurSentier resolveur,
        IBassinTaches bassin,
        IEnumerable<IEcouteurFinProcessus> ecouteurs,
        OptionsSentier options,
        TimeProvider? horloge = null)
    {
        this.registre = registre;
        this.resolveur = resolveur;
        this.bassin = bassin;
        this.ecouteurs = ecouteurs.ToArray();
        this.options = options;
        if (!options.HistoriqueActif)
        {
            var noeuds = registre.Definitions
                .SelectMany(d => d.ListeNoeuds.OfType<NoeudInteractif>()
                    .Where(n => n.Assignation?.Type == Assignation.Sorte.CompleteurDe)
                    .Select(n => $"{d.Cle}.{n.Id}"))
                .ToArray();
            if (noeuds.Length > 0)
                throw new SentierException(
                    $"L'assignation au compléteur d'un nœud lit l'historique, qui est désactivé (OptionsSentier.HistoriqueActif) : {string.Join(", ", noeuds)}.");
            var revisions = registre.Definitions
                .SelectMany(d => d.ListeNoeuds.OfType<NoeudInteractif>().Where(n => n.Revision).Select(n => $"{d.Cle}.{n.Id}"))
                .ToArray();
            if (revisions.Length > 0)
                throw new SentierException(
                    $"Une tâche de révision lit le logon de la tâche précédente dans l'historique, qui est désactivé (OptionsSentier.HistoriqueActif) : {string.Join(", ", revisions)}.");
        }
        depot = new Depot(bd, new NomsSentier(options), horloge ?? TimeProvider.System);
    }

    /// <summary>Ce qui vaut pour un appel : l'acteur, la garde de boucle et l'instance où l'exécution s'est arrêtée.</summary>
    private sealed class Appel(string acteur, bool assigner, int maximum, CancellationToken ct)
    {
        private int etapes;
        public string Acteur => acteur;
        public bool Assigner => assigner;
        public CancellationToken Ct => ct;
        public Instance? Feuille { get; set; }

        public void CompterEtape()
        {
            if (++etapes > maximum) throw new BoucleSansFinException(maximum);
        }
    }

    public async Task<EtatInstance> DemarrerAsync(DemandeDemarrage demande, CancellationToken cancellationToken = default)
    {
        var definition = registre.Obtenir(demande.CleDefinition);
        if (await depot.ChargerTeteAsync(demande.CleCorrelation, cancellationToken) is not null)
            throw new CleCorrelationDejaUtiliseeException(demande.CleCorrelation);

        var variables = new Variables();
        variables.Appliquer(demande.Variables);
        var instance = new Instance
        {
            IdAffaire = demande.IdAffaire,
            CleCorrelation = demande.CleCorrelation,
            CleDefinition = definition.Cle,
            NoeudCourant = definition.Debut,
            Variables = variables,
            ActeurDemarrage = demande.Acteur,
            DateDemarrage = depot.Maintenant,
        };
        try
        {
            await depot.InsererAsync(instance, cancellationToken);
        }
        catch (Exception erreur) when (erreur is not OperationCanceledException)
        {
            // Deux démarrages simultanés : l'index unique de la base refuse le second. Si la clé est maintenant
            // prise, c'est la cause ; sinon l'erreur d'origine est relancée telle quelle.
            if (await CleEstPriseAsync(demande.CleCorrelation, cancellationToken))
                throw new CleCorrelationDejaUtiliseeException(demande.CleCorrelation, erreur);
            throw;
        }

        var appel = new Appel(demande.Acteur, demande.AssignerPremiereTache, options.NombreMaxEtapes, cancellationToken);
        await AvancerAsync(appel, instance, definition.Debut);
        return await EtatAsync(appel);
    }

    private async Task<bool> CleEstPriseAsync(string cleCorrelation, CancellationToken ct)
    {
        try
        {
            return await depot.ChargerTeteAsync(cleCorrelation, ct) is not null;
        }
        catch (Exception erreur) when (erreur is not OperationCanceledException)
        {
            return false; // la connexion ne répond plus : l'erreur d'origine est plus utile
        }
    }

    public async Task<EtatInstance> CompleterTacheAsync(long refTache, string acteur, string? transition = null,
        IReadOnlyDictionary<string, object?>? variables = null, CancellationToken cancellationToken = default)
    {
        var instance = await depot.ChargerParTacheAsync(refTache, cancellationToken) ?? throw new TacheIntrouvableException(refTache);
        var noeud = (NoeudInteractif)NoeudAttendu(instance);
        var cible = transition is null
            ? noeud.Suivant ?? throw new TransitionObligatoireException(noeud.Id, noeud.Transitions.Keys)
            : noeud.Transitions.TryGetValue(transition, out var nommee) ? nommee : throw new TransitionInconnueException(noeud.Id, transition);

        var appel = new Appel(acteur, false, options.NombreMaxEtapes, cancellationToken);
        instance.Variables.Appliquer(variables);
        instance.NoExecution++; // la complétion est une exécution distincte de la création : « après » ne reprend pas le numéro d'« avant »
        if (noeud.Apres is not null) await ExecuterAsync(appel, instance, noeud.Id, noeud.Apres);
        await QuitterAttenteAsync(appel, instance, noeud, transition);
        await PoursuivreAsync(appel, instance, cible);
        return await EtatAsync(appel);
    }

    public async Task<ResultatSollicitation> SignalerAsync(string cleCorrelation, string signal, string acteur,
        string? transition = null, IReadOnlyDictionary<string, object?>? variables = null, string? cleDefinition = null, CancellationToken cancellationToken = default)
    {
        var enCours = await depot.ChargerEnCoursAsync(cleCorrelation, cancellationToken);
        var feuille = enCours.FirstOrDefault(i => i.Attente == TypeAttente.SIGNAL);
        return feuille is null
            ? NON_TRAITEE
            : await RecevoirSignalAsync(feuille, signal, acteur, transition, variables, cleDefinition, cancellationToken);
    }

    public async Task<IReadOnlyList<EtatInstance>> DiffuserSignalAsync(string signal, string acteur, string? transition = null,
        IReadOnlyDictionary<string, object?>? variables = null, string? cleDefinition = null, CancellationToken cancellationToken = default)
    {
        var etats = new List<EtatInstance>();
        foreach (var instance in await depot.EnAttenteSignalAsync(cleDefinition, cancellationToken))
        {
            var resultat = await RecevoirSignalAsync(instance, signal, acteur, transition, variables, cleDefinition, cancellationToken);
            if (resultat.Etat is not null) etats.Add(resultat.Etat);
        }
        return etats;
    }

    public async Task<IReadOnlyList<EtatInstance>> SignalerGroupeAsync(string groupeCorrelation, string signal, string acteur,
        string? transition = null, IReadOnlyDictionary<string, object?>? variables = null, string? cleDefinition = null, CancellationToken cancellationToken = default)
    {
        var etats = new List<EtatInstance>();
        foreach (var instance in await depot.AbonneesAuGroupeAsync(groupeCorrelation, cancellationToken))
        {
            var resultat = await RecevoirSignalAsync(instance, signal, acteur, transition, variables, cleDefinition, cancellationToken);
            if (resultat.Etat is not null) etats.Add(resultat.Etat);
        }
        return etats;
    }

    private async Task<ResultatSollicitation> RecevoirSignalAsync(Instance instance, string signal, string acteur,
        string? transition, IReadOnlyDictionary<string, object?>? variables, string? cleDefinition, CancellationToken ct)
    {
        if (cleDefinition is not null && cleDefinition != instance.CleDefinition) return NON_TRAITEE;
        if (NoeudAttendu(instance) is not NoeudAttenteSignal noeud || !noeud.Signaux.TryGetValue(signal, out var cible)) return NON_TRAITEE;
        if (transition is not null)
            cible = noeud.Transitions.TryGetValue(transition, out var nommee) ? nommee : throw new TransitionInconnueException(noeud.Id, transition);

        var appel = new Appel(acteur, false, options.NombreMaxEtapes, ct);
        instance.Variables.Appliquer(variables);
        await QuitterAttenteAsync(appel, instance, noeud, transition ?? signal);
        await PoursuivreAsync(appel, instance, cible ?? noeud.Suivant!);
        return new ResultatSollicitation(true, await EtatAsync(appel));
    }

    public async Task<IReadOnlyList<Echeance>> ListerEcheancesDuesAsync(DateTime instant, CancellationToken cancellationToken = default)
        => (await depot.EcheancesDuesAsync(instant, cancellationToken))
            .Select(i => new Echeance(i.Id, i.CleCorrelation, i.CleDefinition, i.NoeudCourant, i.DateEcheance!.Value))
            .ToArray();

    public async Task<ResultatSollicitation> DeclencherEcheanceAsync(long idInstance, string acteur, CancellationToken cancellationToken = default)
    {
        var instance = await depot.ChargerAsync(idInstance, cancellationToken);
        if (instance is not { EnCours: true, DateEcheance: { } date } || date > depot.Maintenant) return NON_TRAITEE;

        var noeud = NoeudAttendu(instance);
        var appel = new Appel(acteur, false, options.NombreMaxEtapes, cancellationToken);
        if (instance.Attente == TypeAttente.TEMPS)
        {
            await QuitterAttenteAsync(appel, instance, noeud, null);
            await PoursuivreAsync(appel, instance, noeud.Suivant!);
            return new ResultatSollicitation(true, await EtatAsync(appel));
        }

        if (noeud.EscaladeDuNoeud is not { } escalade)
        {
            // La définition n'a plus d'échéance sur ce nœud : l'instance continue d'attendre, sans échéance.
            instance.DateEcheance = null;
            await depot.MettreAJourAsync(instance, cancellationToken);
            return NON_TRAITEE;
        }

        // Escalade : la tâche ouverte est annulée, sans son action « après ».
        if (instance.RefTache is { } refTache) await bassin.AnnulerTacheAsync(refTache, acteur, cancellationToken);
        await QuitterAttenteAsync(appel, instance, noeud, TRANSITION_ECHEANCE);
        await PoursuivreAsync(appel, instance, escalade.Noeud);
        return new ResultatSollicitation(true, await EtatAsync(appel));
    }

    public async Task<ResultatSollicitation> InterrompreAttenteAsync(string cleCorrelation, string acteur, string? noeud = null,
        IReadOnlyDictionary<string, object?>? variables = null, bool assignerProchaineTache = false, CancellationToken cancellationToken = default)
    {
        var instance = (await depot.ChargerEnCoursAsync(cleCorrelation, cancellationToken))
            .FirstOrDefault(i => i.Attente == TypeAttente.SIGNAL || i.Attente == TypeAttente.TEMPS);
        if (instance is null) return NON_TRAITEE;

        var attente = NoeudAttendu(instance);
        if (noeud is not null && noeud != attente.Id) return NON_TRAITEE;

        var appel = new Appel(acteur, assignerProchaineTache, options.NombreMaxEtapes, cancellationToken);
        instance.Variables.Appliquer(variables);
        await QuitterAttenteAsync(appel, instance, attente, TRANSITION_INTERRUPTION);
        await PoursuivreAsync(appel, instance, attente.Interruption ?? attente.Suivant!);
        return new ResultatSollicitation(true, await EtatAsync(appel));
    }

    public async Task<EtatInstance?> AnnulerAsync(string cleCorrelation, string acteur, CancellationToken cancellationToken = default)
    {
        var appel = new Appel(acteur, false, options.NombreMaxEtapes, cancellationToken);
        // De la feuille vers la tête : la tâche ouverte est annulée avant ses parents.
        foreach (var instance in await depot.ChargerEnCoursAsync(cleCorrelation, cancellationToken))
        {
            if (instance.Attente == TypeAttente.TACHE && instance.RefTache is { } refTache)
                await bassin.AnnulerTacheAsync(refTache, acteur, cancellationToken);
            await HistoriserAsync(appel, instance, instance.NoeudCourant, "ANNULATION", null);
            instance.CesserAttente();
            instance.Statut = StatutInstance.ANNULEE;
            instance.DateFin = depot.Maintenant;
            await depot.MettreAJourAsync(instance, cancellationToken);
            await SignalerFinAsync(instance, acteur, cancellationToken);
        }
        return await ObtenirEtatAsync(cleCorrelation, cancellationToken);
    }

    public async Task<EtatInstance?> ObtenirEtatAsync(string cleCorrelation, CancellationToken cancellationToken = default)
    {
        var tete = await depot.ChargerTeteAsync(cleCorrelation, cancellationToken);
        if (tete is null) return null;
        if (!tete.EnCours || tete.Attente != TypeAttente.SOUS_PROCESSUS) return Etat(tete, tete);

        var enCours = await depot.ChargerEnCoursAsync(cleCorrelation, cancellationToken);
        return Etat(tete, enCours.FirstOrDefault(i => i.Attente != TypeAttente.SOUS_PROCESSUS) ?? tete);
    }

    /// <summary>Opération de support, exposée par <see cref="ISuiviSentier.RepositionnerAsync"/>.</summary>
    internal async Task<EtatInstance> RepositionnerAsync(string cleCorrelation, string noeud, string acteur, IReadOnlyDictionary<string, object?>? variables,
        CancellationToken ct)
    {
        // L'instance active est celle qui porte le nœud en attente : la feuille de l'arbre.
        var instance = (await depot.ChargerEnCoursAsync(cleCorrelation, ct)).FirstOrDefault(i => i.Attente != TypeAttente.SOUS_PROCESSUS)
            ?? throw new SentierException($"Aucune instance en cours pour la clé de corrélation « {cleCorrelation} ».");
        var cible = registre.Obtenir(instance.CleDefinition).Noeud(noeud);

        var appel = new Appel(acteur, false, options.NombreMaxEtapes, ct);
        if (instance.RefTache is { } refTache) await bassin.AnnulerTacheAsync(refTache, acteur, ct);
        // Le nœud quitté peut ne plus exister dans la définition : on le consigne tel qu'il est en base.
        await HistoriserAsync(appel, instance, instance.NoeudCourant, "SORTIE", TRANSITION_REPOSITIONNEMENT);
        instance.CesserAttente();
        instance.Variables.Appliquer(variables);
        await PoursuivreAsync(appel, instance, cible.Id);
        return await EtatAsync(appel);
    }

    /// <summary>Exécute les nœuds de l'instance à partir de <paramref name="depart"/>, jusqu'à une attente ou une fin.</summary>
    private async Task AvancerAsync(Appel appel, Instance instance, string depart)
    {
        var definition = registre.Obtenir(instance.CleDefinition);
        var courant = depart;
        while (true)
        {
            appel.CompterEtape();
            instance.NoExecution++;
            var noeud = definition.Noeud(courant);
            instance.NoeudCourant = noeud.Id;
            await HistoriserAsync(appel, instance, noeud.Id, "ENTREE", null);

            switch (noeud)
            {
                case NoeudSysteme systeme:
                    await ExecuterAsync(appel, instance, noeud.Id, systeme.Commande);
                    await HistoriserAsync(appel, instance, noeud.Id, "SORTIE", null);
                    courant = systeme.Suivant!;
                    break;

                case NoeudDecision decision:
                    var resultat = await DeciderAsync(appel, instance, decision);
                    await HistoriserAsync(appel, instance, noeud.Id, "SORTIE", resultat?.ToString());
                    courant = decision.Choisir(resultat);
                    break;

                case NoeudInteractif interactif:
                    if (interactif.Avant is not null) await ExecuterAsync(appel, instance, noeud.Id, interactif.Avant);
                    var tete = await TeteAsync(appel, instance);
                    instance.RefTache = await bassin.CreerTacheAsync(
                        new DemandeTache(interactif.CodeTache, interactif.CodeRole, instance.Id, tete.Id, instance.IdAffaire,
                            instance.CleCorrelation, instance.CleDefinition, noeud.Id, appel.Acteur,
                            tete.ActeurDemarrage, await AssigneAsync(appel, instance, tete, interactif),
                            interactif.Revision,
                            interactif.Revision ? await LogonTachePrecedenteAsync(appel, instance) : null), appel.Ct);
                    instance.DateEcheance = interactif.Escalade?.Calculer(depot.Maintenant, instance.Variables, noeud.Id);
                    await AttendreAsync(appel, instance, TypeAttente.TACHE);
                    return;

                case NoeudAttenteSignal signal:
                    if (signal.Groupe is { } groupe)
                    {
                        instance.GroupeSignal = groupe(instance.Variables);
                        if (string.IsNullOrWhiteSpace(instance.GroupeSignal))
                            throw new SentierException($"Nœud « {noeud.Id} » : le groupe de corrélation est vide ; sa variable n'a pas été écrite.");
                    }
                    instance.DateEcheance = signal.Escalade?.Calculer(depot.Maintenant, instance.Variables, noeud.Id);
                    await AttendreAsync(appel, instance, TypeAttente.SIGNAL);
                    return;

                case NoeudAttenteTemps temps:
                    instance.DateEcheance = await EcheanceAsync(appel, instance, temps);
                    await AttendreAsync(appel, instance, TypeAttente.TEMPS);
                    return;

                case NoeudSousProcessus sousProcessus:
                    await AttendreAsync(appel, instance, TypeAttente.SOUS_PROCESSUS);
                    var enfant = await DemarrerEnfantAsync(appel, instance, sousProcessus);
                    if (enfant.Statut != StatutInstance.TERMINEE) return; // l'enfant attend : le parent aussi
                    courant = await ReprendreParentAsync(appel, instance, sousProcessus, enfant);
                    break;

                case NoeudFin fin:
                    instance.Statut = StatutInstance.TERMINEE;
                    instance.NomFin = fin.NomFin;
                    instance.DateFin = depot.Maintenant;
                    await depot.MettreAJourAsync(instance, appel.Ct);
                    await SignalerFinAsync(instance, appel.Acteur, appel.Ct);
                    appel.Feuille = instance;
                    return;
            }
        }
    }

    /// <summary>Avance l'instance puis, chaque fois qu'un sous-processus se termine, reprend son parent.</summary>
    private async Task PoursuivreAsync(Appel appel, Instance instance, string depart)
    {
        await AvancerAsync(appel, instance, depart);
        while (instance.Statut == StatutInstance.TERMINEE && instance.IdParent is { } idParent)
        {
            var parent = await depot.ChargerAsync(idParent, appel.Ct)
                ?? throw new SentierException($"L'instance parente {idParent} est introuvable.");
            var noeud = (NoeudSousProcessus)NoeudAttendu(parent);
            var suite = await ReprendreParentAsync(appel, parent, noeud, instance);
            instance = parent;
            await AvancerAsync(appel, instance, suite);
        }
    }

    /// <summary>
    /// Logon à qui assigner la tâche du nœud : l'acteur si l'appel le demande (démarrage ou interruption avec
    /// assignation), sinon celui que désigne la règle du nœud ; nul pour la file du rôle.
    /// </summary>
    private async Task<string?> AssigneAsync(Appel appel, Instance instance, Instance tete, NoeudInteractif noeud)
    {
        if (appel.Assigner) return appel.Acteur;
        var logon = noeud.Assignation?.Type switch
        {
            Assignation.Sorte.Acteur => appel.Acteur,
            Assignation.Sorte.Createur => tete.ActeurDemarrage,
            Assignation.Sorte.Variable => instance.Variables.Lire(noeud.Assignation.LogonVariable!),
            Assignation.Sorte.CompleteurDe => await depot.DernierCompleteurAsync(
                instance.CleCorrelation, instance.CleDefinition, noeud.Assignation.Noeud!, appel.Ct),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(logon) ? null : logon;
    }

    /// <summary>
    /// Dernier acteur qui a complété une tâche dans l'arbre du processus : la dernière sortie d'un nœud interactif qui
    /// n'est ni une échéance ni un repositionnement. Un nœud qui n'existe plus dans sa définition est ignoré.
    /// </summary>
    private async Task<string?> LogonTachePrecedenteAsync(Appel appel, Instance instance)
    {
        var historique = await depot.HistoriqueAsync(instance.CleCorrelation, appel.Ct);
        for (var i = historique.Count - 1; i >= 0; i--)
        {
            var ligne = historique[i];
            if (ligne.Evenement != "SORTIE" || ligne.Transition is TRANSITION_ECHEANCE or TRANSITION_REPOSITIONNEMENT) continue;
            if (string.IsNullOrWhiteSpace(ligne.Acteur)) continue;
            var definition = registre.Trouver(ligne.CleDefinition);
            if (definition?.Resoudre(ligne.Noeud) is { } id && definition.Noeud(id) is NoeudInteractif) return ligne.Acteur;
        }
        return null;
    }

    /// <summary>Instance de tête du processus (identifiant et logon de création), même pour une tâche d'un sous-processus.</summary>
    private async Task<Instance> TeteAsync(Appel appel, Instance instance)
    {
        if (instance.IdParent is null) return instance;
        return await depot.ChargerTeteAsync(instance.CleCorrelation, appel.Ct) ?? instance;
    }

    private async Task<Instance> DemarrerEnfantAsync(Appel appel, Instance parent, NoeudSousProcessus noeud)
    {
        var definition = registre.Obtenir(noeud.CleDefinition);
        var enfant = new Instance
        {
            IdAffaire = parent.IdAffaire,
            CleCorrelation = parent.CleCorrelation,
            CleDefinition = definition.Cle,
            IdParent = parent.Id,
            NoeudCourant = definition.Debut,
            Variables = parent.Variables.Copier(), // entrées : l'enfant reçoit les variables du parent
            ActeurDemarrage = appel.Acteur,
            DateDemarrage = depot.Maintenant,
        };
        await depot.InsererAsync(enfant, appel.Ct);
        await AvancerAsync(appel, enfant, definition.Debut);
        return enfant;
    }

    private async Task<string> ReprendreParentAsync(Appel appel, Instance parent, NoeudSousProcessus noeud, Instance enfant)
    {
        parent.Variables.Fusionner(enfant.Variables); // sorties : les variables de l'enfant reviennent au parent
        await QuitterAttenteAsync(appel, parent, noeud, enfant.NomFin);
        return enfant.NomFin is not null && noeud.Sorties.TryGetValue(enfant.NomFin, out var cible) ? cible : noeud.Suivant!;
    }

    private async Task AttendreAsync(Appel appel, Instance instance, TypeAttente attente)
    {
        instance.Attente = attente;
        await depot.MettreAJourAsync(instance, appel.Ct);
        appel.Feuille = instance;
    }

    private Task QuitterAttenteAsync(Appel appel, Instance instance, Noeud noeud, string? transition)
    {
        instance.CesserAttente();
        return HistoriserAsync(appel, instance, noeud.Id, "SORTIE", transition);
    }

    /// <summary>
    /// Nœud où l'instance est arrêtée. Si le nœud a été retiré ou renommé, l'instance est replacée sur le nœud
    /// de la correspondance, qui doit être un point d'attente de même nature.
    /// </summary>
    private Noeud NoeudAttendu(Instance instance)
    {
        var definition = registre.Obtenir(instance.CleDefinition);
        var id = definition.Resoudre(instance.NoeudCourant) ?? throw new NoeudInconnuException(instance.CleDefinition, instance.NoeudCourant);
        var noeud = definition.Noeud(id);
        if (noeud.Attente != instance.Attente)
            throw new SentierException(
                $"L'instance {instance.Id} attend « {instance.Attente} » sur « {instance.NoeudCourant} », mais le nœud « {id} » de la définition n'est pas de cette nature.");
        instance.NoeudCourant = id;
        return noeud;
    }

    private Task ExecuterAsync(Appel appel, Instance instance, string noeud, AppelHandler commande)
    {
        var handler = (ICommande)resolveur.Resoudre(commande.Type);
        return handler.ExecuterAsync(new ContexteCommande
        {
            IdInstance = instance.Id,
            IdAffaire = instance.IdAffaire,
            CleCorrelation = instance.CleCorrelation,
            CleDefinition = instance.CleDefinition,
            Noeud = noeud,
            NoExecution = instance.NoExecution,
            Acteur = appel.Acteur,
            Variables = instance.Variables,
            Parametres = commande.Resoudre(instance.Variables),
        }, appel.Ct);
    }

    private Task<object?> DeciderAsync(Appel appel, Instance instance, NoeudDecision decision)
        => decision.Requete is { } requete
            ? InterrogerAsync(appel, instance, decision.Id, requete)
            : Task.FromResult(decision.LectureVariable!(instance.Variables));

    private async Task<DateTime> EcheanceAsync(Appel appel, Instance instance, NoeudAttenteTemps temps)
    {
        if (temps.Duree is { } duree) return depot.Maintenant + duree;
        if (temps.Requete is { } requete) return (DateTime)(await InterrogerAsync(appel, instance, temps.Id, requete))!;
        if (!instance.Variables.Contient(temps.Date!))
            throw new SentierException($"Nœud « {temps.Id} » : la variable « {temps.Date} » de l'échéance n'a pas été écrite.");
        return instance.Variables.Lire(temps.Date!);
    }

    private Task<object?> InterrogerAsync(Appel appel, Instance instance, string noeud, AppelHandler requete)
        => requete.InvocateurRequete!(resolveur.Resoudre(requete.Type), new ContexteRequete
        {
            IdInstance = instance.Id,
            IdAffaire = instance.IdAffaire,
            CleCorrelation = instance.CleCorrelation,
            CleDefinition = instance.CleDefinition,
            Noeud = noeud,
            NoExecution = instance.NoExecution,
            Acteur = appel.Acteur,
            Variables = instance.Variables,
            Parametres = requete.Resoudre(instance.Variables),
        }, appel.Ct);

    private Task HistoriserAsync(Appel appel, Instance instance, string noeud, string evenement, string? transition)
        => options.HistoriqueActif
            ? depot.HistoriserAsync(instance, noeud, evenement, transition, appel.Acteur, appel.Ct)
            : Task.CompletedTask;

    private async Task SignalerFinAsync(Instance instance, string acteur, CancellationToken ct)
    {
        var fin = new FinProcessus(instance.Id, instance.IdParent, instance.IdAffaire, instance.CleCorrelation,
            instance.CleDefinition, instance.Statut, instance.NomFin, acteur);
        foreach (var ecouteur in ecouteurs) await ecouteur.SurFinAsync(fin, ct);
    }

    private async Task<EtatInstance> EtatAsync(Appel appel)
    {
        var feuille = appel.Feuille!;
        var tete = feuille.IdParent is null
            ? feuille
            : await depot.ChargerTeteAsync(feuille.CleCorrelation, appel.Ct)
                ?? throw new SentierException($"L'instance de tête de « {feuille.CleCorrelation} » est introuvable.");
        return Etat(tete, feuille);
    }

    private EtatInstance Etat(Instance tete, Instance feuille)
    {
        var definition = registre.Obtenir(feuille.CleDefinition);
        var noeud = definition.Resoudre(feuille.NoeudCourant) is { } id ? definition.Noeud(id) : null;
        return new EtatInstance
        {
            IdInstance = tete.Id,
            IdAffaire = tete.IdAffaire,
            CleCorrelation = tete.CleCorrelation,
            CleDefinition = tete.CleDefinition,
            Statut = tete.Statut,
            NomFin = tete.NomFin,
            IdInstanceActive = feuille.Id,
            CleDefinitionActive = feuille.CleDefinition,
            NoeudCourant = noeud?.Id ?? feuille.NoeudCourant,
            TypeAttente = feuille.Attente,
            CodeTache = feuille.Attente == TypeAttente.TACHE ? (noeud as NoeudInteractif)?.CodeTache : null,
            RefTache = feuille.RefTache,
            DateEcheance = feuille.DateEcheance,
            GroupeSignal = feuille.GroupeSignal,
            SignauxAttendus = feuille.Attente == TypeAttente.SIGNAL && noeud is NoeudAttenteSignal attente ? attente.Signaux.Keys.ToArray() : [],
            Variables = feuille.Variables.Copier(),
        };
    }
}
