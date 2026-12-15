namespace Sentier.Tests;

public class AssignationTests
{
    [Fact]
    public async Task Retour_en_correction_apres_refus_va_au_correcteur()
    {
        using var banc = new Banc(new Correction());
        var moteur = banc.Moteur;

        // Premier passage en correction : personne ne l'a encore complétée, la tâche va à la file du rôle.
        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("Correction", 1, "c", "alice"));
        Assert.Equal("correction", etat.NoeudCourant);
        Assert.Null(banc.Bassin.Creees[^1].AssignerA);

        // L'autorisation n'a pas de règle : file du rôle.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("autorisation", etat.NoeudCourant);
        Assert.Null(banc.Bassin.Creees[^1].AssignerA);

        // Refus : retour en correction, assignée au correcteur et non à celui qui refuse.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "carol", "refuser");
        Assert.Equal("correction", etat.NoeudCourant);
        Assert.Equal("bob", banc.Bassin.Creees[^1].AssignerA);
        Assert.Equal("carol", banc.Bassin.Creees[^1].Acteur);

        // Une sortie par échéance n'est pas une complétion : la tâche recréée va encore au correcteur.
        banc.Horloge.Maintenant = banc.Horloge.Maintenant.AddDays(6);
        etat = (await moteur.DeclencherEcheanceAsync(etat.IdInstance, "sys")).Etat!;
        Assert.Equal("correction", etat.NoeudCourant);
        Assert.Equal("bob", banc.Bassin.Creees[^1].AssignerA);

        // Un autre correcteur complète : c'est lui, le dernier, qui reçoit le prochain retour.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "dave");
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "carol", "refuser");
        Assert.Equal("dave", banc.Bassin.Creees[^1].AssignerA);
    }

    [Fact]
    public async Task Interruption_avec_assignation_donne_la_tache_suivante_a_l_acteur()
    {
        using var banc = new Banc(new Reprise());
        var moteur = banc.Moteur;

        await moteur.DemarrerAsync(new DemandeDemarrage("Reprise", 1, "r1", "alice"));
        var resultat = await moteur.InterrompreAttenteAsync("r1", "gestionnaire", assignerProchaineTache: true);
        Assert.Equal("traitement", resultat.Etat!.NoeudCourant);
        Assert.Equal("gestionnaire", banc.Bassin.Creees[^1].AssignerA);

        // Sans l'option, la file du rôle.
        await moteur.DemarrerAsync(new DemandeDemarrage("Reprise", 1, "r2", "alice"));
        await moteur.InterrompreAttenteAsync("r2", "gestionnaire");
        Assert.Null(banc.Bassin.Creees[^1].AssignerA);
    }

    [Fact]
    public async Task Regles_acteur_createur_et_variable()
    {
        using var banc = new Banc(new Regles());
        var moteur = banc.Moteur;

        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("Regles", 1, "g", "alice")
        {
            Variables = new Dictionary<string, object?> { [Regles.RESPONSABLE.Nom] = "zoe" },
        });
        Assert.Equal("par-acteur", etat.NoeudCourant);
        Assert.Equal("alice", banc.Bassin.Creees[^1].AssignerA);

        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("par-createur", etat.NoeudCourant);
        Assert.Equal("alice", banc.Bassin.Creees[^1].AssignerA);

        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("par-variable", etat.NoeudCourant);
        Assert.Equal("zoe", banc.Bassin.Creees[^1].AssignerA);
    }

    [Fact]
    public async Task Variable_vide_donne_la_file_du_role_et_l_option_d_appel_l_emporte()
    {
        using var banc = new Banc(new Regles());
        var moteur = banc.Moteur;

        // L'option du démarrage l'emporte sur la règle du nœud.
        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("Regles", 1, "g", "alice") { AssignerPremiereTache = true });
        Assert.Equal("alice", banc.Bassin.Creees[^1].AssignerA);

        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("par-variable", etat.NoeudCourant);
        Assert.Null(banc.Bassin.Creees[^1].AssignerA);
    }

    [Fact]
    public void Completeur_d_un_noeud_qui_n_est_pas_interactif_est_refuse()
    {
        var erreur = Assert.Throws<DefinitionInvalideException>(() => DefinitionProcessus.Construire(new CompleteurInvalide()));
        Assert.Contains(erreur.Erreurs, e => e.Contains("« attente »") && e.Contains("compléteur"));
    }

    [Fact]
    public void Completeur_sans_historique_est_refuse_a_la_construction_du_moteur()
    {
        using var banc = new Banc(new Regles());
        banc.Options.HistoriqueActif = false;
        var erreur = Assert.Throws<SentierException>(() => banc.CreerMoteur(new Correction()));
        Assert.Contains("Correction.correction", erreur.Message);
    }

    private sealed class Correction : IDefinitionProcessus
    {
        public string Cle => "Correction";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("correction", "CORR", "CORRECTEUR", t => t
                .Assigner(Assignation.CompleteurDe("correction"))
                .Echeance(TimeSpan.FromDays(5), "correction"))
            .Interactif("autorisation", "AUTO", "AUTORISATEUR", t => t
                .Transition("autoriser", "autorisee")
                .Transition("refuser", "correction"))
            .Fin("autorisee");
    }

    private sealed class Reprise : IDefinitionProcessus
    {
        public string Cle => "Reprise";

        public void Definir(IProcessusBuilder p) => p
            .AttenteSignal("attente", "document-recu")
            .Interactif("traitement", "TRAIT", "AGENT")
            .Fin("traitee");
    }

    private sealed class Regles : IDefinitionProcessus
    {
        public static readonly Variable<string> RESPONSABLE = Variable.Texte("responsable");
        public string Cle => "Regles";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("par-acteur", "A", "ROLE", t => t.Assigner(Assignation.Acteur))
            .Interactif("par-createur", "B", "ROLE", t => t.Assigner(Assignation.Createur))
            .Interactif("par-variable", "C", "ROLE", t => t.Assigner(Assignation.Variable(RESPONSABLE)))
            .Fin("fin");
    }

    private sealed class CompleteurInvalide : IDefinitionProcessus
    {
        public string Cle => "CompleteurInvalide";

        public void Definir(IProcessusBuilder p) => p
            .AttenteSignal("attente", "s")
            .Interactif("tache", "T", "ROLE", t => t.Assigner(Assignation.CompleteurDe("attente")))
            .Fin("fin");
    }
}
