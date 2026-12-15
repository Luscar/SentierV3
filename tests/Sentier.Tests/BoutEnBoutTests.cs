using Sentier.Modeles.Enumerations;
using System.Data;
using System.Data.SQLite;
using System.Transactions;
using Autofac;
using Dapper;
using Sentier.Autofac;
using Sentier.Dapper;
using Sentier.Persistance;

namespace Sentier.Tests;

/// <summary>
/// Le moteur monté comme dans l'application cliente : conteneur Autofac, base SQLite sur fichier, une connexion,
/// un scope et un TransactionScope par appel. Le bassin de tâches et l'écouteur de fin écrivent dans des tables de
/// l'application, sur la même connexion : ils sont validés ou annulés avec le moteur.
/// </summary>
public class BoutEnBoutTests
{
    [Fact]
    public async Task Parcours_de_l_esquisse_a_travers_le_conteneur_un_appel_par_transaction()
    {
        using var app = new Application();
        var variables = new Dictionary<string, object?> { [DeclarationOriginale.LANGUE.Nom] = "fr", [DeclarationOriginale.MONTANT.Nom] = 5000m };

        var etat = await app.DemarrerAsync("DeclOrign", "decl-1", variables);
        Assert.Equal("verification", etat.NoeudCourant);
        Assert.Equal([("VERIF", "OUVERTE")], await app.TachesAsync("decl-1"));
        Assert.Equal(("EN_COURS", null), await app.LienAsync("decl-1"));
        var verif = etat.RefTache!.Value;

        // Un appel que l'application n'a pas validé : rien n'a bougé pour l'appel suivant.
        await app.AppelAsync(s => app.CompleterAsync(s, verif, transition: "acceptee"), valider: false);
        Assert.Equal("verification", (await app.EtatAsync("decl-1"))!.NoeudCourant);
        Assert.Equal([("VERIF", "OUVERTE")], await app.TachesAsync("decl-1"));

        // Chaque appel validé est relu par le suivant, sur une autre connexion.
        etat = await app.AppelAsync(s => app.CompleterAsync(s, verif, new Dictionary<string, object?> { [DeclarationOriginale.REFERENCE.Nom] = "R-1" }, "acceptee"));
        Assert.Equal("comptabiliser", etat.NoeudCourant);
        etat = await app.AppelAsync(s => app.CompleterAsync(s, etat.RefTache!.Value));
        Assert.Equal("attente-paiement", etat.NoeudCourant);
        Assert.Equal([("VERIF", "TERMINEE"), ("COMPTA", "TERMINEE")], await app.TachesAsync("decl-1"));

        var signal = await app.AppelAsync(s => s.Resolve<IMoteurSentier>().SignalerAsync("decl-1", "paiement-recu", "banque"));
        Assert.Equal("delai-grace", signal.Etat!.NoeudCourant);

        // Le traitement planifié fait passer le délai de grâce.
        Assert.Equal((0, 0), await app.TraiterEcheancesAsync());
        app.Horloge.Maintenant = app.Horloge.Maintenant.AddDays(3);
        Assert.Equal((1, 0), await app.TraiterEcheancesAsync());

        etat = (await app.EtatAsync("decl-1"))!;
        Assert.Equal(StatutInstance.TERMINEE, etat.Statut);
        Assert.Equal("R-1", etat.Variables.Lire(DeclarationOriginale.REFERENCE));
        Assert.Equal(("TERMINEE", "cotisee"), await app.LienAsync("decl-1"));
        Assert.Equal(["Identif:identifiee", "Compta:comptabilisee", "DeclOrign:cotisee"], await app.FinsAsync("decl-1"));
        Assert.Contains(await app.AppelAsync(s => s.Resolve<ISuiviSentier>().LireHistoriqueAsync("decl-1")),
            e => e is { Noeud: "delai-grace", Evenement: "SORTIE", Acteur: "planificateur" });
    }

    [Fact]
    public async Task Echec_d_un_handler_au_demarrage_ne_laisse_aucune_trace()
    {
        using var app = new Application();

        // Une commande et un sous-processus terminé (écouteur avisé) ont écrit en base avant l'échec.
        var erreur = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.DemarrerAsync("Dossier", "d-1", new Dictionary<string, object?> { [Dossier.ECHOUER_A.Nom] = "ouverture" }));
        Assert.Equal("Échec simulé à l'étape « ouverture ».", erreur.Message);

        Assert.Null(await app.EtatAsync("d-1"));
        Assert.Equal(0, await app.CompterAsync("AT_INSTC_PROCS_TAXE"));
        Assert.Equal(0, await app.CompterAsync("AT_HIST_INSTC_PROCS_TAXE"));
        Assert.Equal(0, await app.CompterAsync("APP_TRACE"));
        Assert.Equal(0, await app.CompterAsync("APP_FIN"));
        Assert.Equal(0, await app.CompterAsync("APP_LIEN"));

        // La clé n'a pas été prise : l'application peut recommencer.
        var etat = await app.DemarrerAsync("Dossier", "d-1");
        Assert.Equal("instruction", etat.NoeudCourant);
        Assert.Equal(["ouvrir", "verifier-pieces"], await app.TracesAsync("d-1"));
    }

    [Fact]
    public async Task Echec_d_un_handler_a_la_completion_laisse_l_instance_sur_sa_tache()
    {
        using var app = new Application();
        var etat = await app.DemarrerAsync("Dossier", "d-1");
        var tache = etat.RefTache!.Value;

        // Les données de la complétion déclenchent l'échec de la commande suivante.
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.AppelAsync(s =>
            app.CompleterAsync(s, tache, new Dictionary<string, object?> { [Dossier.ECHOUER_A.Nom] = "instruction" })));

        etat = (await app.EtatAsync("d-1"))!;
        Assert.Equal("instruction", etat.NoeudCourant);
        Assert.Equal(tache, etat.RefTache);
        Assert.Equal("", etat.Variables.Lire(Dossier.ECHOUER_A) ?? ""); // données de la complétion non conservées
        Assert.Equal([("INSTR", "OUVERTE")], await app.TachesAsync("d-1"));

        // La même tâche se complète ensuite normalement.
        etat = await app.AppelAsync(s => app.CompleterAsync(s, tache));
        Assert.Equal("delai", etat.NoeudCourant);
        Assert.Equal([("INSTR", "TERMINEE")], await app.TachesAsync("d-1"));
    }

    [Fact]
    public async Task Deux_demarrages_concurrents_sur_deux_connexions()
    {
        using var app = new Application();
        var resultats = await app.EnConcurrenceAsync(
            s => app.DemarrerDansAsync(s, "Dossier", "d-1"),
            s => app.DemarrerDansAsync(s, "Dossier", "d-1"));

        Assert.Null(resultats[0].Erreur);
        Assert.IsType<CleCorrelationDejaUtiliseeException>(resultats[1].Erreur);
        Assert.Equal(1, await app.CompterAsync("AT_INSTC_PROCS_TAXE WHERE CLE_CORREL = 'd-1' AND NO_SEQ_PARN_INSTC_PROCS IS NULL"));
        Assert.Equal(1, await app.CompterAsync("APP_LIEN"));
        Assert.Equal([("INSTR", "OUVERTE")], await app.TachesAsync("d-1"));
    }

    [Fact]
    public async Task Deux_completions_concurrentes_de_la_meme_tache()
    {
        using var app = new Application();
        var tache = (await app.DemarrerAsync("Dossier", "d-1")).RefTache!.Value;

        var resultats = await app.EnConcurrenceAsync(
            s => app.CompleterAsync(s, tache),
            s => app.CompleterAsync(s, tache));

        Assert.Null(resultats[0].Erreur);
        Assert.IsType<TacheIntrouvableException>(resultats[1].Erreur);
        var etat = (await app.EtatAsync("d-1"))!;
        Assert.Equal("delai", etat.NoeudCourant);
        Assert.Equal(1, await app.CompterAsync(
            "AT_HIST_INSTC_PROCS_TAXE WHERE ID_NOEUD = 'controle-instruction' AND ID_EVEN = 'ENTREE'"));
    }

    [Fact]
    public async Task Traitement_des_echeances_en_deux_exemplaires()
    {
        using var app = new Application();
        string[] cles = ["d-1", "d-2", "d-3", "d-echec"];
        foreach (var cle in cles)
        {
            var variables = cle == "d-echec" ? new Dictionary<string, object?> { [Dossier.ECHOUER_A.Nom] = "delai" } : null;
            var tache = (await app.DemarrerAsync("Dossier", cle, variables)).RefTache!.Value;
            await app.AppelAsync(s => app.CompleterAsync(s, tache));
        }
        app.Horloge.Maintenant = app.Horloge.Maintenant.AddDays(2);
        Assert.Equal(4, (await app.AppelAsync(s => s.Resolve<IMoteurSentier>().ListerEcheancesDuesAsync(app.Horloge.Maintenant.DateTime))).Count);

        // Deux exemplaires du traitement planifié tournent en même temps sur les mêmes échéances.
        var traitements = await Task.WhenAll(Task.Run(app.TraiterEcheancesAsync), Task.Run(app.TraiterEcheancesAsync));

        // Chaque échéance n'a fait avancer son instance qu'une fois ; l'échec de l'une n'a pas empêché les autres.
        Assert.Equal(3, traitements.Sum(t => t.Avancees));
        foreach (var cle in cles[..3])
        {
            Assert.Equal(StatutInstance.TERMINEE, (await app.EtatAsync(cle))!.Statut);
            Assert.Equal(["DossierPieces:pieces-ok", "Dossier:clos"], await app.FinsAsync(cle));
        }

        // L'instance en échec reste due : le prochain passage la retentera.
        Assert.True(traitements.Sum(t => t.Erreurs) >= 1);
        var due = Assert.Single(await app.AppelAsync(s => s.Resolve<IMoteurSentier>().ListerEcheancesDuesAsync(app.Horloge.Maintenant.DateTime)));
        Assert.Equal("d-echec", due.CleCorrelation);
        Assert.Equal("delai", (await app.EtatAsync("d-echec"))!.NoeudCourant);
    }

    /// <summary>L'application cliente : son conteneur, sa base et ses traitements autour du moteur.</summary>
    private sealed class Application : IDisposable
    {
        private readonly string fichier = Path.Combine(Path.GetTempPath(), $"sentier-{Guid.NewGuid():N}.db");
        private readonly IContainer conteneur;

        public HorlogeReglable Horloge { get; } = new();

        public Application()
        {
            var chaine = $"Data Source={fichier};Pooling=False;Enlist=True;Default Timeout=10";
            var options = new OptionsSentier { Prefixe = "AT", Suffixe = "TAXE", HistoriqueActif = true };
            using (var connexion = new SQLiteConnection(chaine))
            {
                connexion.Open();
                foreach (var script in SchemaSentier.Creation(DialecteSentier.Sqlite, options))
                    connexion.Execute(script);
                connexion.Execute("""
                    CREATE TABLE APP_TACHE (ID INTEGER PRIMARY KEY AUTOINCREMENT, CLE TEXT NOT NULL, CODE TEXT NOT NULL, STATUT TEXT NOT NULL);
                    CREATE TABLE APP_LIEN (CLE TEXT PRIMARY KEY, STATUT TEXT NOT NULL, NOM_FIN TEXT);
                    CREATE TABLE APP_FIN (ID INTEGER PRIMARY KEY AUTOINCREMENT, CLE TEXT NOT NULL, DEFIN TEXT NOT NULL, NOM_FIN TEXT);
                    CREATE TABLE APP_TRACE (ID INTEGER PRIMARY KEY AUTOINCREMENT, CLE TEXT NOT NULL, NOEUD TEXT NOT NULL);
                    """);
            }

            var builder = new ContainerBuilder();
            builder.RegisterModule(new ModuleSentier(o =>
            {
                o.Prefixe = options.Prefixe;
                o.Suffixe = options.Suffixe;
                o.HistoriqueActif = true;
            }, typeof(BoutEnBoutTests).Assembly)
            {
                Filtre = t => t.IsPublic, // l'esquisse et ses handlers ; les types imbriqués ci-dessous sont ajoutés à la main
            });

            // Une connexion par scope, ouverte dans le TransactionScope de l'appel : elle s'y enrôle.
            builder.Register(_ =>
                {
                    var connexion = new SQLiteConnection(chaine);
                    connexion.Open();
                    return connexion;
                })
                .As<IDbConnection>().InstancePerLifetimeScope();
            builder.Register(c => new AccesBDDapper(c.Resolve<IDbConnection>(), DialecteSentier.Sqlite)).As<IAccesBDSentier>().InstancePerLifetimeScope();
            builder.RegisterType<BassinSql>().As<IBassinTaches>().InstancePerLifetimeScope();
            builder.RegisterType<EcouteurLien>().As<IEcouteurFinProcessus>().InstancePerLifetimeScope();
            builder.RegisterInstance(Horloge).As<TimeProvider>();
            builder.RegisterType<Journal>().SingleInstance();

            builder.RegisterType<Dossier>().As<IDefinitionProcessus>().SingleInstance();
            builder.RegisterType<DossierPieces>().As<IDefinitionProcessus>().SingleInstance();
            builder.RegisterType<Tracer>().AsSelf();
            builder.RegisterType<EchouerSi>().AsSelf();
            conteneur = builder.Build();
        }

        /// <summary>Un appel de l'application : un scope, un TransactionScope, validé sauf avis contraire ou exception.</summary>
        public async Task<T> AppelAsync<T>(Func<ILifetimeScope, Task<T>> travail, bool valider = true)
        {
            // Le scope est libéré après la transaction : la connexion reste ouverte jusqu'à la validation.
            await using var scope = conteneur.BeginLifetimeScope();
            using var transaction = new TransactionScope(TransactionScopeOption.RequiresNew, TransactionScopeAsyncFlowOption.Enabled);
            var resultat = await travail(scope);
            if (valider) transaction.Complete();
            return resultat;
        }

        public Task AppelAsync(Func<ILifetimeScope, Task> travail, bool valider = true)
            => AppelAsync(async s => { await travail(s); return 0; }, valider);

        public Task<EtatInstance> DemarrerAsync(string cleDefinition, string cle, IReadOnlyDictionary<string, object?>? variables = null)
            => AppelAsync(s => DemarrerDansAsync(s, cleDefinition, cle, variables));

        /// <summary>Comme la façade d'affaires : la ligne de lien est écrite dans la transaction du démarrage (COR-6).</summary>
        public async Task<EtatInstance> DemarrerDansAsync(ILifetimeScope s, string cleDefinition, string cle, IReadOnlyDictionary<string, object?>? variables = null)
        {
            var etat = await s.Resolve<IMoteurSentier>().DemarrerAsync(new DemandeDemarrage(cleDefinition, 42, cle, "alice") { Variables = variables });
            await s.Resolve<IDbConnection>().ExecuteAsync("INSERT INTO APP_LIEN (CLE, STATUT) VALUES (:cle, 'EN_COURS')", new { cle });
            return etat;
        }

        /// <summary>Comme l'écran de la tâche : le bassin la marque terminée, puis le moteur avance.</summary>
        public async Task<EtatInstance> CompleterAsync(ILifetimeScope s, long tache, IReadOnlyDictionary<string, object?>? variables = null, string? transition = null)
        {
            await s.Resolve<IDbConnection>().ExecuteAsync("UPDATE APP_TACHE SET STATUT = 'TERMINEE' WHERE ID = :tache", new { tache });
            return await s.Resolve<IMoteurSentier>().CompleterTacheAsync(tache, "bob", transition, variables);
        }

        public Task<EtatInstance?> EtatAsync(string cle) => AppelAsync(s => s.Resolve<IMoteurSentier>().ObtenirEtatAsync(cle));

        /// <summary>Le traitement planifié : liste les échéances dues, puis déclenche chacune dans sa propre transaction.</summary>
        public async Task<(int Avancees, int Erreurs)> TraiterEcheancesAsync()
        {
            var dues = await AppelAsync(s => s.Resolve<IMoteurSentier>().ListerEcheancesDuesAsync(Horloge.Maintenant.DateTime));
            int avancees = 0, erreurs = 0;
            foreach (var due in dues)
            {
                try
                {
                    var resultat = await AppelAsync(s => s.Resolve<IMoteurSentier>().DeclencherEcheanceAsync(due.IdInstance, "planificateur"));
                    if (resultat.Traitee) avancees++;
                }
                catch (Exception)
                {
                    erreurs++; // journalisée par l'application ; l'échéance sera retentée au prochain passage
                }
            }
            return (avancees, erreurs);
        }

        /// <summary>
        /// Deux appels sur deux connexions : le premier fait son travail et attend, sa transaction ouverte, pendant que
        /// le second démarre ; puis le premier valide.
        /// </summary>
        public async Task<(EtatInstance? Etat, Exception? Erreur)[]> EnConcurrenceAsync(
            Func<ILifetimeScope, Task<EtatInstance>> premier, Func<ILifetimeScope, Task<EtatInstance>> second)
        {
            var premierFait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var validerPremier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var a = Task.Run(() => Capturer(() => AppelAsync(async s =>
            {
                var etat = await premier(s);
                premierFait.SetResult();
                await validerPremier.Task;
                return etat;
            })));
            await Task.WhenAny(premierFait.Task, a);
            var b = Task.Run(() => Capturer(() => AppelAsync(second)));
            await Task.WhenAny(b, Task.Delay(300));
            // SQLite sérialise les écritures : le second attend le verrou du premier, puis relit l'état validé.
            Assert.False(b.IsCompleted, "Le second appel aurait dû attendre la transaction du premier.");
            validerPremier.TrySetResult();
            return await Task.WhenAll(a, b);
        }

        private static async Task<(EtatInstance?, Exception?)> Capturer(Func<Task<EtatInstance>> appel)
        {
            try { return (await appel(), null); }
            catch (Exception erreur) { return (null, erreur); }
        }

        public Task<int> CompterAsync(string tableEtCondition)
            => AppelAsync(s => s.Resolve<IDbConnection>().ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {tableEtCondition}"));

        public async Task<(string, string)[]> TachesAsync(string cle)
            => (await AppelAsync(s => s.Resolve<IDbConnection>().QueryAsync<(string, string)>(
                "SELECT CODE, STATUT FROM APP_TACHE WHERE CLE = :cle ORDER BY ID", new { cle }))).ToArray();

        public Task<(string, string?)> LienAsync(string cle)
            => AppelAsync(s => s.Resolve<IDbConnection>().QuerySingleAsync<(string, string?)>(
                "SELECT STATUT, NOM_FIN FROM APP_LIEN WHERE CLE = :cle", new { cle }));

        public async Task<string[]> FinsAsync(string cle)
            => (await AppelAsync(s => s.Resolve<IDbConnection>().QueryAsync<string>(
                "SELECT DEFIN || ':' || NOM_FIN FROM APP_FIN WHERE CLE = :cle ORDER BY ID", new { cle }))).ToArray();

        public async Task<string[]> TracesAsync(string cle)
            => (await AppelAsync(s => s.Resolve<IDbConnection>().QueryAsync<string>(
                "SELECT NOEUD FROM APP_TRACE WHERE CLE = :cle ORDER BY ID", new { cle }))).ToArray();

        public void Dispose()
        {
            conteneur.Dispose();
            SQLiteConnection.ClearAllPools();
            File.Delete(fichier);
        }
    }

    /// <summary>Ouverture, pièces en sous-processus, instruction, délai, avec un contrôle qui échoue à la demande après chaque étape.</summary>
    private sealed class Dossier : IDefinitionProcessus
    {
        public static readonly Variable<string> ECHOUER_A = Variable.Texte("echouer-a");
        public string Cle => "Dossier";

        public void Definir(IProcessusBuilder p) => p
            .Systeme<Tracer>("ouvrir")
            .SousProcessus("pieces", "DossierPieces")
            .Systeme<EchouerSi>("controle-ouverture", a => a.Parametre(EchouerSi.ETAPE, "ouverture"))
            .Interactif("instruction", "INSTR", "AGENT")
            .Systeme<EchouerSi>("controle-instruction", a => a.Parametre(EchouerSi.ETAPE, "instruction"))
            .AttenteTemps("delai", TimeSpan.FromDays(1))
            .Systeme<EchouerSi>("controle-delai", a => a.Parametre(EchouerSi.ETAPE, "delai"))
            .Fin("fin", "clos");
    }

    /// <summary>Sous-processus sans attente : sa fin avise l'écouteur dans la transaction du parent.</summary>
    private sealed class DossierPieces : IDefinitionProcessus
    {
        public string Cle => "DossierPieces";
        public void Definir(IProcessusBuilder p) => p.Systeme<Tracer>("verifier-pieces").Fin("pieces-ok");
    }

    /// <summary>Écrit dans une table de l'application, sur la connexion de l'appel.</summary>
    private sealed class Tracer(IDbConnection connexion) : ICommande
    {
        public Task ExecuterAsync(ContexteCommande c, CancellationToken ct)
            => connexion.ExecuteAsync("INSERT INTO APP_TRACE (CLE, NOEUD) VALUES (:cle, :noeud)", new { cle = c.CleCorrelation, noeud = c.Noeud });
    }

    private sealed class EchouerSi : ICommande
    {
        public static readonly Parametre<string> ETAPE = Parametre.Texte("etape");

        public Task ExecuterAsync(ContexteCommande c, CancellationToken ct)
        {
            var etape = c.Parametres.Lire(ETAPE);
            return c.Variables.Lire(Dossier.ECHOUER_A) == etape
                ? throw new InvalidOperationException($"Échec simulé à l'étape « {etape} ».")
                : Task.CompletedTask;
        }
    }

    private sealed class BassinSql(IDbConnection connexion) : IBassinTaches
    {
        public async Task<long> CreerTacheAsync(DemandeTache demande, CancellationToken ct)
        {
            await connexion.ExecuteAsync("INSERT INTO APP_TACHE (CLE, CODE, STATUT) VALUES (:cle, :code, 'OUVERTE')",
                new { cle = demande.CleCorrelation, code = demande.CodeTache });
            return await connexion.ExecuteScalarAsync<long>("SELECT last_insert_rowid()");
        }

        public Task AnnulerTacheAsync(long refTache, string acteur, CancellationToken ct)
            => connexion.ExecuteAsync("UPDATE APP_TACHE SET STATUT = 'ANNULEE' WHERE ID = :refTache", new { refTache });
    }

    /// <summary>Consigne chaque fin et tient la table de lien de l'application à jour pour les têtes (COR-6).</summary>
    private sealed class EcouteurLien(IDbConnection connexion) : IEcouteurFinProcessus
    {
        public async Task SurFinAsync(FinProcessus fin, CancellationToken ct)
        {
            await connexion.ExecuteAsync("INSERT INTO APP_FIN (CLE, DEFIN, NOM_FIN) VALUES (:cle, :defin, :nom)",
                new { cle = fin.CleCorrelation, defin = fin.CleDefinition, nom = fin.NomFin });
            if (!fin.EstSousProcessus)
                await connexion.ExecuteAsync("UPDATE APP_LIEN SET STATUT = :statut, NOM_FIN = :nom WHERE CLE = :cle",
                    new { statut = fin.Statut.Code, nom = fin.NomFin, cle = fin.CleCorrelation });
        }
    }
}
