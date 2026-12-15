namespace Sentier;

public interface IInteractifBuilder
{
    /// <summary>Commande exécutée dans la transaction qui crée la tâche.</summary>
    IInteractifBuilder Avant<TCommande>(Action<IParametresBuilder>? parametres = null) where TCommande : ICommande;

    /// <summary>Commande exécutée dans la transaction qui complète la tâche.</summary>
    IInteractifBuilder Apres<TCommande>(Action<IParametresBuilder>? parametres = null) where TCommande : ICommande;

    /// <summary>
    /// Transition nommée, choisie par l'appelant à la complétion. Dès qu'une transition est déclarée, la complétion
    /// doit en nommer une : le nœud n'a plus de suivant implicite.
    /// </summary>
    IInteractifBuilder Transition(string transition, string noeud);

    /// <summary>Escalade : si la tâche n'est pas complétée après ce délai, elle est annulée et l'instance va à <paramref name="noeud"/>.</summary>
    IInteractifBuilder Echeance(TimeSpan duree, string noeud);

    /// <summary>Escalade à la date portée par une variable, qui doit avoir été écrite avant l'arrivée sur le nœud.</summary>
    IInteractifBuilder Echeance(Variable<DateTime> date, string noeud);

    /// <summary>
    /// Règle d'assignation de la tâche : le logon désigné est transmis au bassin. Sans règle, ou quand la règle ne
    /// désigne personne, la tâche va à la file du rôle. Exemple : <c>Assigner(Assignation.CompleteurDe("correction"))</c>.
    /// </summary>
    IInteractifBuilder Assigner(Assignation assignation);

    /// <summary>
    /// Déclare la tâche comme tâche de révision : <see cref="DemandeTache.Revision"/> vaut vrai pour chaque tâche créée
    /// sur ce nœud, et <see cref="DemandeTache.LogonTachePrecedente"/> porte le logon de celui qui a complété la tâche
    /// précédente. Sans cet appel, il vaut faux. Lu dans l'historique : exige <see cref="OptionsSentier.HistoriqueActif"/>.
    /// </summary>
    IInteractifBuilder Revision();
}
