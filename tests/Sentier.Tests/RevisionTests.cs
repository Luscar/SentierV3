namespace Sentier.Tests;

public class RevisionTests
{
    [Fact]
    public async Task L_indicateur_de_revision_et_le_logon_de_la_tache_precedente_sont_transmis_au_bassin()
    {
        using var banc = new Banc(new Revue());
        var moteur = banc.Moteur;

        // Nœud sans déclaration : pas une tâche de révision, pas de logon précédent.
        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("Revue", 1, "r", "alice"));
        Assert.Equal("saisie", etat.NoeudCourant);
        Assert.False(banc.Bassin.Creees[^1].Revision);
        Assert.Null(banc.Bassin.Creees[^1].LogonTachePrecedente);

        // Nœud déclaré avec Revision() : l'indicateur est vrai et porte celui qui a fait la saisie.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("revision", etat.NoeudCourant);
        Assert.True(banc.Bassin.Creees[^1].Revision);
        Assert.Equal("bob", banc.Bassin.Creees[^1].LogonTachePrecedente);

        // Une échéance qui ramène sur la révision n'est pas une complétion : toujours bob.
        banc.Horloge.Maintenant = banc.Horloge.Maintenant.AddDays(4);
        etat = (await moteur.DeclencherEcheanceAsync(etat.IdInstance, "sys")).Etat!;
        Assert.Equal("revision", etat.NoeudCourant);
        Assert.Equal("bob", banc.Bassin.Creees[^1].LogonTachePrecedente);

        // Refus, nouvelle saisie par dave : la révision suivante porte dave.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "carol", "refuser");
        Assert.Null(banc.Bassin.Creees[^1].LogonTachePrecedente);
        await moteur.CompleterTacheAsync(etat.RefTache!.Value, "dave");
        Assert.Equal("dave", banc.Bassin.Creees[^1].LogonTachePrecedente);
    }

    [Fact]
    public async Task Un_signal_entre_les_deux_taches_ne_remplace_pas_le_logon_de_la_tache_precedente()
    {
        using var banc = new Banc(new RevueApresSignal());
        var moteur = banc.Moteur;

        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("RevueApresSignal", 1, "s", "alice"));
        await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        await moteur.SignalerAsync("s", "pieces-recues", "sys");

        var tache = banc.Bassin.Creees[^1];
        Assert.Equal("REVI", tache.CodeTache);
        Assert.Equal("sys", tache.Acteur);
        Assert.Equal("bob", tache.LogonTachePrecedente);
    }

    [Fact]
    public async Task La_tache_d_un_sous_processus_compte_comme_tache_precedente()
    {
        using var banc = new Banc(new RevueParent(), new SaisieEnfant());
        var moteur = banc.Moteur;

        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("RevueParent", 1, "p", "alice"));
        Assert.Equal("saisie-enfant", etat.NoeudCourant);
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("revision", etat.NoeudCourant);
        Assert.Equal("bob", banc.Bassin.Creees[^1].LogonTachePrecedente);
    }

    [Fact]
    public async Task Revision_sans_tache_precedente_donne_un_logon_nul()
    {
        using var banc = new Banc(new RevisionSeule());
        await banc.Moteur.DemarrerAsync(new DemandeDemarrage("RevisionSeule", 1, "x", "alice"));
        Assert.True(banc.Bassin.Creees[^1].Revision);
        Assert.Null(banc.Bassin.Creees[^1].LogonTachePrecedente);
    }

    [Fact]
    public void Revision_sans_historique_est_refusee_a_la_construction_du_moteur()
    {
        using var banc = new Banc(new RevisionSeule());
        banc.Options.HistoriqueActif = false;
        var erreur = Assert.Throws<SentierException>(() => banc.CreerMoteur(new RevisionSeule()));
        Assert.Contains("RevisionSeule.revision", erreur.Message);
    }

    private sealed class Revue : IDefinitionProcessus
    {
        public string Cle => "Revue";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("saisie", "SAIS", "AGENT")
            .Interactif("revision", "REVI", "REVISEUR", t => t
                .Revision()
                .Transition("accepter", "revisee")
                .Transition("refuser", "saisie")
                .Echeance(TimeSpan.FromDays(3), "revision"))
            .Fin("revisee");
    }

    private sealed class RevueApresSignal : IDefinitionProcessus
    {
        public string Cle => "RevueApresSignal";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("saisie", "SAIS", "AGENT")
            .AttenteSignal("attente", "pieces-recues")
            .Interactif("revision", "REVI", "REVISEUR", t => t.Revision())
            .Fin("revisee");
    }

    private sealed class RevueParent : IDefinitionProcessus
    {
        public string Cle => "RevueParent";

        public void Definir(IProcessusBuilder p) => p
            .SousProcessus("saisie", "SaisieEnfant")
            .Interactif("revision", "REVI", "REVISEUR", t => t.Revision())
            .Fin("revisee");
    }

    private sealed class SaisieEnfant : IDefinitionProcessus
    {
        public string Cle => "SaisieEnfant";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("saisie-enfant", "SAIS", "AGENT")
            .Fin("saisie");
    }

    private sealed class RevisionSeule : IDefinitionProcessus
    {
        public string Cle => "RevisionSeule";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("revision", "REVI", "REVISEUR", t => t.Revision())
            .Fin("revisee");
    }
}
