# Guide d'utilisation de Sentier

Ce guide explique comment préparer l'application cliente pour accueillir le moteur, puis comment écrire ses processus, ses commandes et ses requêtes, et comment piloter les instances.

L'exemple suivi tout au long du guide est une demande de remboursement. Un exemple complet et testé se trouve aussi dans `tests/Sentier.Tests/Exemple/`.

- [1. Les notions](#1-les-notions)
- [2. Préparer l'application cliente](#2-préparer-lapplication-cliente)
- [3. Définir un processus](#3-définir-un-processus)
- [4. Écrire une commande](#4-écrire-une-commande)
- [5. Écrire une requête](#5-écrire-une-requête)
- [6. Piloter les instances](#6-piloter-les-instances)
- [7. Réagir à la fin d'un processus](#7-réagir-à-la-fin-dun-processus)
- [8. Faire évoluer une définition](#8-faire-évoluer-une-définition)
- [9. Suivre et exploiter](#9-suivre-et-exploiter)
- [10. Tester](#10-tester)
- [11. Exceptions](#11-exceptions)

## 1. Les notions

| Notion | Ce que c'est |
|---|---|
| Définition | Une classe `IDefinitionProcessus` qui décrit les nœuds d'un processus. Elle est identifiée par sa clé. |
| Instance | Une exécution d'une définition, conservée dans la table `INSTC_PROCS`. |
| Nœud | Une étape de la définition, identifiée par un texte unique dans la définition. |
| Commande | Une classe `ICommande` du client, exécutée par un nœud systémique ou autour d'une tâche. |
| Requête | Une classe `IRequete<TResultat>` du client, dont le résultat choisit la branche d'une décision. |
| Variable | Une donnée typée conservée avec l'instance (en JSON). |
| Paramètre | Une donnée typée passée à une commande ou à une requête, fixée dans la définition. |
| Clé de corrélation | L'identifiant d'affaires choisi par le client pour retrouver une instance. Elle est unique parmi les instances de tête. |
| Point d'attente | Un nœud où l'instance s'arrête : tâche, signal, délai ou sous-processus. |

Le moteur est passif : il n'a ni fil d'arrière-plan, ni état statique, ni transaction propre. Chaque appel exécute les nœuds à la suite, jusqu'au prochain point d'attente ou jusqu'à une fin, dans la transaction du client.

## 2. Préparer l'application cliente

Le détail du branchement (abstractions obligatoires et facultatives, enregistrement des handlers, sans Autofac) est dans [preparation-application-cliente.md](preparation-application-cliente.md).

### 2.1 Installer les packages

| Package | Quand l'installer |
|---|---|
| `Sentier` | Toujours. Il contient le builder, le moteur et le SQL des tables. |
| `Sentier.Autofac` | Si l'application utilise Autofac. Il enregistre le moteur et découvre les définitions et les handlers. |
| `Sentier.Dapper` | Si l'application n'a pas sa propre couche d'accès aux données, ou pour les tests sur SQLite. |

Les packages ciblent .NET 10.

### 2.2 Créer les tables

Le package n'exécute jamais de DDL. `SchemaSentier.Creation` retourne les scripts, que vous passez dans vos livraisons (Oracle) ou dans la préparation de vos tests (SQLite) :

```csharp
var options = new OptionsSentier { Prefixe = "AT", Suffixe = "TAXE" };
foreach (var script in SchemaSentier.Creation(DialecteSentier.Oracle, options))
    Console.WriteLine(script + ";");
```

Avec ces options, les objets créés sont :

| Objet | Nom |
|---|---|
| Table des instances | `AT_INSTC_PROCS_TAXE` |
| Table de l'historique | `AT_HIST_INSTC_PROCS_TAXE` |
| Séquences | `AT_NO_SEQ_INSTC_PROCS_TAXE`, `AT_NO_SEQ_HIST_INSTC_PROCS_TAXE` |

Les scripts créent aussi un index unique, `IX_01_AT_INSTC_PROCS_TAXE`, qui garantit une seule instance de tête par clé de corrélation. Les sous-processus partagent la clé de leur tête et en sont exclus.

Le script Oracle correspondant est prêt à passer dans [sql/oracle/creation.sql](sql/oracle/creation.sql), et la montée de version d'une base antérieure dans [sql/oracle/montee-version.sql](sql/oracle/montee-version.sql).

Le préfixe et le suffixe doivent être les mêmes dans les scripts et dans l'enregistrement du moteur (section 2.5).

### 2.3 Fournir l'accès aux données

Le moteur passe par `IAccesBDSentier`, qui a quatre méthodes. Deux façons de le fournir :

**Avec la couche d'accès de l'application.** Les signatures reprennent celles de `IAccesBDPlus`, donc l'adaptateur ne fait que déléguer :

```csharp
public class AccesBDSentier(IAccesBDPlus bd) : IAccesBDSentier
{
    public Task<int> ExecuteNonQueryAsync(string requeteSQL, object? parametres = null, CancellationToken cancellationToken = default)
        => bd.ExecuteNonQueryAsync(requeteSQL, parametres, cancellationToken);
    public Task<IEnumerable<T>> QueryAsync<T>(string requeteSQL, object? parametres = null, CancellationToken cancellationToken = default)
        => bd.QueryAsync<T>(requeteSQL, parametres, cancellationToken);
    public Task<T?> QuerySingleOrDefaultAsync<T>(string requeteSQL, object? parametres = null, CancellationToken cancellationToken = default)
        => bd.QuerySingleOrDefaultAsync<T>(requeteSQL, parametres, cancellationToken);
    public Task<long> GetSequenceAsync(string sequence, CancellationToken cancellationToken = default)
        => bd.GetSequenceAsync(sequence, cancellationToken);
}
```

**Avec `Sentier.Dapper`.** `new AccesBDDapper(connexion, DialecteSentier.Oracle)` sur une connexion déjà ouverte. Le moteur n'ouvre ni ne ferme la connexion.

Le SQL du moteur utilise des paramètres `:nom`.

### 2.4 Brancher le bassin de tâches

Un nœud interactif crée une tâche dans le bassin de l'application et attend qu'elle soit complétée. Vous écrivez l'adaptateur `IBassinTaches` :

```csharp
public class BassinTaches(IServiceTaches taches) : IBassinTaches
{
    public Task<long> CreerTacheAsync(DemandeTache demande, CancellationToken cancellationToken)
        => taches.CreerAsync(demande.CodeTache, demande.CodeRole, demande.IdAffaire, demande.ActeurCreation,
            demande.AssignerA, cancellationToken);

    public Task AnnulerTacheAsync(long refTache, string acteur, CancellationToken cancellationToken)
        => taches.AnnulerAsync(refTache, acteur, cancellationToken);
}
```

- `CreerTacheAsync` retourne l'identifiant de la tâche dans le bassin. Le moteur le conserve (`REF_TACHE`) : c'est avec lui que l'application complétera la tâche.
- `DemandeTache` porte le code de tâche et le code de rôle du nœud, l'instance, l'affaire, la clé de corrélation, la définition, le nœud, l'acteur de l'appel et l'acteur de création.
- `Acteur` est l'acteur de l'appel en cours : au démarrage, celui qui démarre ; après une complétion, celui qui a complété la tâche précédente ; après un signal ou une échéance, l'appelant de ce signal ou de cette échéance.
- `IdProcessus` est l'identifiant de l'instance de tête, c'est-à-dire le numéro de processus retourné au démarrage. Dans un sous-processus, il diffère de `IdInstance`, qui désigne l'instance enfant portant la tâche.
- `ActeurCreation` est l'acteur qui a démarré le processus (`LOGON_CREA` de l'instance de tête). Dans un sous-processus, c'est toujours celui du processus de tête.
- `AssignerA` est le logon à qui assigner la tâche, ou `null` pour la file du rôle. Il vient de l'option de l'appel (`AssignerPremiereTache` au démarrage, `assignerProchaineTache` à l'interruption : l'acteur de l'appel), sinon de la règle `Assigner` du nœud (section 3.3). L'assignation reste la décision du bassin.
- `Revision` vaut `true` si le nœud est déclaré comme tâche de révision (`Revision()`, section 3.3), sinon `false`.
- `LogonTachePrecedente`, pour une tâche de révision seulement, est le logon du dernier acteur qui a complété une tâche dans le processus (sous-processus compris) : celui dont le travail est révisé. Il vaut `null` pour une tâche qui n'est pas de révision, ou si aucune tâche n'a encore été complétée. Il diffère d'`Acteur` quand un signal ou une échéance s'intercale entre les deux tâches.
- `AnnulerTacheAsync` est appelé quand une instance arrêtée sur une tâche est annulée.

### 2.5 Enregistrer le moteur

Avec Autofac, une ligne pour le moteur, puis vos deux adaptateurs :

```csharp
builder.RegisterModule(new ModuleSentier(
    o => { o.Prefixe = "AT"; o.Suffixe = "TAXE"; o.HistoriqueActif = true; },
    typeof(DemandeRemboursement).Assembly));
builder.RegisterType<AccesBDSentier>().As<IAccesBDSentier>().InstancePerLifetimeScope();
builder.RegisterType<BassinTaches>().As<IBassinTaches>().InstancePerLifetimeScope();
```

Le module balaie les assemblies fournies et enregistre :

| Types trouvés | Enregistrement |
|---|---|
| `IDefinitionProcessus` | Singleton. Les définitions sont construites et validées une seule fois, à la première résolution du moteur. |
| `ICommande`, `IRequete<T>` | Sous leur propre type, une instance par résolution. |
| `IEcouteurFinProcessus` | Une instance par scope. |
| `IMoteurSentier` | Une instance par scope. |

Les commandes et les requêtes sont résolues dans le scope courant : elles reçoivent par leur constructeur les mêmes services que le reste de la requête HTTP ou du traitement en cours.

`Filtre` restreint le balayage, par exemple `new ModuleSentier(...) { Filtre = t => t.IsPublic }`. Si un `TimeProvider` est enregistré dans le conteneur, le moteur l'utilise ; sinon il prend l'horloge du système. Les dates sont en heure locale.

Options disponibles :

| Option | Défaut | Effet |
|---|---|---|
| `Prefixe`, `Suffixe` | vides | Noms des tables et des séquences. |
| `HistoriqueActif` | `false` | Consigne chaque entrée et sortie de nœud, et chaque annulation, dans la table `HIST_INSTC_PROCS`. |
| `UrlMermaid` | jsDelivr | Adresse du module Mermaid chargé par les pages HTML du suivi (section 9.7). |
| `ModeleLienDefinition` | `{0}.html` | Adresse de la page d'une définition depuis une autre page ; `{0}` est la clé. Vide : pas de lien entre les pages (section 9.7). |
| `NombreMaxEtapes` | `1000` | Nombre maximal de nœuds exécutés par appel, contre les boucles sans fin. |

**Sans Autofac**, vous construisez le moteur vous-même et fournissez un `IResolveurSentier` qui crée les handlers :

```csharp
var registre = new RegistreDefinitions([new DemandeRemboursement(), new Paiement()]);   // à garder en singleton
var moteur = new MoteurSentier(registre, accesBD, resolveur, bassin, ecouteurs, options);
```

### 2.6 Ouvrir la transaction

Le moteur ne gère aucune transaction. Chaque appel au moteur doit se faire dans un `TransactionScope` ouvert par le client, avec le flux asynchrone activé :

```csharp
using var portee = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);

var idDemande = await demandes.CreerAsync(saisie, ct);
await moteur.DemarrerAsync(new DemandeDemarrage(DemandeRemboursement.CLE_DEFINITION, idDemande, $"REMB-{idDemande}", utilisateur), ct);

portee.Complete();
```

Tout ce que font le moteur, les commandes, le bassin et les écouteurs pendant l'appel est validé ou annulé d'un bloc avec le reste du travail du client. La connexion utilisée par `IAccesBDSentier` doit donc participer au scope.

### 2.7 Vérifier les instances au démarrage

Le moteur ne vérifie rien seul. Quand une définition change, c'est à l'application d'appeler `ISuiviSentier.VerifierInstancesAsync`, qui liste les instances en cours que le code livré ne sait plus faire avancer (section 9). L'appeler au démarrage de l'application est le plus simple :

```csharp
var orphelines = await suivi.VerifierInstancesAsync(ct);
foreach (var o in orphelines)
    journal.LogError("Instance {Id} ({Definition}) orpheline sur {Noeud} : {Raison}", o.IdInstance, o.CleDefinition, o.Noeud, o.Raison);
```

La résolution du suivi construit aussi le registre, donc une définition invalide est signalée dès le démarrage plutôt qu'au premier usage.

## 3. Définir un processus

### 3.1 La classe de définition

Une classe par processus. `Cle` est le code du type de processus, conservé avec chaque instance : ne le changez plus une fois des instances créées.

```csharp
public sealed class DemandeRemboursement : IDefinitionProcessus
{
    public const string CLE_DEFINITION = "DemRemb";

    public static readonly Variable<decimal> MONTANT = Variable.Decimal("montant");
    public static readonly Variable<string> LANGUE = Variable.Texte("langue");
    public static readonly Variable<string> NOTE_APPROBATEUR = Variable.Texte("noteApprobateur");
    public static readonly Variable<bool> PAIEMENT_EMIS = Variable.Booleen("paiementEmis");

    public string Cle => CleDefinition;

    public void Definir(IProcessusBuilder p) => p
        .Systeme<EnregistrerDemande>("enregistrer")
        .Systeme<EnvoyerCourriel>("accuser-reception", a => a
            .Parametre(EnvoyerCourriel.MODELE, "ACCUSE_RECEPTION")
            .Parametre(EnvoyerCourriel.LANGUE, LANGUE))
        .Decision<ExigeApprobation>("a-approuver", d => d
            .Parametre(ExigeApprobation.SEUIL, 500m)
            .Si(true, "approbation")
            .Sinon("paiement"))
        .Interactif("approbation", "APPROB_REMB", "GESTIONNAIRE", t => t
            .Avant<PreparerDossier>()
            .Apres<ConsignerApprobation>()
            .Transition("approuvee", "paiement")
            .Transition("refusee", "fin-refusee")
            .Transition("a-corriger", "enregistrer"))
        .SousProcessus("paiement", Paiement.CLE_DEFINITION, s => s
            .Sur("echec", "fin-refusee"))
        .AttenteSignal("attente-confirmation", "paiement-confirme", s => s
            .Signal("paiement-rejete", "fin-refusee"))
        .AttenteTemps("delai-contestation", TimeSpan.FromDays(30))
        .Fin("remboursee")

        .Fin("fin-refusee", "refusee");
}

public sealed class Paiement : IDefinitionProcessus
{
    public const string CLE_DEFINITION = "Paiement";
    public string Cle => CleDefinition;

    public void Definir(IProcessusBuilder p) => p
        .Systeme<EmettrePaiement>("emettre")
        .Decision("resultat", DemandeRemboursement.PAIEMENT_EMIS, d => d
            .Si(true, "emis")
            .Sinon("echec"))
        .Fin("emis")
        .Fin("echec");
}
```

### 3.2 L'enchaînement des nœuds

- Le premier nœud déclaré est le départ.
- Un nœud mène au nœud suivant dans le texte. Seuls les embranchements et les retours en arrière s'écrivent.
- `.Aller("noeud")`, placé après un nœud, le fait mener à ce nœud plutôt qu'au suivant dans le texte.
- Une décision et une fin n'ont pas de suite implicite : les nœuds écrits après une fin ne sont atteints que par une branche, une transition ou un `Aller`.
- Les identifiants de nœuds sont conservés avec les instances. Pour en renommer un, voir la section 8.

### 3.3 Les types de nœuds

| Méthode | Rôle | L'instance s'arrête ? |
|---|---|---|
| `Systeme<TCommande>(id, parametres?)` | Exécute une commande, puis continue. | Non |
| `Decision<TRequete>(id, d => ...)` | Choisit une branche selon le résultat d'une requête. | Non |
| `Decision(id, variable, d => ...)` | Choisit une branche selon la valeur d'une variable. | Non |
| `Interactif(id, codeTache, codeRole, t => ...)` | Crée une tâche pour le rôle dans le bassin et attend sa complétion. | Oui |
| `AttenteSignal(id, signal, s => ...)` | Attend un signal nommé. | Oui |
| `AttenteTemps(id, duree, t => ...)`, `AttenteTemps(id, variableDate, t => ...)` ou `AttenteTemps<TRequete>(id, parametres?, t => ...)` | Attend une durée, la date portée par une variable, ou la date retournée par une requête `IRequete<DateTime>`. | Oui |
| `SousProcessus(id, cleDefinition, s => ...)` | Démarre une instance enfant d'une autre définition. | Seulement si l'enfant s'arrête |
| `Fin(id, nomFin?)` | Termine l'instance. Sans nom, la fin porte l'identifiant du nœud. | — |

**Attente de temps sur une requête.** La requête implémente `IRequete<DateTime>` ; elle est exécutée à l'arrivée sur le nœud et sa réponse devient l'échéance (`DateEcheance`). Ses paramètres se déclarent comme ceux d'un nœud systémique :

```csharp
p.AttenteTemps<DateLimiteContestation>("delai-contestation",
    prm => prm.Parametre(DateLimiteContestation.DateAvis, DateAvis),
    t => t.SurInterruption("fin-interrompue"));
```

**Décision.** `Si(valeur, noeud)` ajoute une branche, `Sinon(noeud)` est obligatoire. La valeur de `Si` doit être du type exact du résultat : pour un résultat `decimal`, écrivez `Si(500m, ...)` et non `Si(500, ...)`. Les branches sont comparées dans l'ordre par égalité.

**Nœud interactif.**

- `Avant<TCommande>()` s'exécute dans l'appel qui crée la tâche, juste avant sa création.
- `Apres<TCommande>()` s'exécute dans l'appel qui complète la tâche.
- `Transition(transition, noeud)` déclare une transition nommée. À la complétion, l'appelant choisit une transition. Dès qu'un nœud déclare une transition, elles deviennent obligatoires : il n'y a plus de suivant implicite, une complétion sans transition lève une `TransitionObligatoireException`, et `Aller` ne peut pas suivre ce nœud. Sans aucune transition déclarée, la complétion mène au nœud suivant.
- `Echeance(duree, noeud)` ou `Echeance(variableDate, noeud)` déclare une escalade (voir plus bas).
- `Assigner(assignation)` déclare à qui assigner la tâche (voir plus bas).
- `Revision()` déclare la tâche comme tâche de révision : `DemandeTache.Revision` vaut `true` pour chaque tâche créée sur ce nœud, à chaque passage, et `DemandeTache.LogonTachePrecedente` porte le logon de celui qui a complété la tâche précédente. Sans cet appel, il vaut `false`. Le logon est lu dans l'historique : `Revision()` exige `HistoriqueActif`, sinon la construction du moteur lève une `SentierException`. Une sortie par échéance ou par repositionnement n'est pas une complétion.

**Assignation d'une tâche.** Sans règle, la tâche va à la file du rôle. `Assigner` désigne un logon, transmis au bassin dans `DemandeTache.AssignerA` :

| Règle | La tâche va à |
|---|---|
| `Assignation.CompleteurDe("noeud")` | Celui qui a complété en dernier la tâche de ce nœud interactif, dans le même processus et la même définition. |
| `Assignation.Acteur` | L'acteur de l'appel qui crée la tâche (démarrage, complétion de la tâche précédente, signal, interruption, échéance). |
| `Assignation.Createur` | Celui qui a démarré le processus (instance de tête). |
| `Assignation.Variable(variable)` | Le logon porté par une variable `Variable<string>`. |

Quand la règle ne désigne personne (nœud encore jamais complété, variable absente ou vide), la tâche va à la file du rôle. L'option de l'appel, `AssignerPremiereTache` au démarrage ou `assignerProchaineTache` à l'interruption (section 6.6), l'emporte sur la règle.

Retour en correction après un refus, assigné au correcteur plutôt qu'à l'autorisateur qui refuse :

```csharp
.Interactif("correction", "CORR", "CORRECTEUR", t => t
    .Assigner(Assignation.CompleteurDe("correction")))
.Interactif("autorisation", "AUTOR", "AUTORISATEUR", t => t
    .Transition("autoriser", "autorisee")
    .Transition("refuser", "correction"))
.Fin("autorisee")
```

`CompleteurDe` lit l'historique : il exige `HistoriqueActif`, sinon la construction du moteur lève une `SentierException`. Une sortie par échéance ou par repositionnement n'est pas une complétion : après une escalade qui ramène sur le même nœud, la tâche retourne au même compléteur.

**Attente d'un signal.**

- Le signal donné à `AttenteSignal` mène au nœud suivant.
- `Signal(autreSignal, noeud)` accepte un autre signal, qui mène à son propre nœud.
- `Transition(transition, noeud)` déclare une transition que l'émetteur du signal peut nommer pour choisir la destination.
- `Groupe(variable)` ou `Groupe("valeur")` abonne l'instance à un groupe de corrélation (voir plus bas).
- `Echeance(duree, noeud)` ou `Echeance(variableDate, noeud)` déclare une escalade (voir plus bas).
- `SurInterruption(noeud)` déclare le nœud visé quand l'attente est interrompue (section 6.6). Sans cette déclaration, l'interruption mène au nœud suivant.

**Groupe de corrélation.** Une attente de signal peut s'abonner à un groupe : un seul envoi au groupe atteint alors toutes les instances abonnées (section 6.4).

```csharp
public static readonly Variable<string> GROUPE_BLOCAGE = Variable.Texte("groupeBlocage");

.Systeme<TrouverBlocage>("trouver-blocage")                    // écrit GROUPE_BLOCAGE
.Decision<CotisationEstBloquee>("cotisation-bloquee", d => d
    .Si(true, "attente-deblocage")
    .Sinon("cotiser"))
.AttenteSignal("attente-deblocage", "cotisation-debloquee", s => s
    .Groupe(GROUPE_BLOCAGE)
    .Echeance(TimeSpan.FromDays(30), "cotisation-bloquee"))    // filet : revérifie le blocage
.Systeme<Cotiser>("cotiser")
```

- L'instance s'abonne en arrivant sur le nœud et se désabonne en le quittant, quelle que soit la sortie (signal, échéance, annulation). Elle peut s'abonner à d'autres groupes à d'autres nœuds.
- Avec une variable, celle-ci doit avoir été écrite avant l'arrivée sur le nœud : absente ou vide, le moteur lève `SentierException`.
- Le groupe est une valeur opaque ; donnez-lui un nom qui dit ce qui est attendu, par exemple `BLOCAGE-COTISATION:employeur-123`.
- Le signal ciblé par clé de corrélation atteint toujours ce nœud.
- **Le moteur ne mémorise pas les signaux.** Une instance qui arrive sur l'attente pendant que le signal de groupe est envoyé peut le manquer : sa transaction a lu « bloquée », l'envoi ne la voit pas encore, et elle attend ensuite un signal qui ne reviendra pas. Sérialisez les deux dans le domaine : la requête qui précède l'attente lit la ligne du blocage avec `FOR UPDATE`, et le déblocage modifie cette même ligne dans la transaction qui envoie le signal. L'échéance de l'exemple est un filet, pas la correction.

**Escalade.** `Echeance` sur un nœud interactif ou une attente de signal évite qu'une instance reste bloquée indéfiniment : le délai dépassé, l'instance va au nœud d'escalade.

```csharp
.Interactif("approbation", "APPROB", "GESTIONNAIRE", t => t
    .Echeance(TimeSpan.FromDays(10), "relance-gestionnaire"))
```

- L'échéance est calculée à l'arrivée sur le nœud. Avec une variable, celle-ci doit avoir été écrite avant : absente, le moteur lève `SentierException`.
- Rien ne se déclenche seul : c'est le traitement planifié des échéances qui fait avancer l'instance (section 6.5).
- Pour un nœud interactif, la tâche ouverte est annulée dans le bassin (`AnnulerTacheAsync`) et la commande `Apres` n'est pas exécutée.
- Un nœud quitté à temps n'a plus d'échéance.
- Dans l'historique, la sortie par escalade porte la transition `echeance`.
- Si une nouvelle version de la définition retire l'échéance du nœud, les instances déjà arrêtées dessus continuent d'attendre, sans échéance.

**Attente d'un délai.** L'échéance est calculée à l'arrivée sur le nœud. Avec une variable, celle-ci doit avoir été écrite avant : absente, le moteur lève `SentierException`. Le moteur ne déclenche rien seul (section 6.5). `SurInterruption(noeud)` déclare le nœud visé quand l'attente est interrompue (section 6.6) ; sans cette déclaration, l'interruption mène au nœud suivant, comme l'échéance.

**Sous-processus.**

- L'enfant reçoit une copie des variables du parent. À sa fin, ses variables sont reversées dans celles du parent.
- L'enfant partage la clé de corrélation et l'identifiant d'affaire du parent.
- `Sur(nomFin, noeud)` choisit le nœud de reprise du parent selon la fin atteinte par l'enfant. Sans correspondance, le parent va au nœud suivant.
- Si l'enfant n'a aucun point d'attente, il s'exécute en entier dans le même appel et le parent continue aussitôt.
- La définition appelée doit exister dans le registre, sinon celui-ci refuse de se construire.

### 3.4 Les variables

Déclarez chaque variable une seule fois, en constante statique sur la classe de la définition. Il n'y a ni modèle à écrire ni nom en chaîne dans le reste du code.

| Fabrique | Type |
|---|---|
| `Variable.Texte` | `string` |
| `Variable.Entier` | `int` |
| `Variable.Long` | `long` |
| `Variable.Booleen` | `bool` |
| `Variable.Decimal` | `decimal` |
| `Variable.Date` | `DateTime` |
| `Variable.De<T>` | tout type sérialisable en JSON |

Les variables entrent dans une instance de trois façons :

- par le dictionnaire `variables` d'un démarrage, d'une complétion de tâche, d'un signal, d'une interruption ou d'un repositionnement : les valeurs sont indexées par nom de variable ;
- par une commande, avec `contexte.Variables.Ecrire(...)` ;
- par un sous-processus, à sa fin.

Une variable absente se lit à la valeur par défaut de son type. Le nom donné à la fabrique est celui conservé en base : ne le changez pas tant que des instances en cours le portent.

Gardez les variables pour ce qui sert au déroulement (décisions, paramètres, échéances). Les données d'affaires restent dans vos tables, retrouvées par `IdAffaire`.

### 3.5 La validation

La définition est validée à la construction du registre. `DefinitionInvalideException` liste tous les problèmes d'un coup dans `Erreurs` :

- aucun nœud, nœud sans identifiant, identifiant utilisé deux fois ;
- dernier nœud qui n'est pas une fin ;
- branche, transition ou `Aller` vers un nœud qui n'existe pas ;
- décision sans `Sinon`, ou valeur de `Si` d'un autre type que le résultat ;
- nœud inatteignable, ou nœud qui n'aboutit à aucune fin ;
- paramètre obligatoire d'une commande ou d'une requête non fourni ;
- signal, groupe de corrélation, échéance ou assignation déclaré deux fois sur un même nœud ;
- `Assignation.CompleteurDe` vers un nœud qui n'est pas un nœud interactif de la définition ;
- correspondance invalide ;
- sous-processus inconnu, ou deux définitions de même clé.

Un test unitaire suffit à garantir que toutes les définitions sont valides :

```csharp
[Fact]
public void Les_definitions_sont_valides()
    => _ = new RegistreDefinitions([new DemandeRemboursement(), new Paiement()]);
```

## 4. Écrire une commande

Une commande est une classe qui implémente `ICommande`. Ses dépendances arrivent par le constructeur, depuis le conteneur.

```csharp
public sealed class EnvoyerCourriel(IServiceCourriel courriels) : ICommande
{
    public static readonly Parametre<string> MODELE = Parametre.Texte("modele");
    public static readonly Parametre<string> LANGUE = Parametre.Texte("langue").Facultatif();

    public Task ExecuterAsync(ContexteCommande contexte, CancellationToken cancellationToken)
        => courriels.EnvoyerAsync(
            contexte.IdAffaire,
            contexte.Parametres.Lire(MODELE)!,
            contexte.Parametres.Lire(LANGUE) ?? "fr",
            cancellationToken);
}
```

### Le contexte

| Propriété | Contenu |
|---|---|
| `IdInstance` | L'instance qui exécute le nœud (l'enfant, dans un sous-processus). |
| `IdAffaire`, `CleCorrelation` | Ceux donnés au démarrage. |
| `CleDefinition`, `Noeud` | La définition et le nœud en cours. |
| `NoExecution` | Le numéro de l'exécution en cours dans l'instance, à partir de 1. Voir « Idempotence » plus bas. |
| `Acteur` | L'acteur de l'appel au moteur qui a mené à ce nœud. |
| `Variables` | Les variables de l'instance, en lecture et en écriture. |
| `Parametres` | Les paramètres fixés dans la définition pour cet appel. |

### Idempotence

Le couple (`IdInstance`, `NoExecution`) est unique : une commande peut s'en servir comme clé d'idempotence, comme elle le ferait avec l'instance de processus et l'instance de nœud d'un autre moteur.

- Chaque nœud entré prend le numéro suivant, à partir de 1 pour le premier nœud de l'instance. Les nœuds exécutés dans le même appel ont donc chacun leur numéro.
- Un nœud repris par une boucle, une transition de retour ou un repositionnement prend un numéro neuf : sa commande s'exécute à nouveau, avec une autre clé.
- La complétion d'une tâche prend aussi un numéro : la commande `Apres` n'a pas le numéro de la commande `Avant` du même nœud.
- Un sous-processus est une autre instance : il compte à partir de 1 avec son propre `IdInstance`.
- Le numéro est enregistré avec l'instance, dans la transaction de l'appel. Si l'appel est annulé, le numéro l'est aussi, avec tout ce que les commandes ont écrit : rejoué, l'appel reprend les mêmes numéros.

Comme tout l'appel est validé ou annulé d'un bloc, une commande ne peut pas s'exécuter deux fois pour la même exécution. La clé sert surtout aux commandes qui gardent la même logique pour tous leurs appelants. Les effets hors de la transaction (courriel, appel HTTP, file de messages), eux, ne sont pas annulés : passez-les par une table de sortie écrite dans la transaction.

### Les paramètres

Un paramètre se déclare une seule fois, en constante statique sur la classe du handler, avec les mêmes fabriques que les variables (`Parametre.Texte`, `Parametre.Decimal`, `Parametre.De<T>`, etc.).

- Un paramètre est obligatoire par défaut : une définition qui appelle la commande sans le fournir est refusée à la validation.
- `.Facultatif()` le rend facultatif : absent, il se lit à la valeur par défaut du type.

La définition fournit la valeur avec `Parametre`, en deux surcharges :

```csharp
.Systeme<EnvoyerCourriel>("accuser-reception", a => a
    .Parametre(EnvoyerCourriel.MODELE, "ACCUSE_RECEPTION")            // valeur fixe
    .Parametre(EnvoyerCourriel.LANGUE, DemandeRemboursement.LANGUE)) // lue de l'instance au moment de l'appel
```

Le compilateur vérifie que le type de la valeur ou de la variable est celui du paramètre. La même commande peut ainsi servir à plusieurs nœuds et à plusieurs processus avec des paramètres différents.

### Écrire dans les variables

```csharp
public sealed class EmettrePaiement(IServicePaiements paiements) : ICommande
{
    public async Task ExecuterAsync(ContexteCommande contexte, CancellationToken cancellationToken)
    {
        var emis = await paiements.EmettreAsync(contexte.IdAffaire, contexte.Variables.Lire(DemandeRemboursement.MONTANT), cancellationToken);
        contexte.Variables.Ecrire(DemandeRemboursement.PAIEMENT_EMIS, emis);
    }
}
```

Les variables écrites sont enregistrées avec l'instance au prochain point d'attente ou à la fin.

### Règles

- Une commande s'exécute dans la transaction de l'appel au moteur. Une exception la fait échouer et, si le client ne complète pas son scope, rien n'est conservé.
- N'ouvrez pas de transaction dans une commande et n'y faites pas d'effet non transactionnel irréversible sans précaution : la transaction peut encore être annulée après.
- Une commande n'appelle pas le moteur. Pour avancer, elle écrit des variables que la définition utilise ensuite.

## 5. Écrire une requête

Une requête implémente `IRequete<TResultat>`. Elle lit et retourne une valeur, sans rien modifier ; son résultat choisit la branche d'un nœud `Decision`.

```csharp
public sealed class ExigeApprobation : IRequete<bool>
{
    public static readonly Parametre<decimal> SEUIL = Parametre.Decimal("seuil");

    public Task<bool> ExecuterAsync(ContexteRequete contexte, CancellationToken cancellationToken)
        => Task.FromResult(contexte.Variables.Lire(DemandeRemboursement.MONTANT) > contexte.Parametres.Lire(SEUIL));
}
```

Dans la définition, les paramètres et les branches se déclarent ensemble :

```csharp
.Decision<ExigeApprobation>("a-approuver", d => d
    .Parametre(ExigeApprobation.SEUIL, 500m)
    .Si(true, "approbation")
    .Sinon("paiement"))
```

Le résultat peut être de n'importe quel type comparable par égalité : `bool`, `string`, `int`, une énumération. Avec plusieurs valeurs :

```csharp
.Decision<DeterminerCircuit>("circuit", d => d
    .Si(Circuit.Rapide, "paiement")
    .Si(Circuit.Complet, "approbation")
    .Sinon("fin-refusee"))
```

Quand la valeur est déjà dans une variable, la requête est inutile : utilisez `Decision(id, variable, d => ...)`.

Le contexte d'une requête a les mêmes propriétés que celui d'une commande.

## 6. Piloter les instances

L'application appelle `IMoteurSentier`, toujours dans un `TransactionScope` (section 2.6). Chaque appel reçoit un `acteur`, transmis aux commandes, au bassin, aux écouteurs et à l'historique.

### 6.1 Démarrer

```csharp
var etat = await moteur.DemarrerAsync(
    new DemandeDemarrage(DemandeRemboursement.CLE_DEFINITION, IdAffaire: 42, CleCorrelation: "REMB-42", Acteur: "alice")
    {
        Variables = new Dictionary<string, object?>
        {
            [DemandeRemboursement.MONTANT.Nom] = 750m,
            [DemandeRemboursement.LANGUE.Nom] = "fr",
        },
        AssignerPremiereTache = true,
    }, ct);
```

- `IdAffaire` est l'identifiant de l'objet d'affaires, remis à chaque commande et au bassin.
- `CleCorrelation` sert ensuite à signaler, annuler et consulter. Une clé déjà utilisée par une instance de tête lève `CleCorrelationDejaUtiliseeException`.
- `AssignerPremiereTache` : la tâche créée par cet appel, s'il en crée une, est assignée à l'acteur (`DemandeTache.AssignerA`), quelle que soit la règle du nœud.

### 6.2 Lire l'état

Chaque appel retourne un `EtatInstance` ; `ObtenirEtatAsync(cleCorrelation)` le donne à tout moment (ou `null` si la clé est inconnue).

| Propriété | Contenu |
|---|---|
| `IdInstance` | L'instance de tête : le numéro de processus. |
| `Statut`, `EnCours`, `NomFin` | `EN_COURS`, `TERMINEE` ou `ANNULEE`, et le nom de la fin atteinte. |
| `IdInstanceActive`, `CleDefinitionActive` | L'instance qui porte le nœud actif : la tête ou un sous-processus. |
| `NoeudCourant`, `TypeAttente` | Où l'instance est arrêtée, et sur quoi (`TACHE`, `SIGNAL`, `TEMPS`). |
| `CodeTache`, `RefTache` | La tâche attendue. |
| `DateEcheance` | L'échéance attendue : attente de temps, ou escalade d'une tâche ou d'une attente de signal. |
| `GroupeSignal` | Le groupe de corrélation auquel l'instance est abonnée. |
| `SignauxAttendus` | Les signaux acceptés par le nœud. |
| `Variables` | Une copie des variables de l'instance active. |

### 6.3 Compléter une tâche

Quand l'utilisateur termine sa tâche dans le bassin, l'application en avise le moteur avec la référence de la tâche :

```csharp
// nœud sans transition déclarée : suite normale
await moteur.CompleterTacheAsync(refTache, "bob", cancellationToken: ct);

// transition nommée, avec des variables à modifier
await moteur.CompleterTacheAsync(refTache, "bob", "refusee",
    new Dictionary<string, object?> { [DemandeRemboursement.NOTE_APPROBATEUR.Nom] = "Pièce manquante" }, ct);
```

- `variables` est un dictionnaire indexé par nom de variable ; chaque valeur, sérialisée selon son type réel, est versée dans les variables avant la commande `Apres`.
- `TacheIntrouvableException` si aucune instance en cours n'attend cette tâche : compléter deux fois la même tâche ne fait pas avancer deux fois.
- `TransitionInconnueException` si la transition n'est pas déclarée sur le nœud.
- `TransitionObligatoireException` si le nœud déclare des transitions et que l'appel n'en nomme aucune.

### 6.4 Envoyer un signal

```csharp
// à une instance précise
var resultat = await moteur.SignalerAsync("REMB-42", "paiement-confirme", "systeme-bancaire", cancellationToken: ct);
if (!resultat.Traitee) { /* rien n'attendait ce signal */ }

// à toutes les instances qui l'attendent
var etats = await moteur.DiffuserSignalAsync("paiement-rejete", "systeme-bancaire", cancellationToken: ct);

// aux instances abonnées à un groupe de corrélation
var debloquees = await moteur.SignalerGroupeAsync("BLOCAGE-COTISATION:employeur-123", "cotisation-debloquee", "agent", cancellationToken: ct);
```

- Un signal que rien n'attend n'est pas une erreur : `Traitee` vaut `false` et l'instance ne bouge pas. Le signal n'est pas mis en file ; il est perdu.
- `cleDefinition` limite la remise aux instances de cette définition.
- `transition` s'utilise comme pour une tâche.
- `variables` est un dictionnaire des variables à modifier, indexé par nom ; chaque valeur est versée dans les variables de l'instance avant la reprise :

```csharp
await moteur.SignalerAsync("REMB-42", "paiement-confirme", "systeme-bancaire",
    variables: new Dictionary<string, object?>
    {
        [DemandeRemboursement.NOTE_APPROBATEUR.Nom] = "Paiement reçu",
        ["montant-verse"] = 750m,
    },
    cancellationToken: ct);
```

- `SignalerGroupeAsync` ne lit que les instances abonnées au groupe, et retourne l'état de celles qui ont avancé. Une instance abonnée qui n'attend pas ce signal est ignorée.
- Un signal diffusé ou de groupe fait avancer toutes les instances dans la transaction de l'appel : si un handler échoue pour l'une d'elles, rien n'est validé pour aucune.

### 6.5 Déclencher les échéances

Le moteur n'a pas de minuterie. Un traitement planifié du client liste les échéances dues et les déclenche une à une, chacune dans sa transaction :

```csharp
foreach (var echeance in await moteur.ListerEcheancesDuesAsync(DateTime.Now, ct))
{
    using var portee = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
    await moteur.DeclencherEcheanceAsync(echeance.IdInstance, "planificateur", ct);
    portee.Complete();
}
```

La liste contient les attentes de temps et les escalades (section 3.3) ; l'appelant n'a pas à les distinguer.

`DeclencherEcheanceAsync` est sans effet (`Traitee` à `false`) si l'échéance n'est pas due ou a déjà été déclenchée : le traitement peut tourner en plusieurs exemplaires ou être relancé.

### 6.6 Interrompre une attente

```csharp
var resultat = await moteur.InterrompreAttenteAsync("REMB-42", "essais", noeud: "delai-contestation", cancellationToken: ct);
if (!resultat.Traitee) { /* l'instance n'était pas arrêtée sur cette attente */ }
```

`InterrompreAttenteAsync` fait sortir l'instance active d'une attente de signal ou de temps sans attendre le signal ni la date. Elle sert surtout aux essais systèmes, pour ne pas attendre un délai de plusieurs jours, mais rien n'empêche de l'appeler en production.

- L'instance va au nœud déclaré par `SurInterruption` sur le nœud d'attente, sinon au nœud suivant. Pour une attente de temps, c'est le chemin de l'échéance ; pour une attente de signal, celui du signal principal.
- La sortie est complète : l'échéance d'escalade et l'abonnement au groupe de corrélation sont abandonnés.
- `noeud` est une garde : l'attente n'est interrompue que si l'instance est arrêtée sur ce nœud. Donnez-le pour ne pas interrompre l'attente suivante par un appel en retard.
- `variables` s'utilise comme pour une tâche.
- `assignerProchaineTache: true` assigne à l'acteur de l'appel la tâche que l'interruption crée, s'il y en a une, quelle que soit la règle du nœud : celui qui interrompt l'attente reçoit la tâche suivante.
- Si l'instance n'est pas arrêtée sur une attente de signal ou de temps (tâche ouverte, instance terminée, clé inconnue), l'appel est sans effet : `Traitee` vaut `false`. Une tâche se complète (section 6.3) ; pour le reste, il y a le repositionnement (section 9.3).
- Dans l'historique, la sortie porte la transition `interruption` et l'acteur de l'appel.

### 6.7 Annuler

```csharp
await moteur.AnnulerAsync("REMB-42", "chef", ct);
```

L'annulation touche tout l'arbre : l'instance de tête et ses sous-processus en cours passent à `ANNULEE`, la tâche ouverte est annulée dans le bassin, et les écouteurs sont avisés pour chaque instance. Si l'historique est actif, chaque instance annulée y reçoit un événement `ANNULATION` sur son nœud courant.

### 6.8 Appels simultanés

Chaque instance porte un numéro de version. Si deux appels modifient la même instance en même temps, le second lève `ConflitConcurrenceException` : laissez la transaction s'annuler, puis relisez l'état avant de décider de recommencer.

## 7. Réagir à la fin d'un processus

Un `IEcouteurFinProcessus` est avisé dans la transaction qui termine ou annule une instance. Le module Autofac découvre les écouteurs par balayage.

```csharp
public sealed class CloreDemande(IDepotDemandes demandes) : IEcouteurFinProcessus
{
    public Task SurFinAsync(FinProcessus fin, CancellationToken cancellationToken)
    {
        if (fin.EstSousProcessus || fin.CleDefinition != DemandeRemboursement.CLE_DEFINITION) return Task.CompletedTask;

        return fin.Statut == StatutInstance.ANNULEE
            ? demandes.MarquerAnnuleeAsync(fin.IdAffaire, cancellationToken)
            : demandes.MarquerCloseAsync(fin.IdAffaire, fin.NomFin!, cancellationToken);
    }
}
```

Tous les écouteurs reçoivent toutes les fins, y compris celles des sous-processus : filtrez sur `EstSousProcessus` et `CleDefinition`.

## 8. Faire évoluer une définition

Une définition est du code : une nouvelle version de l'application s'applique aux instances déjà en cours, qui reprennent là où elles étaient arrêtées. Les nœuds où aucune instance ne s'arrête (systémiques, décisions) se modifient librement.

Pour retirer ou renommer un point d'attente, déclarez une correspondance. Les instances arrêtées sur l'ancien nœud sont replacées sur le nouveau :

```csharp
public void Definir(IProcessusBuilder p) => p
    // ...
    .Interactif("controle", "APPROB_REMB", "GESTIONNAIRE")      // s'appelait « approbation »
    // ...
    .Correspondance("approbation", "controle");
```

- Le nouveau nœud doit être un point d'attente de même nature que l'ancien (une tâche pour une tâche, un signal pour un signal).
- L'ancien identifiant ne doit plus être un nœud de la définition.
- Les correspondances s'enchaînent : `a` vers `b`, puis `b` vers `c`.
- Sans correspondance, l'instance lève `NoeudInconnuException` au prochain appel. `ISuiviSentier.VerifierInstancesAsync` la signale avant, et `MigrerInstancesAsync` applique les correspondances en base (section 9).

Ne changez ni la clé d'une définition ni le nom d'une variable tant que des instances en cours les portent.

## 9. Suivre et exploiter

`ISuiviSentier` regroupe les outils de suivi et de support : vérification, migration, repositionnement, liste des instances, historique, diagramme et page HTML d'une instance. Elle est séparée de `IMoteurSentier` et enregistrée par scope comme lui. Le moteur n'appelle jamais ces opérations : l'application les exécute quand elle le décide.

Le rendu (liste des clés, diagrammes, pages HTML) est à part, dans `IVisualisationSentier` : il ne lit jamais la base. Une définition vient du code ; une instance vient des données qu'on lui passe, celles de `ListerInstancesAsync` et `LireHistoriqueAsync` ou d'une autre source (un export, un cache). Elle est enregistrée en singleton et s'utilise sans scope, sans connexion et sans transaction, par exemple dans un outil qui génère la documentation des processus.

### 9.1 Vérifier les instances

```csharp
var orphelines = await suivi.VerifierInstancesAsync(ct);
```

Une instance en cours est orpheline, avec la raison dans `Raison`, si :

- sa définition n'existe plus ;
- son nœud courant n'existe plus et n'a pas de correspondance ;
- le nœud où elle se résout n'est pas de la même nature d'attente (elle attend une tâche, le nœud attend un signal).

L'appel ne modifie rien et ne lit pas les variables des instances saines : il regarde les points d'arrêt distincts, puis ne charge que les orphelines.

### 9.2 Migrer les instances

Une correspondance (section 8) replace une instance à sa prochaine sollicitation, et doit donc rester dans le code tant qu'une instance est arrêtée sur l'ancien nœud. `MigrerInstancesAsync` applique les correspondances en base tout de suite :

```csharp
using var portee = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
var resultat = await suivi.MigrerInstancesAsync(ct);
portee.Complete();

foreach (var m in resultat.Migrations)
    journal.LogInformation("{Definition} : {Nombre} instance(s) de {Ancien} vers {Nouveau}", m.CleDefinition, m.NombreInstances, m.AncienNoeud, m.NouveauNoeud);
```

- Seul le nœud courant change ; la tâche, l'échéance, le groupe et les variables restent tels quels.
- Les orphelines ne sont pas touchées ; elles sont retournées dans `Orphelines`.
- Relancer la migration ne fait rien de plus.
- Quand `Orphelines` est vide après la migration, les correspondances peuvent être retirées du code à la livraison suivante.
- La migration n'écrit rien dans l'historique.

### 9.3 Repositionner une instance

Opération de support, pour une instance coincée : elle la replace sur un nœud de sa définition et l'exécute à partir de là, jusqu'au prochain point d'attente ou à la fin.

```csharp
using var portee = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
var etat = await suivi.RepositionnerAsync("REMB-42", "approbation", "support", cancellationToken: ct);
portee.Complete();
```

- L'instance visée est l'instance active de l'arbre : la tête, ou le sous-processus en cours. Le nœud est cherché dans la définition de cette instance ; inconnu, l'appel lève `NoeudInconnuException`.
- Le nœud visé est exécuté comme à une arrivée normale : une commande s'exécute, un nœud interactif crée une nouvelle tâche, une fin termine l'instance (et le parent reprend, pour un sous-processus).
- La tâche ouverte est annulée dans le bassin, sans sa commande `Apres`. L'échéance et l'abonnement au groupe en cours sont abandonnés.
- `variables` corrige des variables avant la reprise, par exemple celle qui a mené l'instance au mauvais endroit.
- L'opération fonctionne pour une instance orpheline (section 9.1) : c'est le moyen de la sortir d'un nœud retiré sans correspondance.
- `SentierException` si aucune instance n'est en cours pour cette clé (inconnue, terminée ou annulée).
- Dans l'historique, la sortie du nœud quitté porte la transition `repositionnement` et l'acteur de l'appel.

Aucun contrôle n'empêche de sauter des étapes : réservez cette opération au support.

### 9.4 Lister les instances d'une clé

```csharp
foreach (var i in await suivi.ListerInstancesAsync("REMB-42", ct))
    Console.WriteLine($"{i.IdInstance} (parent {i.IdInstanceParent}) {i.CleDefinition}/{i.NoeudCourant} {i.Statut.Libelle} {i.NomFin}");
```

Un sous-processus porte la clé de corrélation de son parent : la liste couvre donc tout l'arbre, la tête et chacun de ses sous-processus, en cours, terminés ou annulés.

- Les instances sont dans l'ordre de création : la tête d'abord, et un parent avant ses enfants.
- `IdInstanceParent` donne la hiérarchie ; il est nul pour la tête (`EstTete`).
- Chaque instance porte son statut, son nœud courant (sa fin si elle est terminée), son attente (`TypeAttente`, `RefTache`, `DateEcheance`, `GroupeSignal`), ses dates de démarrage et de fin, et ses variables.
- La liste est vide si la clé est inconnue. L'appel ne modifie rien et ne dépend pas de `HistoriqueActif`.

### 9.5 Lire l'historique

```csharp
foreach (var e in await suivi.LireHistoriqueAsync("REMB-42", ct))
    Console.WriteLine($"{e.Date:g} {e.CleDefinition}/{e.Noeud} {e.Evenement} {e.Transition} ({e.Acteur})");
```

La liste couvre tout l'arbre de la clé de corrélation, sous-processus compris, dans l'ordre des événements. `Evenement` vaut `ENTREE`, `SORTIE` ou `ANNULATION` ; `Transition` porte la branche, le signal ou la transition empruntée à la sortie, `echeance` pour une escalade, `interruption` pour une attente interrompue et `repositionnement` pour un repositionnement. La liste est vide si `HistoriqueActif` était à `false` ou si la clé est inconnue.

### 9.6 Diagrammes Mermaid

```csharp
foreach (var cle in visualisation.ClesDefinitions)                                       // IVisualisationSentier
    File.WriteAllText($"{cle}.mmd", visualisation.DiagrammeDefinition(cle));

string? diagramme = await suivi.DiagrammeInstanceAsync("REMB-42", cancellationToken: ct);   // null si la clé est inconnue

// Même diagramme, sans base, à partir de données déjà lues :
var instances = await suivi.ListerInstancesAsync("REMB-42", ct);
var historique = await suivi.LireHistoriqueAsync("REMB-42", ct);
diagramme = visualisation.DiagrammeInstance(instances, historique);
```

Les diagrammes se lisent de gauche à droite. Passez `OrientationDiagramme.Verticale` pour les obtenir de haut en bas.

`IVisualisationSentier.DiagrammeDefinition` retourne un `flowchart` Mermaid de la définition. Chaque nœud est libellé par son identifiant, dans une forme qui donne son type. La commande, la requête, le code de tâche et la définition appelée n'y figurent pas : ils sont dans la table des nœuds de la page HTML (section 9.7).

| Nœud | Forme | Ajouté sous l'identifiant |
|---|---|---|
| Systémique | Rectangle | — |
| Décision | Losange | — |
| Interactif | Parallélogramme | — |
| Attente de signal | Stade | — |
| Attente de temps | Hexagone | La durée, si elle est fixe |
| Sous-processus | Rectangle à doubles bords | — |
| Fin | Double cercle | Le nom de la fin, s'il diffère de l'identifiant, coupé aux espaces en lignes courtes |

Un disque plein, sans texte, marque le début : sa flèche mène au premier nœud. Un sous-processus déplié n'en a pas, ses flèches d'entrée suffisent.

Les flèches portent la valeur d'une branche, le signal ou la transition ; une escalade ou une sortie d'interruption est en pointillé.

Avec `deplierSousProcessus: true`, chaque sous-processus devient un cadre qui contient les nœuds de la définition appelée, à toute profondeur. Les flèches qui menaient au sous-processus entrent par son premier nœud, et chacune de ses fins mène où le moteur irait : la sortie déclarée pour ce nom de fin (`Sur`), sinon le nœud suivant. Une définition qui s'appelle elle-même, directement ou non, reste un simple nœud au deuxième passage.

```csharp
File.WriteAllText("vue-complete.mmd", visualisation.DiagrammeDefinition("DemandeRemboursement", deplierSousProcessus: true));
```

`ISuiviSentier.DiagrammeInstanceAsync` dessine l'arbre d'une clé de corrélation : un bloc pour l'instance de tête, puis un par sous-processus en cours. Chaque nœud est rempli de la couleur de son type, la même que sa puce dans la table des nœuds. Le nœud courant de chaque instance a une bordure orange épaisse. Si l'historique est actif, les nœuds déjà traversés ont une bordure verte ; sinon seul le nœud courant est en évidence. Pour une instance terminée ou annulée, seule la tête est dessinée.

### 9.7 Pages HTML

Deux outils retournent une page HTML complète, à écrire dans un fichier ou à servir par un écran de support :

```csharp
File.WriteAllText("DemandeRemboursement.html", visualisation.PageDefinition("DemandeRemboursement"));   // IVisualisationSentier

foreach (var (cle, page) in visualisation.PagesDefinitions())   // toutes les définitions, reliées entre elles
    File.WriteAllText(Path.Combine("Diagrammes", $"{cle}.html"), page);

string? page = await suivi.PageInstanceAsync("REMB-42", ct);   // null si la clé est inconnue
page = visualisation.PageInstance(instances, historique);        // la même, sans base
```

| Page | Contenu |
|---|---|
| `IVisualisationSentier.PageDefinition`, `PagesDefinitions` | Le diagramme, la table des nœuds (type, commande ou tâche, sorties), les correspondances et les définitions qui l'appellent. |
| `ISuiviSentier.PageInstanceAsync`, `IVisualisationSentier.PageInstance` | L'état de la tête, le diagramme de l'arbre, l'état de chaque instance de l'arbre, les variables et les nœuds de l'instance active (nœud courant en évidence), et l'historique. |

- `DiagrammeInstance` et `PageInstance` acceptent les instances dans n'importe quel ordre, mais la tête doit y être (sinon `ArgumentException`). L'historique est facultatif : sans lui, seul le nœud courant est en évidence et la page n'a pas de chronologie.
- **Sous-processus.** Sur la page d'une définition, un sous-processus mène à la page de la définition appelée : clic sur son nœud dans le diagramme, ou sur sa clé dans la table des nœuds et dans le résumé (« Sous-processus appelés »). Le résumé indique aussi par quelles définitions elle est appelée (« Appelé par »), pour remonter. Les liens visent `{clé}.html` dans le même dossier : écrivez les pages sous ce nom, avec `PagesDefinitions`, ou changez `OptionsSentier.ModeleLienDefinition` (par exemple `/processus?cle={0}` pour un écran de support) ; vide, aucun lien n'est fait. Le bouton « Déplier les sous-processus » affiche le diagramme avec les sous-processus dépliés, comme `deplierSousProcessus: true` ; le titre de chaque cadre mène aussi à sa page.
- La page suit le thème clair ou sombre du poste, s'imprime proprement, et offre sur le diagramme le zoom, l'ajustement à la largeur, le plein écran et la copie du code Mermaid. Un grand diagramme est ajusté à la largeur à l'ouverture.
- La page est autonome, sauf Mermaid : le navigateur le charge à l'adresse `OptionsSentier.UrlMermaid`, par défaut sur jsDelivr. Si les postes n'ont pas accès à Internet, hébergez le module Mermaid (ESM) et mettez son adresse dans l'option.
- Tout le contenu est échappé, y compris les valeurs des variables.
- La page d'instance affiche les variables : ne l'exposez qu'aux personnes autorisées à les voir.

## 10. Tester

### Une commande ou une requête seule

Un handler se teste sans moteur : construisez le contexte à la main.

```csharp
var contexte = new ContexteRequete
{
    IdInstance = 1, IdAffaire = 42, CleCorrelation = "REMB-42",
    CleDefinition = DemandeRemboursement.CLE_DEFINITION, Noeud = "a-approuver", NoExecution = 1, Acteur = "test",
    Variables = new Variables().Ecrire(DemandeRemboursement.MONTANT, 750m),
    Parametres = new Parametres().Avec(ExigeApprobation.SEUIL, 500m),
};

Assert.True(await new ExigeApprobation().ExecuterAsync(contexte, CancellationToken.None));
```

### Un processus complet

Le moteur tourne tel quel sur SQLite en mémoire, avec `Sentier.Dapper` et un bassin de test :

```csharp
using var connexion = new SQLiteConnection("Data Source=:memory:");
connexion.Open();

var options = new OptionsSentier { Prefixe = "AT", Suffixe = "TAXE" };
var bd = new AccesBDDapper(connexion, DialecteSentier.Sqlite);
foreach (var script in SchemaSentier.Creation(DialecteSentier.Sqlite, options))
    await bd.ExecuteNonQueryAsync(script);

var moteur = new MoteurSentier(
    new RegistreDefinitions([new DemandeRemboursement(), new Paiement()]),
    bd, resolveur, bassinDeTest, [], options, horlogeDeTest);

var etat = await moteur.DemarrerAsync(new DemandeDemarrage(DemandeRemboursement.CLE_DEFINITION, 42, "REMB-42", "alice")
{
    Variables = new Dictionary<string, object?> { [DemandeRemboursement.MONTANT.Nom] = 750m },
});

Assert.Equal("approbation", etat.NoeudCourant);
```

`tests/Sentier.Tests/Banc.cs` et `tests/Sentier.Tests/Doublures/` montrent un banc complet : bassin en mémoire, écouteur, résolveur et horloge réglable (un `TimeProvider`) pour faire passer les échéances.

## 11. Exceptions

Toutes dérivent de `SentierException`.

| Exception | Cause |
|---|---|
| `DefinitionInvalideException` | La définition est refusée à la construction ; `Erreurs` liste les problèmes. |
| `DefinitionInconnueException` | Aucune définition n'a cette clé. |
| `CleCorrelationDejaUtiliseeException` | Une instance de tête existe déjà avec cette clé de corrélation. |
| `TacheIntrouvableException` | Aucune instance en cours n'attend cette tâche. |
| `TransitionInconnueException` | La transition n'est pas déclarée sur le nœud. |
| `TransitionObligatoireException` | Le nœud déclare des transitions et la complétion n'en nomme aucune. |
| `NoeudInconnuException` | L'instance est arrêtée sur un nœud retiré, sans correspondance. |
| `ConflitConcurrenceException` | L'instance a été modifiée par un autre appel. |
| `BoucleSansFinException` | Plus de `NombreMaxEtapes` nœuds exécutés dans un même appel. |
