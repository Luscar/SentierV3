namespace Sentier.Tests;

public class DefinitionTests
{
    private sealed class Definition(Action<IProcessusBuilder> definir) : IDefinitionProcessus
    {
        public string Cle => "Essai";
        public void Definir(IProcessusBuilder p) => definir(p);
    }

    private static IReadOnlyList<string> Erreurs(Action<IProcessusBuilder> definir)
        => Assert.Throws<DefinitionInvalideException>(() => DefinitionProcessus.Construire(new Definition(definir))).Erreurs;

    [Fact]
    public void La_definition_de_l_esquisse_est_valide()
    {
        var definition = DefinitionProcessus.Construire(new DeclarationOriginale());
        Assert.Equal("valider", definition.Noeuds[0]);
        Assert.Equal(11, definition.Noeuds.Count);
    }

    [Fact]
    public void Parametre_obligatoire_non_fourni()
        => Assert.Contains("« langue »", Assert.Single(Erreurs(p => p
            .Systeme<EnvoyerAvis>("notifier", a => a.Parametre(EnvoyerAvis.MODELE, "X"))
            .Fin("fin"))));

    [Fact]
    public void Decision_sans_branche_par_defaut_et_valeur_du_mauvais_type()
    {
        var erreurs = Erreurs(p => p
            .Decision<DoitEtreVerifiee>("d", d => d.Si("oui", "fin"))
            .Fin("fin"));
        Assert.Contains(erreurs, e => e.Contains("Boolean"));
        Assert.Contains(erreurs, e => e.Contains("Sinon"));
    }

    [Fact]
    public void Identifiant_en_double_cible_inexistante_noeud_inatteignable_et_sans_fin()
    {
        var erreurs = Erreurs(p => p
            .AttenteSignal("a", "s", s => s.Transition("x", "nulle-part"))
            .Fin("fin")
            .AttenteSignal("a", "s")
            .AttenteSignal("perdu", "s").Aller("perdu"));
        Assert.Contains(erreurs, e => e.Contains("« a » est utilisé par 2"));
        Assert.Contains(erreurs, e => e.Contains("« nulle-part », qui n'existe pas"));
        Assert.Contains(erreurs, e => e.Contains("« perdu » est inatteignable"));

        erreurs = Erreurs(p => p
            .Decision("d", Variable.Booleen("v"), d => d.Si(true, "fin").Sinon("rond"))
            .AttenteSignal("rond", "s").Aller("rond")
            .Fin("fin"));
        Assert.Contains("« rond » n'aboutit à aucune fin", Assert.Single(erreurs));
    }

    [Fact]
    public void Un_noeud_interactif_a_transitions_n_a_pas_de_suivant_implicite()
    {
        // Le nœud qui suit dans le texte n'est plus atteint par défaut.
        var erreurs = Erreurs(p => p
            .Interactif("t", "T", "ROLE", t => t.Transition("ok", "fin"))
            .Fin("oublie")
            .Fin("fin"));
        Assert.Contains("« oublie » est inatteignable", Assert.Single(erreurs));

        // Dernier nœud du texte : sans suivant à trouver, il n'est pas en faute.
        DefinitionProcessus.Construire(new Definition(p => p
            .Interactif("t", "T", "ROLE", t => t.Transition("ok", "fin").Transition("revoir", "u"))
            .Fin("fin")
            .Interactif("u", "U", "ROLE", t => t.Transition("ok", "fin"))));

        erreurs = Erreurs(p => p
            .Interactif("t", "T", "ROLE", t => t.Transition("ok", "fin")).Aller("fin")
            .Fin("fin"));
        Assert.Contains("Aller(« fin ») doit suivre un nœud qui a une suite", Assert.Single(erreurs));
    }

    [Fact]
    public void Sortie_d_interruption_declaree_deux_fois_ou_vers_un_noeud_inexistant()
    {
        var erreurs = Erreurs(p => p
            .AttenteSignal("a", "s", s => s.SurInterruption("fin").SurInterruption("fin"))
            .AttenteTemps("t", TimeSpan.FromDays(1), t => t.SurInterruption("nulle-part"))
            .Fin("fin"));
        Assert.Contains(erreurs, e => e.Contains("« a » : la sortie d'interruption est déclarée deux fois"));
        Assert.Contains(erreurs, e => e.Contains("« t » mène à « nulle-part », qui n'existe pas"));

        // La sortie d'interruption compte pour atteindre un nœud, et le diagramme la montre en pointillé.
        var definition = DefinitionProcessus.Construire(new Definition(p => p
            .AttenteTemps("t", TimeSpan.FromDays(1), t => t.SurInterruption("fin-interrompue"))
            .Fin("fin")
            .Fin("fin-interrompue")));
        Assert.Contains("n0 -.->|\"interruption\"| n2", DiagrammeMermaid.Definition(definition, OrientationDiagramme.Horizontale));
    }

    [Fact]
    public void Libelles_du_diagramme_coupes_en_mots()
    {
        var definition = DefinitionProcessus.Construire(new Definition(p => p
            .AttenteTemps("AttenteDelai", TimeSpan.FromDays(1))
            .Decision<DoitEtreVerifiee>("EstDocumentAffaireAnnule", d => d.Si(true, "fin").Sinon("fin"))
            .Fin("fin")));
        var mermaid = DiagrammeMermaid.Definition(definition, OrientationDiagramme.Horizontale);
        Assert.Contains("\"Attente delai<br/>1 j\"", mermaid);
        Assert.Contains("{\"Est document<br/>affaire<br/>annule\"}", mermaid);
    }

    [Fact]
    public void Echeance_et_groupe_declares_deux_fois_ou_vers_un_noeud_inexistant()
    {
        var erreurs = Erreurs(p => p
            .AttenteSignal("a", "s", s => s
                .Groupe("G").Groupe("H")
                .Echeance(TimeSpan.FromDays(1), "nulle-part").Echeance(TimeSpan.FromDays(2), "fin"))
            .Interactif("t", "T", "R", t => t.Echeance(Variable.Date("limite"), "ailleurs"))
            .Fin("fin"));
        Assert.Contains(erreurs, e => e.Contains("« a » : le groupe de corrélation est déclaré deux fois"));
        Assert.Contains(erreurs, e => e.Contains("« a » : l'échéance est déclarée deux fois"));
        Assert.Contains(erreurs, e => e.Contains("« nulle-part », qui n'existe pas"));
        Assert.Contains(erreurs, e => e.Contains("« ailleurs », qui n'existe pas"));
    }

    [Fact]
    public void Interactif_sans_code_de_tache_ou_de_role()
    {
        var erreurs = Erreurs(p => p.Interactif("t", "", " ").Fin("fin"));
        Assert.Contains(erreurs, e => e.Contains("« t » : le code de tâche est vide"));
        Assert.Contains(erreurs, e => e.Contains("« t » : le code de rôle est vide"));
    }

    [Fact]
    public void Dernier_noeud_qui_n_est_pas_une_fin()
        => Assert.Contains(Erreurs(p => p.AttenteSignal("a", "s")), e => e.Contains("n'est pas une fin"));

    [Fact]
    public void Sous_processus_inconnu()
        => Assert.Throws<DefinitionInvalideException>(() => new RegistreDefinitions([new DeclarationOriginale()]));
}
