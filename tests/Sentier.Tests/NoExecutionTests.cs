namespace Sentier.Tests;

public class NoExecutionTests
{
    [Fact]
    public async Task Chaque_execution_prend_un_numero_unique_dans_son_instance()
    {
        using var banc = new Banc(new Boucle(), new Enfant());
        var moteur = banc.Moteur;

        // Démarrage : les nœuds exécutés dans le même appel ont chacun leur numéro, à partir de 1.
        var etat = await moteur.DemarrerAsync(new DemandeDemarrage(Boucle.CLE, 1, "b", "alice"));
        var parent = etat.IdInstance;
        Assert.Equal([$"a:{parent}:1", $"decider:{parent}:2", $"b:{parent}:3", $"avant:{parent}:4"], banc.Journal.Lignes);

        // Complétion : « après » prend un numéro distinct d'« avant » ; la boucle repasse avec des numéros neufs.
        banc.Journal.Lignes.Clear();
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob", "refaire");
        Assert.Equal([$"apres:{parent}:5", $"a:{parent}:6", $"decider:{parent}:7", $"b:{parent}:8", $"avant:{parent}:9"], banc.Journal.Lignes);

        // Le sous-processus compte à partir de 1 dans sa propre instance ; le parent reprend sa suite.
        banc.Journal.Lignes.Clear();
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob", "ok");
        Assert.False(etat.EnCours);
        var enfant = (await banc.CreerSuivi(new Boucle(), new Enfant()).ListerInstancesAsync("b")).Single(i => i.IdInstance != parent).IdInstance;
        Assert.Equal([$"apres:{parent}:10", $"c:{enfant}:1", $"d:{enfant}:2", $"fin:{parent}:12"], banc.Journal.Lignes);
    }

    [Fact]
    public async Task Le_repositionnement_prend_un_numero_neuf()
    {
        using var banc = new Banc(new Boucle(), new Enfant());
        var etat = await banc.Moteur.DemarrerAsync(new DemandeDemarrage(Boucle.CLE, 1, "b", "alice"));
        banc.Journal.Lignes.Clear();

        await banc.CreerSuivi(new Boucle(), new Enfant()).RepositionnerAsync("b", "a", "support");
        Assert.Equal([$"a:{etat.IdInstance}:5", $"decider:{etat.IdInstance}:6", $"b:{etat.IdInstance}:7", $"avant:{etat.IdInstance}:8"],
            banc.Journal.Lignes);
    }

    private sealed class Boucle : IDefinitionProcessus
    {
        public const string CLE = "Boucle";
        public string Cle => CLE;

        public void Definir(IProcessusBuilder p) => p
            .Systeme<Noter>("a")
            .Decision<NoterDecision>("decider", d => d.Si(true, "b").Sinon("b"))
            .Systeme<Noter>("b")
            .Interactif("tache", "T", "R", t => t
                .Avant<NoterAvant>()
                .Apres<NoterApres>()
                .Transition("refaire", "a")
                .Transition("ok", "sous"))
            .SousProcessus("sous", Enfant.CLE)
            .Systeme<Noter>("fin")
            .Fin("terminee");
    }

    private sealed class Enfant : IDefinitionProcessus
    {
        public const string CLE = "Enfant";
        public string Cle => CLE;

        public void Definir(IProcessusBuilder p) => p
            .Systeme<Noter>("c")
            .Systeme<Noter>("d")
            .Fin("terminee");
    }

    private sealed class Noter(Journal journal) : ICommande
    {
        public Task ExecuterAsync(ContexteCommande c, CancellationToken ct)
        {
            journal.Lignes.Add($"{c.Noeud}:{c.IdInstance}:{c.NoExecution}");
            return Task.CompletedTask;
        }
    }

    private sealed class NoterAvant(Journal journal) : ICommande
    {
        public Task ExecuterAsync(ContexteCommande c, CancellationToken ct)
        {
            journal.Lignes.Add($"avant:{c.IdInstance}:{c.NoExecution}");
            return Task.CompletedTask;
        }
    }

    private sealed class NoterApres(Journal journal) : ICommande
    {
        public Task ExecuterAsync(ContexteCommande c, CancellationToken ct)
        {
            journal.Lignes.Add($"apres:{c.IdInstance}:{c.NoExecution}");
            return Task.CompletedTask;
        }
    }

    private sealed class NoterDecision(Journal journal) : IRequete<bool>
    {
        public Task<bool> ExecuterAsync(ContexteRequete c, CancellationToken ct)
        {
            journal.Lignes.Add($"{c.Noeud}:{c.IdInstance}:{c.NoExecution}");
            return Task.FromResult(true);
        }
    }
}
