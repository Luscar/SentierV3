using Sentier.Modeles.Enumerations;
namespace Sentier.Tests;

public class SuiviTests
{
    private static readonly IDefinitionProcessus[] SOUS_PROCESSUS = [new Identification(), new Comptabilisation()];

    [Fact]
    public async Task Verification_des_instances()
    {
        using var banc = new Banc();
        await banc.Moteur.DemarrerAsync(banc.Demande());
        Assert.Empty(await banc.CreerSuivi().VerifierInstancesAsync());

        // Nœud renommé sans correspondance.
        var orpheline = Assert.Single(await banc.CreerSuivi([new MoteurTests.Renommee(false), .. SOUS_PROCESSUS]).VerifierInstancesAsync());
        Assert.Equal("verification", orpheline.Noeud);
        Assert.Equal("cle-1", orpheline.CleCorrelation);
        Assert.Contains("n'a pas de correspondance", orpheline.Raison);

        // Correspondance vers un nœud d'une autre nature : la tâche attendue ne pourrait plus être complétée.
        orpheline = Assert.Single(await banc.CreerSuivi([new AutreNature(), .. SOUS_PROCESSUS]).VerifierInstancesAsync());
        Assert.Contains("« Tâche »", orpheline.Raison);
        Assert.Contains("« Signal »", orpheline.Raison);

        // Définition retirée.
        orpheline = Assert.Single(await banc.CreerSuivi(new Identification()).VerifierInstancesAsync());
        Assert.Contains("« DeclOrign » n'existe plus", orpheline.Raison);

        Assert.Empty(await banc.CreerSuivi([new MoteurTests.Renommee(true), .. SOUS_PROCESSUS]).VerifierInstancesAsync());
    }

    [Fact]
    public async Task Migration_des_instances()
    {
        using var banc = new Banc();
        var a = await banc.Moteur.DemarrerAsync(banc.Demande("a"));
        await banc.Moteur.DemarrerAsync(banc.Demande("b"));
        await banc.Moteur.DemarrerAsync(banc.Demande("c", 10m)); // arrêtée dans le sous-processus : rien à migrer

        // Les orphelines ne sont pas touchées.
        var resultat = await banc.CreerSuivi([new MoteurTests.Renommee(false), .. SOUS_PROCESSUS]).MigrerInstancesAsync();
        Assert.Empty(resultat.Migrations);
        Assert.Equal(3, resultat.Orphelines.Count); // a, b, et la tête de c arrêtée sur un nœud retiré

        resultat = await banc.CreerSuivi([new MoteurTests.Renommee(true), new Identification(), new Comptabilisation()]).MigrerInstancesAsync();
        var migration = Assert.Single(resultat.Migrations);
        Assert.Equal(new MigrationNoeud("DeclOrign", "verification", "controle", 2), migration);
        Assert.Equal(2, resultat.NombreInstancesMigrees);

        // La correspondance peut maintenant être retirée du code : les instances sont sur le nouveau nœud.
        var noeuds = await banc.Bd.QueryAsync<string>(
            "SELECT ID_NOEUD_COUR FROM AT_INSTC_PROCS_TAXE WHERE CLE_CORREL IN ('a', 'b') AND NO_SEQ_PARN_INSTC_PROCS IS NULL ORDER BY NO_SEQ_INSTC_PROCS");
        Assert.Equal(["controle", "controle"], noeuds);
        var sansCorrespondance = banc.CreerMoteur(new MoteurTests.Renommee(false), new Identification(), new Comptabilisation());
        var suite = await sansCorrespondance.CompleterTacheAsync(a.RefTache!.Value, "bob");
        Assert.Equal(StatutInstance.TERMINEE, suite.Statut);

        // Relancer la migration ne fait plus rien.
        resultat = await banc.CreerSuivi([new MoteurTests.Renommee(true), .. SOUS_PROCESSUS]).MigrerInstancesAsync();
        Assert.Empty(resultat.Migrations);
    }

    [Fact]
    public void Diagramme_d_une_definition()
    {
        // Aucune base : la visualisation ne lit que les définitions.
        var visualisation = new VisualisationSentier(
            new RegistreDefinitions([new DeclarationOriginale(), .. SOUS_PROCESSUS]), new OptionsSentier());
        Assert.Equal(["DeclOrign", "Identif", "Compta"], visualisation.ClesDefinitions);

        var diagramme = visualisation.DiagrammeDefinition("DeclOrign");
        Assert.StartsWith("flowchart LR", diagramme);
        Assert.StartsWith("flowchart TD", visualisation.DiagrammeDefinition("DeclOrign", OrientationDiagramme.Verticale));
        Assert.Contains("n0[\"valider\"]:::tSysteme", diagramme);
        Assert.Contains("n3{\"a-verifier\"}:::tDecision", diagramme);
        Assert.Contains("n4[/\"verification\"/]", diagramme);
        Assert.Contains("n5[[\"comptabilisation\"]]:::tSous", diagramme);
        Assert.Contains("n7{{\"delai-grace<br/>2 j\"}}", diagramme);
        Assert.Contains("n9(((\"doublon\")))", diagramme);
        Assert.Contains("    nd@{ shape: sm-circ }\n    nd --> n0\n", diagramme); // début, sans texte
        Assert.Contains("n3 -->|\"True\"| n4", diagramme);
        Assert.Contains("n3 -->|\"sinon\"| n5", diagramme);
        Assert.Contains("n4 -->|\"refusee\"| n0", diagramme);
        Assert.Contains("n6 -->|\"paiement-recu\"| n7", diagramme);
        Assert.Contains("n6 -->|\"paiement-refuse\"| n10", diagramme);
        Assert.Contains("classDef tSysteme fill:#dbeafe,stroke:#1d4ed8", diagramme);
        Assert.DoesNotContain("classDef courant", diagramme);
        Assert.Throws<DefinitionInconnueException>(() => visualisation.DiagrammeDefinition("absente"));
    }

    [Fact]
    public void Diagramme_sans_detail_redondant_pour_une_fin()
    {
        // Commande et définition appelée sont dans la table des nœuds ; une fin ne montre que son nom.
        var visualisation = new VisualisationSentier(
            new RegistreDefinitions([new DetailRedondant(), .. SOUS_PROCESSUS]), new OptionsSentier());
        var diagramme = visualisation.DiagrammeDefinition("Redondant");
        Assert.Contains("n0[\"Valider declaration\"]", diagramme);
        Assert.Contains("n1[[\"Compta\"]]", diagramme);
        Assert.Contains("n2(((\"fin\")))", diagramme);
        Assert.DoesNotContain("<br/>", diagramme);
    }

    [Fact]
    public void Diagramme_nom_de_fin_coupe_en_lignes_courtes()
    {
        var visualisation = new VisualisationSentier(new RegistreDefinitions([new FinLongue()]), new OptionsSentier());
        Assert.Contains("n1(((\"Document<br/>d'affaires<br/>analysé\")))", visualisation.DiagrammeDefinition("FinLongue"));
    }

    [Fact]
    public void Diagramme_aux_sous_processus_deplies()
    {
        var visualisation = new VisualisationSentier(
            new RegistreDefinitions([new DeclarationOriginale(), .. SOUS_PROCESSUS]), new OptionsSentier());
        Assert.DoesNotContain("subgraph", visualisation.DiagrammeDefinition("DeclOrign"));

        var diagramme = visualisation.DiagrammeDefinition("DeclOrign", deplierSousProcessus: true);
        Assert.Contains("    subgraph n2[\"identification · Identif\"]\n        direction LR\n        n2s0[\"identifier\"]:::tSysteme\n", diagramme);
        Assert.Contains("    subgraph n5[\"comptabilisation · Compta\"]\n", diagramme);
        Assert.Contains("        n5s0 --> n5s1\n", diagramme);
        // Les flèches vers le sous-processus entrent par son premier nœud ; sa fin mène à la suite du parent.
        Assert.Contains("    n1 --> n2s0\n", diagramme);
        Assert.Contains("    n2s1 --> n3\n", diagramme);
        Assert.Contains("    n3 -->|\"sinon\"| n5s0\n", diagramme);
        Assert.Contains("    n5s1 --> n6\n", diagramme);
        Assert.DoesNotContain(" n2\n", diagramme);
        // Seul le processus affiché a un début ; un sous-processus déplié est atteint par ses flèches.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(diagramme, "sm-circ"));
    }

    [Fact]
    public void Diagramme_deplie_sorties_nommees_et_recursion()
    {
        var visualisation = new VisualisationSentier(new RegistreDefinitions([new Appelant(), new Appele()]), new OptionsSentier());
        var diagramme = visualisation.DiagrammeDefinition("Appelant", deplierSousProcessus: true);

        // Chaque fin de l'appelé mène où le moteur irait : sa sortie nommée, sinon la suite.
        Assert.Contains("subgraph n0[\"appel · Appele\"]", diagramme);
        Assert.Contains("n0s1 --> n1\n", diagramme);  // fin « ok »
        Assert.Contains("n0s2 --> n2\n", diagramme);  // fin « refus » → fin-refus

        // L'appelé s'appelle lui-même : l'appel récursif reste un simple nœud.
        Assert.Contains("        n0s0[[\"encore\"]]:::tSous\n", diagramme);
        Assert.Contains("        n0s0 -->|\"refus\"| n0s2\n", diagramme);
        Assert.DoesNotContain("n0s0s", diagramme);
    }

    [Fact]
    public void Pages_de_definition_reliees()
    {
        var registre = new RegistreDefinitions([new DeclarationOriginale(), .. SOUS_PROCESSUS]);
        var pages = new VisualisationSentier(registre, new OptionsSentier()).PagesDefinitions();
        Assert.Equal(["Compta", "DeclOrign", "Identif"], pages.Keys.Order());

        var page = pages["DeclOrign"];
        Assert.Contains("data-deplier aria-pressed=\"false\">Déplier les sous-processus</button>", page);
        Assert.Contains("data-deplie=\"flowchart LR\n", page);
        Assert.Contains("subgraph n5[&quot;comptabilisation · Compta&quot;]", page);
        Assert.Contains("data-liens=\"{&quot;n2&quot;:&quot;Identif.html&quot;,&quot;n5&quot;:&quot;Compta.html&quot;}\"", page);
        Assert.Contains("<td>Définition <a class=\"lien\" href=\"Compta.html\"><code>Compta</code></a></td>", page);
        Assert.Contains("<dt>Appelé par</dt><dd><span class=\"compte\">Aucun</span></dd>", page);

        page = pages["Compta"];
        Assert.DoesNotContain("data-deplier aria-pressed", page);
        Assert.DoesNotContain("data-liens", page);
        Assert.Contains("<dt>Appelé par</dt><dd><a class=\"lien\" href=\"DeclOrign.html\"><code>DeclOrign</code></a></dd>", page);

        // Sans modèle de lien, les pages restent séparées ; le dépliage reste offert.
        page = new VisualisationSentier(registre, new OptionsSentier { ModeleLienDefinition = null }).PageDefinition("DeclOrign");
        Assert.DoesNotContain("data-liens", page);
        Assert.DoesNotContain("class=\"lien\"", page);
        Assert.Contains("data-deplier aria-pressed", page);
        Assert.Contains("<td>Définition Compta</td>", page);

        page = new VisualisationSentier(registre, new OptionsSentier { ModeleLienDefinition = "/processus?cle={0}" }).PageDefinition("DeclOrign");
        Assert.Contains("href=\"/processus?cle=Compta\"", page);
    }

    [Fact]
    public async Task Diagramme_d_une_instance()
    {
        using var banc = new Banc();
        var suivi = banc.CreerSuivi();
        Assert.Null(await suivi.DiagrammeInstanceAsync("absente"));

        // Arrêtée dans un sous-processus : la tête puis l'enfant, chacun avec son nœud courant.
        await banc.Moteur.DemarrerAsync(banc.Demande("x", 10m));
        var diagramme = await suivi.DiagrammeInstanceAsync("x");
        Assert.StartsWith("flowchart LR", diagramme);
        Assert.Contains("subgraph i0[\"DeclOrign — instance 1 (en cours)\"]\n        direction LR", diagramme);
        Assert.Contains("subgraph i1[\"Compta — instance 3 (en cours)\"]", diagramme);
        Assert.Contains("i0n0[\"valider\"]:::tSysteme\n", diagramme);
        Assert.Contains("        i0nd@{ shape: sm-circ }\n        i0nd --> i0n0\n", diagramme);
        Assert.Contains("        i1nd --> i1n0\n", diagramme);
        Assert.Contains("i0n5[[\"comptabilisation\"]]:::tSous\n", diagramme);
        Assert.Matches(@"\n    class (i0n\d+,)*i0n0(,i0n\d+)* visite\n", diagramme);
        Assert.DoesNotContain("i0n4,", diagramme); // jamais traversé
        Assert.Contains("\n    class i0n5,i1n0 courant\n", diagramme);
        Assert.Contains("classDef courant", diagramme);

        // Terminée : seule la tête, arrêtée sur sa fin.
        var etat = await banc.Moteur.DemarrerAsync(banc.Demande("y"));
        await banc.Moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob", "doublon");
        diagramme = await suivi.DiagrammeInstanceAsync("y");
        Assert.Contains("(terminée)", diagramme);
        Assert.Contains("i0n9(((\"doublon\"))):::tFin", diagramme);
        Assert.Contains("\n    class i0n9 courant\n", diagramme);
        Assert.DoesNotContain("subgraph i1", diagramme);
    }

    [Fact]
    public async Task Pages_html()
    {
        using var banc = new Banc();
        banc.Options.UrlMermaid = "https://intranet.exemple/mermaid.mjs";
        var page = banc.CreerVisualisation([new MoteurTests.Renommee(true), .. SOUS_PROCESSUS]).PageDefinition("DeclOrign");
        Assert.StartsWith("<!doctype html>", page);
        Assert.Contains("<title>Définition DeclOrign</title>", page);
        Assert.Contains("import mermaid from \"https://intranet.exemple/mermaid.mjs\"", page);
        // Le diagramme est encodé dans la page : le navigateur le rend à Mermaid tel quel.
        Assert.Contains("<pre class=\"mermaid\">\nflowchart LR\n", page);
        Assert.Contains("n0[/&quot;controle&quot;/]", page);
        Assert.Contains("<td><code>controle</code></td><td><span class=\"puce t-interactif\">Interactif</span></td><td>Tâche VERIF</td>", page);
        Assert.Contains("<td><code>verification</code></td><td><code>controle</code></td>", page); // correspondance

        var suivi = banc.CreerSuivi();
        Assert.Null(await suivi.PageInstanceAsync("absente"));
        await banc.Moteur.DemarrerAsync(banc.Demande("x<1>", 10m)); // arrêtée dans le sous-processus
        page = (await suivi.PageInstanceAsync("x<1>"))!;
        Assert.Contains("<title>Instance x&lt;1&gt;</title>", page);
        Assert.DoesNotContain("x<1>", page);
        Assert.Contains("<span class=\"puce point s-en_cours\">En cours</span>", page);
        Assert.Contains("<h2>Variables de l&#39;instance 3 <span class=\"compte\">", page);
        Assert.Contains("<td><code>langue</code></td><td><code>&quot;fr&quot;</code></td>", page);
        Assert.Contains("<h2>Nœuds de Compta <span class=\"compte\">", page);
        Assert.Contains("<tr class=\"courant\"><td><code>comptabiliser</code></td>", page);
        Assert.Contains("<li class=\"e-sortie\">", page);
        Assert.Contains("<code>a-verifier</code><span class=\"puce\">SORTIE</span><span class=\"fleche\">→</span><code>False</code>", page);
        Assert.Contains("class i0n5,i1n0 courant", page);
    }

    [Fact]
    public async Task Visualisation_d_une_instance_sans_base()
    {
        using var banc = new Banc();
        var suivi = banc.CreerSuivi();
        await banc.Moteur.DemarrerAsync(banc.Demande("x", 10m)); // arrêtée dans le sous-processus
        var instances = await suivi.ListerInstancesAsync("x");
        var historique = await suivi.LireHistoriqueAsync("x");

        // Les données lues une fois suffisent : le rendu ne touche plus la base.
        var visualisation = new VisualisationSentier(new RegistreDefinitions([new DeclarationOriginale(), .. SOUS_PROCESSUS]), banc.Options);
        Assert.Equal(await suivi.DiagrammeInstanceAsync("x"), visualisation.DiagrammeInstance(instances, historique));
        Assert.Equal(await suivi.PageInstanceAsync("x"), visualisation.PageInstance(instances, historique));

        // Dans n'importe quel ordre ; sans historique, seul le nœud courant est en évidence.
        var diagramme = visualisation.DiagrammeInstance([.. instances.Reverse()], orientation: OrientationDiagramme.Verticale);
        Assert.StartsWith("flowchart TD", diagramme);
        Assert.Contains("\n    class i0n5,i1n0 courant\n", diagramme);
        Assert.DoesNotContain(" visite\n", diagramme);
        Assert.Contains("Aucun événement", visualisation.PageInstance(instances));

        Assert.Throws<ArgumentException>(() => visualisation.PageInstance(instances.Where(i => !i.EstTete).ToArray()));
    }

    [Fact]
    public async Task Repositionnement_d_une_instance()
    {
        using var banc = new Banc();
        var suivi = banc.CreerSuivi();
        var etat = await banc.Moteur.DemarrerAsync(banc.Demande());
        var tache = etat.RefTache!.Value;
        banc.Journal.Lignes.Clear();

        // Vers un point d'attente plus loin : la tâche ouverte est annulée, sans action « après ».
        etat = await suivi.RepositionnerAsync("cle-1", "attente-paiement", "support");
        Assert.Equal("attente-paiement", etat.NoeudCourant);
        Assert.Equal(TypeAttente.SIGNAL, etat.TypeAttente);
        Assert.Null(etat.RefTache);
        Assert.Equal([tache], banc.Bassin.Annulees);
        Assert.Empty(banc.Journal.Lignes);
        await Assert.ThrowsAsync<TacheIntrouvableException>(() => banc.Moteur.CompleterTacheAsync(tache, "bob"));

        // Vers un nœud systémique : l'exécution reprend de là, jusqu'au prochain point d'attente.
        etat = await suivi.RepositionnerAsync("cle-1", "valider", "support",
            new Dictionary<string, object?> { [DeclarationOriginale.MONTANT.Nom] = 10m }); // variable corrigée : la décision saute la vérification
        Assert.Equal("comptabiliser", etat.NoeudCourant);
        Assert.Equal("Compta", etat.CleDefinitionActive);
        Assert.Equal("valider:42:support", banc.Journal.Lignes[0]);

        // L'instance active est le sous-processus : le nœud visé est cherché dans sa définition.
        await Assert.ThrowsAsync<NoeudInconnuException>(() => suivi.RepositionnerAsync("cle-1", "valider", "support"));
        etat = await suivi.RepositionnerAsync("cle-1", "comptabilisee", "support");
        Assert.Equal("attente-paiement", etat.NoeudCourant); // l'enfant terminé, le parent a repris

        await Assert.ThrowsAsync<SentierException>(() => suivi.RepositionnerAsync("absente", "valider", "support"));
        await banc.Moteur.AnnulerAsync("cle-1", "chef");
        await Assert.ThrowsAsync<SentierException>(() => suivi.RepositionnerAsync("cle-1", "valider", "support"));
    }

    [Fact]
    public async Task Repositionnement_d_une_instance_orpheline()
    {
        using var banc = new Banc();
        await banc.Moteur.DemarrerAsync(banc.Demande());

        // Le nœud « verification » n'existe plus et n'a pas de correspondance : le support replace l'instance.
        var suivi = banc.CreerSuivi([new MoteurTests.Renommee(false), .. SOUS_PROCESSUS]);
        Assert.Single(await suivi.VerifierInstancesAsync());
        var etat = await suivi.RepositionnerAsync("cle-1", "controle", "support");
        Assert.Equal("controle", etat.NoeudCourant);
        Assert.Empty(await suivi.VerifierInstancesAsync());
    }

    [Fact]
    public async Task Lecture_de_l_historique()
    {
        using var banc = new Banc();
        var suivi = banc.CreerSuivi();
        Assert.Empty(await suivi.LireHistoriqueAsync("x"));

        await banc.Moteur.DemarrerAsync(banc.Demande("x", 10m)); // arrêtée dans le sous-processus « Compta »
        await suivi.RepositionnerAsync("x", "comptabilisee", "support");
        await banc.Moteur.AnnulerAsync("x", "chef");

        var historique = await suivi.LireHistoriqueAsync("x");
        Assert.Equal(new EvenementHistorique(1, "DeclOrign", "valider", "ENTREE", null, "alice", banc.Horloge.Maintenant.DateTime), historique[0]);
        Assert.Equal(["DeclOrign", "Identif", "Compta"], historique.Select(e => e.CleDefinition).Distinct());
        Assert.Contains(historique, e => e is { Noeud: "a-verifier", Evenement: "SORTIE", Transition: "False" });
        Assert.Contains(historique, e => e is { Noeud: "comptabiliser", Evenement: "SORTIE", Transition: "repositionnement", Acteur: "support" });
        Assert.Equal(new { Noeud = "attente-paiement", Evenement = "ANNULATION", Acteur = (string?)"chef" },
            historique.Select(e => new { e.Noeud, e.Evenement, e.Acteur }).Last());
    }

    [Fact]
    public async Task Liste_des_instances_d_une_cle()
    {
        using var banc = new Banc();
        var suivi = banc.CreerSuivi();
        Assert.Empty(await suivi.ListerInstancesAsync("absente"));

        // Arrêtée dans « Compta » : la tête, « Identif » déjà terminé, puis « Compta » en cours.
        await banc.Moteur.DemarrerAsync(banc.Demande("x", 10m));
        await banc.Moteur.DemarrerAsync(banc.Demande("autre", 10m)); // une autre clé n'est pas listée
        var instances = await suivi.ListerInstancesAsync("x");

        Assert.Equal([1L, 2L, 3L], instances.Select(i => i.IdInstance));
        Assert.Equal(["DeclOrign", "Identif", "Compta"], instances.Select(i => i.CleDefinition));
        Assert.Equal([null, 1L, 1L], instances.Select(i => i.IdInstanceParent));
        Assert.All(instances, i => Assert.Equal("x", i.CleCorrelation));
        Assert.All(instances, i => Assert.Equal(42, i.IdAffaire));

        var (tete, identif, compta) = (instances[0], instances[1], instances[2]);
        Assert.True(tete.EstTete);
        Assert.Equal(StatutInstance.EN_COURS, tete.Statut);
        Assert.Equal("comptabilisation", tete.NoeudCourant);
        Assert.Equal(10m, tete.Variables.Lire(DeclarationOriginale.MONTANT));
        Assert.Equal("alice", tete.ActeurDemarrage);
        Assert.Equal(banc.Horloge.Maintenant.DateTime, tete.DateDemarrage);

        Assert.False(identif.EstTete);
        Assert.Equal(StatutInstance.TERMINEE, identif.Statut);
        Assert.Equal("identifiee", identif.NomFin);
        Assert.NotNull(identif.DateFin);

        Assert.True(compta.EnCours);
        Assert.Equal("comptabiliser", compta.NoeudCourant);
        Assert.Equal(TypeAttente.TACHE, compta.TypeAttente);
        Assert.NotNull(compta.RefTache);

        // Annulée : l'arbre reste listé, terminé ou annulé.
        await banc.Moteur.AnnulerAsync("x", "chef");
        instances = await suivi.ListerInstancesAsync("x");
        Assert.Equal(3, instances.Count);
        Assert.DoesNotContain(instances, i => i.EnCours);
        Assert.Equal(StatutInstance.ANNULEE, instances[0].Statut);
    }

    /// <summary>La tâche « verification » est remplacée par une attente de signal : la correspondance ne peut pas s'appliquer.</summary>
    private sealed class FinLongue : IDefinitionProcessus
    {
        public string Cle => "FinLongue";

        public void Definir(IProcessusBuilder p) => p
            .Systeme<ValiderDeclaration>("ValiderDeclaration")
            .Fin("fin", "Document d'affaires analysé");
    }

    private sealed class DetailRedondant : IDefinitionProcessus
    {
        public string Cle => "Redondant";

        public void Definir(IProcessusBuilder p) => p
            .Systeme<ValiderDeclaration>("ValiderDeclaration")
            .SousProcessus("Compta", Comptabilisation.CLE_DEFINITION)
            .Fin("fin");
    }

    private sealed class Appelant : IDefinitionProcessus
    {
        public string Cle => "Appelant";

        public void Definir(IProcessusBuilder p) => p
            .SousProcessus("appel", "Appele", s => s.Sur("refus", "fin-refus"))
            .Fin("fin-ok")
            .Fin("fin-refus");
    }

    private sealed class Appele : IDefinitionProcessus
    {
        public string Cle => "Appele";

        public void Definir(IProcessusBuilder p) => p
            .SousProcessus("encore", "Appele", s => s.Sur("refus", "refus"))
            .Fin("ok")
            .Fin("refus");
    }

    private sealed class AutreNature : IDefinitionProcessus
    {
        public string Cle => "DeclOrign";

        public void Definir(IProcessusBuilder p) => p
            .AttenteSignal("controle", "controle-fait")
            .Fin("cotisee")
            .Correspondance("verification", "controle");
    }

    [Theory]
    [InlineData("ObtenirMontantDossier", "Obtenir montant dossier")]
    [InlineData("LireDateEcheance", "Lire date echeance")]
    [InlineData("ObtenirPDFClient", "Obtenir PDF client")]
    [InlineData("CalculTVA2", "Calcul TVA 2")]
    [InlineData("requeteSimple", "requete simple")]
    [InlineData("Lire`1", "Lire")]
    [InlineData("a-verifier", "a-verifier")]
    [InlineData("delai-grace", "delai-grace")]
    public void Identifiant_coupe_en_mots(string nom, string attendu)
        => Assert.Equal(attendu, DiagrammeMermaid.Mots(nom));
}
