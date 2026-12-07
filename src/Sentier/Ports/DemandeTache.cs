namespace Sentier;

/// <summary>Demande de création d'une tâche, transmise au bassin à l'arrivée sur un nœud interactif.</summary>
/// <param name="CodeTache">Code de tâche déclaré sur le nœud.</param>
/// <param name="CodeRole">Code de rôle déclaré sur le nœud : le rôle qui doit traiter la tâche.</param>
/// <param name="Acteur">Acteur de l'appel en cours (démarrage, complétion de la tâche précédente, signal, échéance).</param>
/// <param name="IdInstance">Instance qui porte la tâche (l'enfant dans un sous-processus).</param>
/// <param name="IdProcessus">Identifiant du processus : l'instance de tête, même pour une tâche d'un sous-processus. C'est le numéro retourné au démarrage.</param>
/// <param name="ActeurCreation">Acteur qui a démarré le processus (instance de tête, même dans un sous-processus).</param>
public sealed record DemandeTache(
    string CodeTache,
    string CodeRole,
    long IdInstance,
    long IdProcessus,
    long IdAffaire,
    string CleCorrelation,
    string CleDefinition,
    string Noeud,
    string Acteur,
    string ActeurCreation,
    bool AssignerAActeur);
