# Besoins consolidés — moteur de processus léger (nouvelle version)

> **Objet.** Ce document récapitule, sans code, tout ce que la solution actuelle (SentierV3) fait et les décisions prises en cours de route. Il sert de point de départ pour écrire une nouvelle version à partir de zéro.
>
> **Statut.** Toutes les exigences ci-dessous sont **réalisées et testées** dans la version actuelle, sauf celles de la section 13, qui ont été envisagées puis laissées de côté. Les anciennes « propositions » du document [besoins-bpm-lightweight.md](besoins-bpm-lightweight.md) sont tranchées ici.
>
> **Ce qui n'est pas ici.** Le mode d'emploi détaillé est dans [guide-utilisation.md](guide-utilisation.md), et le branchement dans une application dans [preparation-application-cliente.md](preparation-application-cliente.md).

## Sommaire

1. [Vision et principes](#1-vision-et-principes)
2. [Vocabulaire](#2-vocabulaire)
3. [Livraison et dépendances](#3-livraison-et-dépendances)
4. [Transaction et accès aux données](#4-transaction-et-accès-aux-données)
5. [Définition des processus](#5-définition-des-processus)
6. [Types de nœuds](#6-types-de-nœuds)
7. [Commandes, requêtes, paramètres et variables](#7-commandes-requêtes-paramètres-et-variables)
8. [Points d'entrée du moteur](#8-points-dentrée-du-moteur)
9. [État, cohérence et concurrence](#9-état-cohérence-et-concurrence)
10. [Persistance](#10-persistance)
11. [Suivi et exploitation](#11-suivi-et-exploitation)
12. [Abstractions fournies par l'application cliente](#12-abstractions-fournies-par-lapplication-cliente)
13. [Non retenu dans la version actuelle](#13-non-retenu-dans-la-version-actuelle)
14. [Hors périmètre](#14-hors-périmètre)
15. [Cohabitation avec RHPAM](#15-cohabitation-avec-rhpam)
16. [Limites connues et leçons apprises](#16-limites-connues-et-leçons-apprises)
17. [Critères d'acceptation](#17-critères-dacceptation)

---

## 1. Vision et principes

- **P-1** Un moteur de processus minimaliste, livré en bibliothèque, **embarqué dans l'application cliente**. Pas de serveur, pas de service séparé, pas de fil d'arrière-plan.
- **P-2** Le moteur **orchestre** ; toute la logique d'affaires reste dans l'application, derrière des abstractions.
- **P-3** À chaque sollicitation (démarrage, fin de tâche, signal, échéance, interruption), le moteur exécute les nœuds à la suite **dans une seule transaction, celle de l'application**, jusqu'au prochain point d'attente ou jusqu'à une fin.
- **P-4** Le moteur est **passif** : aucun état statique, aucune minuterie. Il ne travaille que lorsqu'on l'appelle.
- **P-5** Le moteur ne connaît **aucun concept d'affaires** de l'application (ni déclaration, ni période, ni formulaire). Il transporte un identifiant d'affaires sans l'interpréter.
- **P-6** **Exigence primordiale : une définition de processus facile à lire et à modifier**, par quelqu'un qui ne connaît pas le moteur (voir section 5).

## 2. Vocabulaire

| Terme | Sens |
|---|---|
| Définition | Description d'un processus, écrite en code, identifiée par une clé (le code du type de processus). |
| Instance | Une exécution d'une définition. Une instance de tête peut avoir des sous-processus, qui sont aussi des instances. |
| Arbre d'instances | L'instance de tête et ses sous-processus. |
| Nœud | Une étape d'une définition, identifiée par un texte unique dans la définition. |
| Point d'attente | Nœud où l'instance s'arrête : tâche, signal, délai, sous-processus qui attend. |
| Commande | Traitement de l'application exécuté par un nœud systémique ou autour d'une tâche. |
| Requête | Traitement de l'application qui retourne une valeur, utilisée par une décision. |
| Variable | Donnée typée conservée avec l'instance. |
| Paramètre | Donnée typée passée à une commande ou à une requête, fixée dans la définition. |
| Identifiant d'affaires | Nombre entier long fourni au démarrage ; identifie l'objet d'affaires. Le moteur ne l'interprète pas. |
| Clé de corrélation | Texte opaque fourni par l'application au démarrage ; sert à retrouver l'arbre d'instances. |
| Groupe de corrélation | Valeur opaque à laquelle une instance s'abonne pendant une attente de signal, pour recevoir un signal envoyé au groupe. |
| Acteur | L'utilisateur ou le système qui fait l'appel (le « logon »). |
| Bassin de tâches | Système de tâches existant de l'application (assignation, files, affichage). |

## 3. Livraison et dépendances

- **L-1** Cible : .NET 10.
- **L-2** Trois packages NuGet :

| Package | Contenu | Dépendance externe |
|---|---|---|
| Cœur | Builder des définitions, moteur, suivi, SQL et scripts de création des tables | Aucune (BCL seulement) |
| Adaptateur Dapper | Accès aux données sur une connexion ADO.NET ouverte (Oracle, SQLite) | Dapper |
| Module Autofac | Enregistrement du moteur et découverte des définitions, handlers et écouteurs | Autofac |

- **L-3** Le cœur ne dépend d'aucun conteneur d'injection, d'aucun ORM et d'aucune bibliothèque de messagerie (pas de MediatR). Un client qui le veut peut relayer vers MediatR depuis son propre handler.
- **L-4** Le projet qui contient les définitions et les handlers ne référence que le cœur. Seul le projet de composition référence le module Autofac.
- **L-5** Un type par fichier, regroupés par répertoire selon leur rôle (définition, nœuds, moteur, persistance, ports, suivi, données, handlers, exceptions).

## 4. Transaction et accès aux données

- **TX-1** La transaction est **ambiante** : l'application ouvre un scope transactionnel avec le flux asynchrone activé. C'est un prérequis documenté.
- **TX-2** Le moteur n'ouvre ni ne ferme la connexion, ne crée pas de transaction, ne valide et n'annule rien. Le « tout ou rien » repose entièrement sur la transaction de l'application.
- **TX-3** Tout ce qui se passe pendant un appel (moteur, commandes, bassin de tâches, écouteurs de fin) est validé ou annulé d'un bloc avec le travail de l'application.
- **TX-4** Le moteur ne manipule pas la connexion directement. Il passe par un **port d'accès aux données à quatre opérations** : exécuter une commande SQL, lire plusieurs lignes, lire une ligne ou rien, obtenir la valeur suivante d'une séquence. Ces opérations ont **exactement la signature de la couche d'accès existante du client**, pour que l'adaptateur côté client ne soit que de la délégation.
- **TX-5** Le SQL du moteur utilise des paramètres nommés préfixés par deux-points, passés en objet anonyme, et des colonnes aliasées sans soulignement (lisibles par Dapper sous Oracle comme sous SQLite).
- **TX-6** Bases visées : **Oracle** en production, **SQLite** pour les tests. Le même SQL fonctionne sur les deux ; la génération d'identifiant est le seul point propre à chaque base.
- **TX-7** L'adaptateur Dapper accepte une connexion générique (interface ADO.NET), déjà ouverte, et un dialecte (Oracle ou SQLite).

## 5. Définition des processus

### 5.1 Forme

- **DEF-1** Une définition s'écrit **en code**, avec un builder fluide. Ni XML, ni BPMN, ni concepteur graphique.
- **DEF-2** **Une classe par processus**, nommée d'après le processus. Elle expose sa clé et une méthode qui décrit les nœuds.
- **DEF-3** La définition se lit **de haut en bas, dans l'ordre du déroulement normal**.
- **DEF-4** **L'enchaînement est implicite** : un nœud mène au suivant dans le texte. Seuls les embranchements, les retours en arrière et les transitions nommées s'écrivent.
- **DEF-5** Le premier nœud déclaré est le départ.
- **DEF-6** Une instruction « aller à » placée après un nœud le fait mener à un autre nœud que le suivant dans le texte. Elle n'est permise qu'après un nœud qui a une suite.
- **DEF-7** Une décision et une fin n'ont pas de suite implicite : les nœuds écrits après une fin ne sont atteints que par une branche, une transition ou un « aller à ». Cela permet d'écrire les fins alternatives en bas de la définition.
- **DEF-8** Chaque nœud tient sur une ligne, ou sur un petit bloc pour un nœud interactif, une décision, une attente ou un sous-processus.
- **DEF-9** Les commandes et les requêtes sont désignées **par leur type**, jamais par une chaîne : le compilateur vérifie, l'IDE navigue.
- **DEF-10** Ajouter, retirer ou déplacer une étape ne touche que l'endroit concerné.
- **DEF-11** Les sous-processus sont le moyen principal de garder une définition courte : un bloc cohérent ou réutilisé devient une définition à part, appelée en une ligne.
- **DEF-12** Une définition est immuable une fois construite.

### 5.2 Validation

- **DEF-13** Les définitions sont construites et validées **une seule fois**, à la construction du registre des définitions. Le registre refuse de se construire si une définition est invalide.
- **DEF-14** Toutes les erreurs sont rapportées **d'un coup**, dans une seule exception qui en porte la liste.
- **DEF-15** Erreurs détectées :
  - aucun nœud ; nœud sans identifiant ; identifiant utilisé deux fois ;
  - dernier nœud qui n'est pas une fin ;
  - branche, transition, escalade, nœud d'interruption ou « aller à » vers un nœud inexistant ;
  - « aller à » placé après une décision ou une fin ;
  - décision sans branche par défaut, ou valeur de branche d'un autre type que le résultat ;
  - nœud inatteignable depuis le départ ;
  - nœud depuis lequel aucune fin n'est atteignable ;
  - paramètre obligatoire d'une commande ou d'une requête non fourni ;
  - signal, groupe de corrélation, échéance ou nœud d'interruption déclaré deux fois sur un même nœud ;
  - correspondance invalide (voir 5.3) ;
  - sous-processus appelant une définition inconnue ; deux définitions de même clé.
- **DEF-16** Un simple test unitaire qui construit le registre suffit à garantir que toutes les définitions sont valides.

### 5.3 Évolution des définitions

- **DEF-17** Les définitions **ne sont pas enregistrées en base** et **ne sont pas versionnées**. Une instance ne conserve que la clé de sa définition, son nœud courant et ses données.
- **DEF-18** Quand le code change, **toutes les instances en cours suivent la nouvelle définition** à leur prochaine sollicitation (comportement attendu par les utilisateurs, comme avec RHPAM).
- **DEF-19** Conséquence : l'identifiant d'un nœud d'attente, la clé d'une définition et le nom d'une variable sont des **contrats**. Les nœuds où aucune instance ne s'arrête (systémiques, décisions) se modifient librement.
- **DEF-20** **Correspondance** : pour retirer ou renommer un point d'attente, la définition déclare « ancien nœud → nouveau nœud ». Une instance arrêtée sur l'ancien est replacée sur le nouveau à sa prochaine sollicitation. Règles :
  - le nouveau nœud est un point d'attente de **même nature** que l'ancien ;
  - l'ancien identifiant n'est plus un nœud de la définition ;
  - les correspondances s'enchaînent (a → b, puis b → c).
- **DEF-21** Sans correspondance, une instance arrêtée sur un nœud disparu lève une erreur explicite au prochain appel. Le suivi permet de la détecter avant (section 11).
- **DEF-22** Si une nouvelle version retire l'échéance d'un nœud, les instances déjà arrêtées dessus continuent d'attendre, sans échéance.

## 6. Types de nœuds

| Nœud | Comportement | L'instance s'arrête ? |
|---|---|---|
| Systémique | Exécute une commande, puis continue. | Non |
| Décision sur requête | Exécute une requête ; le résultat choisit la branche. | Non |
| Décision sur variable | La valeur d'une variable choisit la branche. | Non |
| Interactif | Commande « avant » facultative, création d'une tâche dans le bassin, attente, commande « après » facultative à la complétion. | Oui |
| Attente de signal | Attend un ou plusieurs signaux nommés. | Oui |
| Attente de temps | Attend une durée, ou la date portée par une variable. | Oui |
| Sous-processus | Démarre une instance enfant d'une autre définition. | Seulement si l'enfant s'arrête |
| Fin | Termine l'instance avec un nom d'issue. | — |

### 6.1 Décision

- **N-1** Branches « si valeur → nœud », comparées dans l'ordre par égalité, plus une branche par défaut **obligatoire**.
- **N-2** Le résultat peut être de tout type comparable par égalité (booléen, texte, entier, décimal, énumération). La valeur d'une branche doit être du **type exact** du résultat ; un écart est une erreur de validation.
- **N-3** Une décision sur requête peut recevoir des paramètres, déclarés dans le même bloc que les branches.

### 6.2 Nœud interactif

- **N-4** Porte un **code de tâche** et un **code de rôle**, transmis au bassin à la création.
- **N-5** La commande **avant** s'exécute dans l'appel qui crée la tâche, juste avant sa création. La commande **après** s'exécute dans l'appel qui complète la tâche, après le versement des données reçues dans les variables.
- **N-6** **Transitions nommées** : l'appelant choisit une transition par son nom en complétant la tâche ; il ne désigne jamais un nœud. Sans transition, l'instance va au nœud suivant. Une transition non déclarée est une erreur.
- **N-7** **Escalade** facultative (voir 6.6).
- **N-7a** **Règle d'assignation** facultative, qui désigne le logon transmis au bassin : le dernier acteur ayant complété la tâche d'un nœud interactif donné (même processus, même définition ; une sortie par échéance ou repositionnement n'est pas une complétion ; exige l'historique), l'acteur de l'appel, l'acteur de création du processus, ou le logon porté par une variable. Si la règle ne désigne personne, la tâche va à la file du rôle. Exemple : correction → autorisation (refus) → retour en correction, assigné au correcteur.
- **N-7b** **Indicateur de tâche de révision** facultatif, déclaré sur le nœud et transmis au bassin avec chaque tâche créée sur ce nœud. Sans déclaration, il est faux. Le bassin en fait l'usage qu'il veut (file, affichage, droits). Pour une tâche de révision, la demande porte aussi le **logon de la tâche précédente** : le dernier acteur qui a complété une tâche dans le processus, sous-processus compris (une sortie par échéance ou repositionnement n'est pas une complétion ; exige l'historique). Ce n'est pas toujours l'acteur de l'appel : un signal ou une échéance peut s'intercaler entre les deux tâches.

### 6.3 Attente de signal

- **N-8** Le signal principal mène au nœud suivant. D'autres signaux peuvent être acceptés, chacun menant à son propre nœud. L'appelant n'a plus à essayer une liste de noms.
- **N-9** Des transitions nommées peuvent être déclarées ; l'émetteur du signal peut en nommer une pour choisir la destination.
- **N-10** **Groupe de corrélation** facultatif, valeur fixe ou lue dans une variable :
  - l'instance s'abonne en arrivant sur le nœud et se désabonne en le quittant, **quelle que soit la sortie** (signal, échéance, interruption, annulation, repositionnement) ;
  - une instance peut s'abonner à des groupes différents à des nœuds différents ;
  - avec une variable, celle-ci doit être écrite avant l'arrivée sur le nœud ; absente ou vide, c'est une erreur ;
  - le signal ciblé par clé de corrélation atteint toujours le nœud, abonné ou non.
- **N-11** Escalade facultative (voir 6.6) et nœud d'interruption facultatif (voir 6.7).

### 6.4 Attente de temps

- **N-12** Durée fixe, ou date lue dans une variable. L'échéance est calculée à l'arrivée sur le nœud ; avec une variable absente, c'est une erreur.
- **N-13** Le moteur ne déclenche rien seul : c'est le traitement planifié de l'application qui fait avancer l'instance (section 8.5).
- **N-14** Nœud d'interruption facultatif (voir 6.7).

### 6.5 Sous-processus

- **N-15** Un sous-processus est **une définition comme une autre**, appelée par sa clé. Il n'y a pas de type distinct pour les sous-processus.
- **N-16** L'enfant hérite de la clé de corrélation et de l'identifiant d'affaires du parent.
- **N-17** L'enfant reçoit une **copie des variables du parent** ; à sa fin, ses variables sont **reversées** dans celles du parent.
- **N-18** Le **nom de la fin** atteinte par l'enfant peut choisir le nœud de reprise du parent (« sur fin X → nœud »). Sans correspondance, le parent va au nœud suivant.
- **N-19** L'enfant s'exécute dans la même transaction que le parent. S'il n'a aucun point d'attente, il s'exécute en entier dans le même appel et le parent continue aussitôt.
- **N-20** Un sous-processus peut être exécuté plusieurs fois (boucle dans le parent).

### 6.6 Escalade (échéance sur une tâche ou un signal)

- **N-21** Un nœud interactif ou une attente de signal peut déclarer un délai (durée, ou date dans une variable) et un **nœud d'escalade**, pour éviter les instances bloquées indéfiniment.
- **N-22** L'échéance est calculée à l'arrivée sur le nœud. Un nœud quitté à temps n'a plus d'échéance.
- **N-23** Au déclenchement : pour un nœud interactif, la tâche ouverte est **annulée dans le bassin** et la commande « après » **n'est pas exécutée** ; l'instance va au nœud d'escalade.
- **N-24** Dans l'historique, la sortie par escalade porte une transition réservée (« echeance »).

### 6.7 Interruption d'une attente

- **N-25** Une attente de signal ou de temps peut déclarer un **nœud d'interruption**, visé quand l'attente est interrompue (section 8.6). Sans cette déclaration, l'interruption mène au nœud suivant (chemin de l'échéance pour une attente de temps, du signal principal pour une attente de signal).

### 6.8 Fin

- **N-26** **Fins multiples et nommées** : un processus peut se terminer à plusieurs endroits ; chaque fin porte un nom d'issue (par exemple « cotisée », « annulée », « doublon »). Sans nom explicite, la fin porte l'identifiant du nœud.
- **N-27** Le nom de la fin est conservé avec l'instance et transmis aux écouteurs de fin.

### 6.9 Garde contre les boucles

- **N-28** Nombre maximal de nœuds exécutés par appel, configurable (défaut : 1000). Au-delà, erreur explicite : la transaction de l'application est alors annulée.

## 7. Commandes, requêtes, paramètres et variables

### 7.1 Handlers

- **H-1** La classe désignée dans la définition **est le handler lui-même**. Une commande implémente une interface asynchrone sans résultat ; une requête, une interface asynchrone qui retourne un résultat typé.
- **H-2** Un handler reçoit ses dépendances par son constructeur, depuis le conteneur de l'application, **résolu dans le scope courant** : il partage la connexion, la transaction et le contexte utilisateur de l'appel.
- **H-3** Une nouvelle instance de handler à chaque exécution ; pas d'état dans un handler.
- **H-4** Une commande peut lire et **écrire** les variables. Une requête lit et retourne, sans rien modifier.
- **H-5** Un handler **n'appelle pas le moteur**. Pour orienter la suite, une commande écrit des variables que la définition utilise ensuite.
- **H-6** Une exception dans un handler fait échouer l'appel ; rien n'est conservé si l'application ne valide pas sa transaction.

### 7.2 Contexte toujours transmis

- **H-7** Chaque handler reçoit un contexte fourni par le moteur : identifiant de l'instance (l'enfant dans un sous-processus), **identifiant d'affaires (toujours présent)**, clé de corrélation, clé de définition, nœud, acteur, accès aux variables, paramètres.
- **H-8** Une commande qui n'a besoin que de l'identifiant d'affaires ne déclare **aucun paramètre**.
- **H-9** Un handler se teste seul, sans moteur, en construisant le contexte à la main.

### 7.3 Ni modèle, ni chaîne magique

- **H-10** Il n'y a pas d'objet commande ou requête à écrire, et **aucun nom de paramètre ou de variable n'est répété en chaîne** entre la définition et le handler.
- **H-11** Un **paramètre** est une clé typée, déclarée **une seule fois**, en constante sur la classe du handler. La définition et le handler utilisent cette même constante.
- **H-12** Dans la définition, un paramètre reçoit soit une **valeur fixe**, soit la **valeur d'une variable de l'instance**, lue au moment de l'appel. Le compilateur vérifie que la valeur ou la variable est du type du paramètre.
- **H-13** Un paramètre est **obligatoire par défaut** ; un paramètre obligatoire non fourni est une erreur de validation. Un paramètre peut être déclaré facultatif ; absent, il se lit à la valeur par défaut de son type.
- **H-14** Les paramètres servent à ce qui change d'un appel à l'autre de la même commande. Un handler qui n'a besoin que d'une variable la lit directement par sa constante.
- **H-15** Abandonné par rapport à la V2 : les paramètres nommés par chaîne et la liaison aux propriétés d'une classe de paramètres.

### 7.4 Variables

- **V-1** Les variables d'une définition sont déclarées **une seule fois**, en constantes typées sur la classe de la définition, puis réutilisées partout (paramètres, décisions, échéances, groupes, handlers). Le nom n'est écrit qu'à la déclaration ; c'est lui qui est conservé en base.
- **V-2** Types offerts : texte, entier, entier long, booléen, décimal, date, et tout type sérialisable en JSON.
- **V-3** Les variables entrent par : les données d'un démarrage, d'une complétion de tâche, d'un signal, d'une interruption ou d'un repositionnement ; l'écriture par une commande ; la fin d'un sous-processus.
- **V-4** Une variable absente se lit à la valeur par défaut de son type.
- **V-5** Les variables écrites sont enregistrées avec l'instance au prochain point d'attente ou à la fin.
- **V-6** Bonne pratique documentée : réserver les variables à ce qui sert au déroulement ; les données d'affaires restent dans les tables de l'application, retrouvées par l'identifiant d'affaires.

## 8. Points d'entrée du moteur

Tous les appels reçoivent un **acteur**, transmis aux handlers, au bassin, aux écouteurs et à l'historique. Toute opération qui fait avancer une instance **retourne l'état atteint** : l'appelant n'a jamais à interroger en boucle.

### 8.1 Démarrer

- **API-1** Entrées : clé de définition, identifiant d'affaires, clé de corrélation, acteur, données initiales facultatives, option « assigner la première tâche à l'acteur ».
- **API-2** L'option d'assignation est transmise au bassin pour les tâches créées par cet appel ; l'assignation reste une décision du bassin. Une seule opération de démarrage remplace les deux démarrages actuels (avec et sans assignation).
- **API-3** Une clé de corrélation déjà portée par une instance de tête est refusée par une erreur explicite, **garantie en base** (section 10).
- **API-4** Le démarrage différé (« éventuellement ») reste côté application : c'est un message asynchrone qui appelle ce démarrage.

### 8.2 Compléter une tâche

- **API-5** Entrées : référence de la tâche dans le bassin, acteur, transition facultative, données facultatives.
- **API-6** Les données sont versées dans les variables avant la commande « après ».
- **API-7** Si aucune instance en cours n'attend cette tâche : erreur explicite. Compléter deux fois la même tâche ne fait donc pas avancer deux fois.
- **API-8** Transition non déclarée sur le nœud : erreur explicite.

### 8.3 Envoyer un signal

- **API-9** Trois modes :
  - **ciblé** : à l'arbre désigné par une clé de corrélation ; atteint le nœud actif, qu'il soit dans la tête ou dans un sous-processus ;
  - **diffusé** : à toutes les instances qui attendent ce signal ;
  - **de groupe** : aux seules instances abonnées à un groupe de corrélation ; une instance abonnée qui n'attend pas ce signal est ignorée.
- **API-10** Les trois modes acceptent un **filtre facultatif par définition** : le signal n'est remis que si le nœud en attente appartient à une instance de cette définition (remplace le ciblage par type de sous-processus).
- **API-11** Un signal peut porter une transition nommée et des données versées dans les variables.
- **API-12** **Signal conditionnel** : si rien n'attend le signal, ce n'est pas une erreur ; le résultat l'indique et l'instance ne bouge pas. Le signal n'est **pas mis en file** ; il est perdu.
- **API-13** Les modes diffusé et de groupe retournent l'état des instances qui ont avancé. Elles avancent toutes dans la transaction de l'appel : l'échec d'une seule annule l'envoi pour toutes (jugé acceptable).

### 8.4 Consulter l'état

- **API-14** Par clé de corrélation ; rien si la clé est inconnue. Le moteur est la **source de vérité** sur la vie d'une instance.
- **API-15** L'état contient : identifiant de l'instance de tête (le « numéro de processus »), statut (en cours, terminée, annulée), nom de la fin, instance active et sa définition (tête ou sous-processus), nœud courant, type d'attente, code et référence de la tâche attendue, date d'échéance (attente de temps ou escalade), groupe de corrélation, **signaux attendus**, copie des variables de l'instance active.

### 8.5 Échéances

- **API-16** Le moteur n'a pas de minuterie. Il expose :
  - la **liste des échéances dues** à un instant donné, attentes de temps et escalades confondues (l'appelant n'a pas à les distinguer) ;
  - le **déclenchement** d'une échéance, par identifiant d'instance.
- **API-17** Un traitement planifié de l'application liste puis déclenche les échéances une à une, **chacune dans sa propre transaction**.
- **API-18** Le déclenchement est **idempotent** : sans effet (et le résultat l'indique) si l'échéance n'est pas due ou a déjà été déclenchée. Le traitement peut tourner en plusieurs exemplaires ou être relancé.

### 8.6 Interrompre une attente

- **API-19** Par clé de corrélation, avec une **garde facultative sur le nœud attendu** et des données facultatives.
- **API-20** Fait sortir l'instance active d'une attente de signal ou de temps sans attendre le signal ni la date. La sortie est **complète** : l'échéance d'escalade et l'abonnement au groupe sont abandonnés. L'instance va au nœud d'interruption déclaré, sinon au nœud suivant.
- **API-21** La garde évite qu'un appel en retard interrompe l'attente suivante.
- **API-22** Si l'instance n'est pas arrêtée sur une attente de signal ou de temps (tâche ouverte, instance terminée, clé inconnue, garde non respectée) : sans effet, le résultat l'indique.
- **API-23** Sert surtout aux **essais systèmes** (ne pas attendre un délai de plusieurs jours) ; utilisable en production.
- **API-24** Dans l'historique, la sortie porte une transition réservée (« interruption ») et l'acteur.
- **API-24a** Option « assigner la prochaine tâche à l'acteur » : la tâche créée par cet appel est assignée à celui qui interrompt, comme l'option du démarrage. L'option de l'appel l'emporte sur la règle d'assignation du nœud.

### 8.7 Annuler

- **API-25** Par clé de corrélation. L'annulation touche **tout l'arbre** : la tête et ses sous-processus en cours passent à « annulée », la tâche ouverte est annulée dans le bassin, l'échéance et l'abonnement au groupe sont abandonnés, les écouteurs sont avisés **pour chaque instance**, et l'historique reçoit un événement d'annulation par instance.

## 9. État, cohérence et concurrence

- **ET-1** **Un seul nœud actif par arbre d'instances** : pas de parallélisme. Un signal ciblé atteint donc sans ambiguïté le nœud en attente.
- **ET-2** Clé de corrélation : opaque, fournie par l'application, **unique parmi les instances de tête**, héritée par les sous-processus.
- **ET-3** Identifiant d'affaires : entier long, conservé sans interprétation, hérité par les sous-processus, remis à chaque handler et au bassin.
- **ET-4** Identifiants d'instance et de tâche : entiers longs. Le numéro de processus retourné est l'identifiant de l'instance de tête.
- **ET-5** **Concurrence optimiste** par numéro de version sur chaque instance, sans verrou de ligne. Deux appels qui modifient la même instance en même temps : le second lève une erreur de conflit ; l'application laisse sa transaction s'annuler, relit l'état et décide de recommencer.
- **ET-6** **Idempotence** : compléter deux fois la même tâche ou déclencher deux fois la même échéance ne fait pas avancer l'instance deux fois.
- **ET-7** Dates en **heure locale**, lues d'une horloge remplaçable (horloge du système par défaut), pour faire passer les échéances dans les tests.
- **ET-8** Toutes les erreurs du moteur dérivent d'une exception de base commune. Erreurs typées : définition invalide (avec la liste des problèmes), définition inconnue, clé de corrélation déjà utilisée, tâche introuvable, transition inconnue, nœud inconnu, conflit de concurrence, boucle sans fin.

## 10. Persistance

### 10.1 Principes

- **PER-1** Le moteur conserve lui-même l'état des instances, dans **ses propres tables**, à travers l'accès aux données de l'application.
- **PER-2** Le package **n'exécute jamais de DDL ni de migration**. Il fournit les scripts de création, par dialecte (Oracle, SQLite) ; l'application les passe dans ses livraisons ou dans la préparation de ses tests.
- **PER-3** Seule configuration : un **préfixe** et un **suffixe**, fournis à l'enregistrement, appliqués aux noms de **tables et de séquences** (pas aux colonnes). Exemple de la convention du client : `AT_…_TAXE`. Un préfixe ou un suffixe qui n'est pas un identifiant simple (lettres, chiffres, soulignement) est refusé.
- **PER-4** Les noms de tables, colonnes, séquences, index et contraintes ont été **révisés par le client** selon les mnémoniques de son environnement et sont **fixes**. Les valeurs codées restent provisoires.
- **PER-5** Identifiants alimentés par séquence Oracle ; sous SQLite, chaque « séquence » est une table à auto-incrément du même nom, avec une colonne `ID`.
- **PER-6** Variables d'instance en **JSON** dans une colonne texte long.
- **PER-7** **Pas de table** pour les signaux attendus, les abonnements ni les échéances : avec un seul nœud actif par instance, le nœud courant et la définition en code suffisent.
- **PER-8** Dans le code, ces noms doivent être regroupés en un petit nombre d'endroits (noms des objets, schéma, SQL, valeurs codées), pour qu'une révision de nommage soit localisée.

### 10.2 Table des instances — `{PRÉFIXE}_INSTC_PROCS_{SUFFIXE}`

Une ligne par instance (tête ou sous-processus).

| Colonne | Type logique | Rôle |
|---|---|---|
| `NO_SEQ_INSTC_PROCS` | Entier long | Identifiant, par séquence |
| `ID_AFFA` | Entier long | Identifiant d'affaires ; hérité par les sous-processus |
| `CLE_CORREL` | Texte | Clé de corrélation ; héritée par les sous-processus |
| `CLE_DEFIN` | Texte | Définition exécutée |
| `NO_SEQ_PARN_INSTC_PROCS` | Entier long, nul | Instance parente, pour un sous-processus |
| `ID_NOEUD_COUR` | Texte | Nœud où l'instance est arrêtée |
| `TE_SEQ_INSTC_PROCS` | Texte court | Statut |
| `NOM_FIN` | Texte, nul | Nom de la fin atteinte |
| `TYP_ATTEN` | Texte court, nul | Type d'attente |
| `REF_TACHE` | Entier long, nul | Identifiant de la tâche dans le bassin |
| `DAT_ECHNC` | Date-heure, nul | Échéance (attente de temps ou escalade) |
| `CLE_GROUP_CORREL_SIGNL` | Texte, nul | Groupe de corrélation de l'attente en cours |
| `VAR_JSON` | Texte long | Variables, en JSON |
| `NO_VERSI` | Entier | Concurrence optimiste |
| `NO_EXECU` | Entier long | Numéro de la dernière exécution, remis aux handlers (`NoExecution`) |
| `LOGON_CREA` | Texte | Acteur du démarrage |
| `DH_CREA`, `DH_MODIF` | Date-heure | |
| `DH_FIN` | Date-heure, nul | |

### 10.3 Table de l'historique — `{PRÉFIXE}_HIST_INSTC_PROCS_{SUFFIXE}`

Alimentée seulement si l'option d'historique est active (désactivée par défaut). La table est créée dans tous les cas.

| Colonne | Type logique | Rôle |
|---|---|---|
| `NO_SEQ_HIST_INSTC_PROCS` | Entier long | Identifiant, par séquence |
| `NO_SEQ_INSTC_PROCS` | Entier long | Instance concernée |
| `ID_NOEUD` | Texte | Nœud |
| `ID_EVEN` | Texte court | Événement |
| `ID_CHEM` | Texte, nul | Transition empruntée à la sortie |
| `LOGON` | Texte, nul | Acteur de l'appel |
| `DH_CREA` | Date-heure | |

### 10.4 Autres objets

| Objet | Nom | Rôle |
|---|---|---|
| Séquence | `{PRÉFIXE}_NO_SEQ_INSTC_PROCS_{SUFFIXE}` | Identifiant des instances |
| Séquence | `{PRÉFIXE}_NO_SEQ_HIST_INSTC_PROCS_{SUFFIXE}` | Identifiant de l'historique |
| Clé primaire | `PK_01_{table des instances}` | Identifiant |
| Clé primaire | `PK_01_{table de l'historique}` | Identifiant |
| Index unique | `IX_01_{table des instances}` | Clé de corrélation **des instances de tête seulement** |
| Index | `IX_02_{table des instances}` | Clé de corrélation |
| Index | `IX_03_{table des instances}` | Référence de tâche |
| Index | `IX_04_{table des instances}` | Statut, type d'attente, échéance (liste des échéances dues) |
| Index | `IX_05_{table des instances}` | Groupe de corrélation |
| Index | `IX_01_{table de l'historique}` | Instance |

Les index et contraintes prennent le nom complet de leur table.

### 10.5 Valeurs codées (provisoires)

| Colonne | Valeurs |
|---|---|
| Statut | `EN_COURS`, `TERMINEE`, `ANNULEE` |
| Type d'attente | `TACHE`, `SIGNAL`, `TEMPS`, `SOUS_PROC` |
| Événement d'historique | `ENTREE`, `SORTIE`, `ANNULATION` |
| Transition (réservées par le moteur) | `echeance`, `interruption`, `repositionnement` ; les autres viennent des définitions (branche, signal, transition nommée) |

### 10.6 Types Oracle

Entier long sur 19 chiffres pour les identifiants et références ; entier sur 10 chiffres pour la version ; texte de 200 caractères ; texte de 10 pour statut, type d'attente et événement ; CLOB pour le JSON ; TIMESTAMP pour les dates.

### 10.7 Montée de version d'une base existante

À documenter pour toute base créée avec une version antérieure : ajout de la colonne du groupe de corrélation et de son index, ajout de l'index unique sur la clé des têtes (échoue si la table contient déjà deux têtes de même clé).

## 11. Suivi et exploitation

- **SUI-1** Une interface de suivi **séparée** des points d'entrée du moteur regroupe les outils de support. Le moteur ne l'appelle jamais ; l'application l'exécute quand elle le décide (au démarrage, à une livraison, depuis un écran de support).
- **SUI-2** **Liste des clés** des définitions enregistrées. Avec les diagrammes (SUI-7, SUI-8) et les pages (SUI-9), elle forme une interface de rendu **à part**, qui ne lit jamais la base (une instance est rendue à partir des données passées en paramètre) : singleton, utilisable sans scope, sans connexion ni transaction.
- **SUI-3** **Vérification des instances** : liste des instances en cours que le code livré ne sait plus faire avancer, avec la raison :
  - définition retirée ;
  - nœud retiré sans correspondance ;
  - nœud devenu d'une autre nature d'attente.
  La vérification ne modifie rien et reste économe : elle examine les points d'arrêt distincts, puis ne charge que les orphelines. Résoudre le suivi construit le registre : une définition invalide est donc signalée dès le démarrage de l'application.
- **SUI-4** **Migration** : applique en base les correspondances aux instances en cours, ce qui permet ensuite de les retirer du code.
  - seul le nœud courant change (tâche, échéance, groupe et variables restent) ;
  - les orphelines ne sont pas touchées et sont retournées ;
  - relancer ne fait rien de plus ;
  - retourne, par définition, le nombre d'instances déplacées d'un ancien nœud vers un nouveau ;
  - n'écrit rien dans l'historique ; s'exécute dans la transaction de l'application.
- **SUI-5** **Repositionnement** (opération de support, aucun contrôle de saut d'étapes) :
  - vise l'instance active de l'arbre ; le nœud est cherché dans sa définition (inconnu : erreur) ;
  - la tâche ouverte est annulée dans le bassin, sans sa commande « après » ; l'échéance et l'abonnement sont abandonnés ;
  - des données facultatives corrigent les variables avant la reprise ;
  - le nœud visé est exécuté comme à une arrivée normale, jusqu'au prochain point d'attente ou à la fin (et le parent reprend si c'est la fin d'un sous-processus) ;
  - fonctionne pour une instance orpheline : c'est le moyen de la sortir d'un nœud retiré ;
  - erreur si aucune instance n'est en cours pour la clé ;
  - transition réservée « repositionnement » dans l'historique.
- **SUI-6** **Historique** d'un arbre d'instances (sous-processus compris), dans l'ordre des événements : date, définition, nœud, événement, transition, acteur. Vide si l'historique n'était pas actif ou si la clé est inconnue.
- **SUI-7** **Diagramme Mermaid d'une définition**, horizontal par défaut, vertical sur demande. Une forme par type de nœud (rectangle pour systémique, losange pour décision, parallélogramme pour interactif, stade pour signal, hexagone pour temps, double bordure pour sous-processus, double cercle pour fin, disque plein sans texte pour le début, relié au premier nœud), libellée par l'identifiant du nœud ; seuls la durée d'une attente de temps et le nom de fin, s'il diffère, s'y ajoutent. Commande, requête, code de tâche et définition appelée sont dans la table des nœuds de la page HTML. Sur demande, les sous-processus sont dépliés en cadres contenant leurs nœuds, leurs fins reliées aux sorties du parent. Flèches étiquetées par la branche, le signal ou la transition ; escalade et interruption en pointillé.
- **SUI-8** **Diagramme Mermaid d'un arbre d'instances** : un bloc pour la tête, un par sous-processus en cours ; le nœud courant de chacun en évidence ; si l'historique est actif, les nœuds déjà traversés sont colorés. Pour une instance terminée ou annulée, seule la tête est dessinée.
- **SUI-9** **Pages HTML autonomes** :
  - d'une définition : diagramme (avec bouton pour déplier les sous-processus), table des nœuds (type, commande ou tâche, sorties), correspondances, définitions appelantes ; chaque sous-processus mène à la page de sa définition ;
  - d'un arbre d'instances : état de la tête, diagramme de l'arbre, état de chaque instance, variables et nœuds de l'instance active, historique.
  Tout le contenu est échappé. Seul Mermaid est chargé de l'extérieur, à une adresse configurable (CDN public par défaut) pour les postes sans accès Internet. La page d'instance affiche les variables : à réserver aux personnes autorisées.

## 12. Abstractions fournies par l'application cliente

| Abstraction | Obligatoire | Rôle | Durée de vie |
|---|---|---|---|
| Options | Oui | Préfixe, suffixe, historique actif, nombre maximal d'étapes, adresse de Mermaid | Singleton |
| Accès aux données | Oui | Quatre opérations (section 4) sur la connexion qui participe à la transaction | Par scope |
| Bassin de tâches | Oui (même sans nœud interactif : une implémentation qui refuse suffit) | Créer une tâche (retourne sa référence) ; annuler une tâche ouverte | Par scope |
| Résolveur de handlers | Oui (fourni par le module Autofac) | Créer une commande ou une requête par son type, dans le scope courant | Par scope |
| Définitions | Au moins une | Une classe par processus | Singleton |
| Commandes, requêtes | Selon les définitions | Logique d'affaires | Une instance par exécution |
| Écouteurs de fin | Non | Avisés dans la transaction qui termine ou annule une instance | Par scope |
| Horloge | Non | Heure locale ; horloge du système par défaut | Singleton |

Précisions :

- **ABS-1** La demande de création de tâche porte : code de tâche, code de rôle, instance, identifiant d'affaires, clé de corrélation, définition, nœud, acteur de l'appel, acteur de création du processus (celui de l'instance de tête), logon à qui assigner la tâche (option de l'appel, sinon règle du nœud ; vide pour la file du rôle), indicateur de tâche de révision et, pour une révision, logon de la tâche précédente. Le bassin reste propriétaire de l'assignation, des files et de l'affichage.
- **ABS-2** Les écouteurs de fin reçoivent **toutes** les fins, sous-processus compris, avec : instance, instance parente (donc l'indicateur « sous-processus »), définition, identifiant d'affaires, clé de corrélation, statut (terminée ou annulée), nom de la fin, acteur. Zéro, un ou plusieurs écouteurs.
- **ABS-3** **Module Autofac** : l'enregistrement tient en une ligne (options et assemblies à balayer), plus les deux adaptateurs obligatoires. Le module :
  - découvre par balayage les définitions (singletons), les commandes et requêtes (sous leur propre type, une instance par résolution) et les écouteurs (par scope) ; toutes classes concrètes, publiques ou non, imbriquées comprises ; un filtre facultatif restreint le balayage ;
  - enregistre le registre (singleton, construit et validé à sa première résolution), le résolveur, le moteur et le suivi (par scope) ;
  - utilise l'horloge enregistrée par l'application s'il y en a une.
- **ABS-4** **Sans Autofac**, l'application construit elle-même le registre, le moteur et le suivi, et fournit un résolveur. Le guide montre comment faire avec le conteneur de Microsoft.
- **ABS-5** Le moteur ne doit jamais être résolu depuis le conteneur racine ni gardé dans un singleton (il tiendrait une connexion périmée).
- **ABS-6** La validation des définitions ne vérifie pas le conteneur : un **test de composition** (résoudre chaque handler et le moteur dans un scope) est recommandé.
- **ABS-7** Le **déclencheur d'échéances** n'est pas une abstraction du package, mais un traitement planifié que l'application doit avoir dès qu'une définition utilise une attente de temps ou une escalade.

## 13. Non retenu dans la version actuelle

Envisagé au départ, non réalisé. À reconsidérer pour la nouvelle version.

| Sujet | État |
|---|---|
| Signalement des autres événements du cycle de vie (démarrage, entrée et sortie de nœud, suspension) | Non fait ; l'historique en base couvre le besoin de suivi. |
| Observabilité (journalisation, traces distribuées) | Non fait ; aucune dépendance de journalisation dans le cœur. |
| Package de test distinct avec implémentations en mémoire | Non fait ; les tests tournent sur SQLite en mémoire avec des doublures (bassin, écouteur, résolveur, horloge réglable) qui pourraient devenir ce package. |
| Correspondance de variables explicite entre parent et sous-processus (entrées et sorties déclarées) | Remplacé par la copie complète à l'appel et le reversement complet au retour. |

## 14. Hors périmètre

- Concepteur graphique, import ou export BPMN.
- Parallélisme (passerelles de division et de jonction).
- Gestion des utilisateurs, des rôles et des assignations (responsabilité du bassin).
- Reprises automatiques, compensation, sagas distribuées.
- Définitions enregistrées en base et versionnées.
- Migration d'instances de RHPAM vers le nouveau moteur.
- Multi-locataire.
- Mise en file des signaux reçus quand rien ne les attend.

## 15. Cohabitation avec RHPAM

Contexte : l'application utilise déjà RHPAM derrière une façade de processus d'affaires. La cohabitation des deux moteurs est **permanente**. Ces exigences portent sur l'**application cliente**, pas sur le package ; elles expliquent plusieurs choix du moteur.

### 15.1 Principes

- **COH-1** La façade d'affaires reste côté application. Une implémentation par moteur, plus une implémentation d'**aiguillage** qui délègue à la bonne. Les appelants existants (une cinquantaine de références) ne changent pas.
- **COH-2** Aiguillage en deux temps, côté application : le catalogue associe une catégorie (plus un critère facultatif) à un type de processus ; le type de processus porte son moteur. Basculer un type revient à changer ce mode.
- **COH-3** Le code du type de processus sert de **clé de définition** dans le nouveau moteur.
- **COH-4** Une instance reste sur le moteur qui l'a démarrée jusqu'à sa fin.
- **COH-5** Les tâches du bassin portent le moteur d'origine, pour acheminer la complétion.
- **COH-6** Un processus ne peut pas appeler un sous-processus hébergé par l'autre moteur : un parent et ses sous-processus basculent ensemble.
- **COH-7** La garantie transactionnelle ne vaut que pour le nouveau moteur ; un appel acheminé vers RHPAM reste hors transaction.
- **COH-8** Le signal diffusé est traité par chaque implémentation pour son propre moteur.

### 15.2 Ce que l'existant a imposé au moteur

| Besoin de l'existant | Réponse du moteur |
|---|---|
| Plusieurs noms pour une même clé de recherche | Une seule clé de corrélation |
| Contrôle « déjà en cours » puis démarrage, non atomiques | Unicité de la clé garantie en base, dans la transaction |
| Terminer une tâche « si en attente » en essayant une liste de signaux | Signal conditionnel ; un nœud accepte plusieurs signaux |
| Sous-processus « tâche en attente » | Simple attente de signal |
| Boucle d'interrogation pour vérifier la prochaine tâche | L'état atteint est retourné tout de suite |
| Code de la prochaine tâche imposé par l'appelant | Transitions nommées ; l'appelant ne désigne jamais un nœud |
| Contenu transporté par les signaux et complétions | Données versées dans les variables |
| Logon transmis | Acteur transmis à chaque appel |
| Type de sous-processus distinct | Retiré : un sous-processus est une définition ; filtre par définition |
| Deux démarrages (avec et sans assignation) | Un seul, avec option d'assignation |

### 15.3 Table de corrélation (côté application)

- **COR-1** L'application génère la clé de corrélation au démarrage et la conserve dans **sa propre table de lien**, commune aux deux moteurs : identifiant d'affaires, type de processus de tête, clé, moteur, statut et dates indicatifs.
- **COR-2** Seules les têtes y figurent ; les sous-processus héritent de la clé.
- **COR-3** La façade résout (identifiant d'affaires, type) en (moteur, clé), puis appelle le moteur.
- **COR-4** Source de vérité : le moteur, pas la table. Avant de refuser un démarrage, la façade confirme auprès du moteur.
- **COR-5** Une seule instance en cours par (identifiant d'affaires, type). Recherche possible parmi un ensemble de types.
- **COR-6** Pour le nouveau moteur, la ligne est écrite dans la même transaction que le démarrage et mise à jour par un écouteur de fin.
- **COR-7** Conserver le moteur sur la ligne, pour acheminer les instances en cours si le catalogue change.
- **COR-8** Pour RHPAM : prévoir l'ordre des opérations et une réconciliation ; reprendre les instances déjà en cours dans la table.

## 16. Limites connues et leçons apprises

- **LIM-1** **Le moteur ne mémorise pas les signaux.** Une instance qui arrive sur une attente de groupe pendant qu'un signal de groupe est envoyé peut le manquer. Le domaine doit sérialiser les deux (la requête qui précède l'attente verrouille la ligne de l'objet bloquant ; le déblocage modifie cette même ligne dans la transaction qui envoie le signal). L'escalade sert de filet, pas de correction.
- **LIM-2** Un signal diffusé ou de groupe avance plusieurs instances dans une seule transaction : un échec annule tout. Pour de gros volumes, l'application devra découper.
- **LIM-3** Le repositionnement n'a aucun garde-fou métier : à réserver au support.
- **LIM-4** Une décision dont la valeur de branche n'est pas du type exact du résultat (par exemple un entier pour un résultat décimal) est refusée à la validation : piège fréquent à documenter.
- **LIM-5** Un handler non enregistré dans le conteneur n'échoue qu'à l'exécution du nœud : d'où le test de composition recommandé.
- **LIM-6** Les noms de colonnes ont été révisés plusieurs fois en cours de projet : garder les noms regroupés en peu d'endroits (PER-8) a rendu chaque révision simple.
- **LIM-7** Leçon de conception : chaque paramètre, variable et transition déclaré une seule fois et typé a supprimé toute une catégorie d'erreurs de chaîne mal recopiée. À conserver.
- **LIM-8** Leçon de conception : retourner l'état atteint à chaque appel a supprimé les boucles d'interrogation héritées de RHPAM. À conserver.

## 17. Critères d'acceptation

Une nouvelle version est acceptable si :

1. Une définition de l'esquisse de référence (validation, avis paramétré, sous-processus d'identification, décision, tâche de vérification avec retour en arrière et fin « doublon », sous-processus de comptabilisation, attente de paiement, délai de grâce, fin « cotisée ») s'écrit lisiblement, de haut en bas, sans chaîne répétée entre définition et handlers.
2. Chaque point d'entrée de la section 8 est couvert par des tests automatisés qui tournent sur SQLite en mémoire, avec une horloge réglable pour les échéances.
3. Le même SQL est exécuté sur Oracle et sur SQLite ; les scripts de création des deux dialectes sont générés par le package.
4. Toutes les erreurs de validation de DEF-15 sont détectées et rapportées ensemble.
5. Un échec dans un handler ne laisse aucune trace en base quand l'application n'a pas validé sa transaction.
6. Deux démarrages concurrents avec la même clé ne passent pas tous les deux ; deux modifications concurrentes d'une même instance lèvent un conflit.
7. Compléter deux fois une tâche ou déclencher deux fois une échéance n'avance l'instance qu'une fois.
8. Les outils de suivi (vérification, migration, repositionnement, historique, diagrammes, pages HTML) fonctionnent sur une base contenant des instances orphelines.
9. L'enregistrement avec Autofac tient en une ligne, plus les deux adaptateurs ; l'enregistrement sans Autofac est documenté.
10. Le cœur ne dépend que de la BCL.
