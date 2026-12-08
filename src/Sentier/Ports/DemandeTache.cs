namespace Sentier;

/// <summary>Demande de création d'une tâche, transmise au bassin à l'arrivée sur un nœud interactif.</summary>
/// <param name="CodeTache">Code de tâche déclaré sur le nœud.</param>
/// <param name="CodeRole">Code de rôle déclaré sur le nœud : le rôle qui doit traiter la tâche.</param>
/// <param name="Acteur">Acteur de l'appel en cours (démarrage, complétion de la tâche précédente, signal, échéance).</param>
/// <param name="IdInstance">Instance qui porte la tâche (l'enfant dans un sous-processus).</param>
/// <param name="IdProcessus">Identifiant du processus : l'instance de tête, même pour une tâche d'un sous-processus. C'est le numéro retourné au démarrage.</param>
/// <param name="ActeurCreation">Acteur qui a démarré le processus (instance de tête, même dans un sous-processus).</param>
/// <param name="AssignerA">
/// Logon à qui assigner la tâche ; nul, la tâche va à la file du rôle. Vient de l'option de l'appel (démarrage ou
/// interruption avec assignation : l'acteur de l'appel), sinon de la règle d'assignation du nœud. Le bassin reste maître de l'assignation.
/// </param>
/// <param name="Revision">
/// Vrai si le nœud est déclaré comme tâche de révision (<see cref="IInteractifBuilder.Revision"/>). Indicatif : le bassin
/// en fait ce qu'il veut (file, affichage, droits).
/// </param>
/// <param name="LogonTachePrecedente">
/// Pour une tâche de révision seulement : le logon du dernier acteur qui a complété une tâche dans le processus
/// (sous-processus compris), c'est-à-dire celui dont le travail est révisé. Nul pour une tâche qui n'est pas de
/// révision, ou si aucune tâche n'a encore été complétée. Une sortie par échéance ou par repositionnement n'est pas
/// une complétion. Lu dans l'historique.
/// </param>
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
    string? AssignerA,
    bool Revision,
    string? LogonTachePrecedente);
