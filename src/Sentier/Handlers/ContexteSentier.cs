namespace Sentier;

/// <summary>Contexte remis à chaque handler par le moteur.</summary>
public abstract class ContexteSentier
{
    public required long IdInstance { get; init; }
    public required long IdAffaire { get; init; }
    public required string CleCorrelation { get; init; }
    /// <summary>Clé de la définition exécutée (le type de processus).</summary>
    public required string CleDefinition { get; init; }
    public required string Noeud { get; init; }
    /// <summary>
    /// Numéro de l'exécution en cours dans l'instance (<see cref="IdInstance"/>), à partir de 1 pour le premier nœud.
    /// Chaque nœud entré prend le numéro suivant, y compris un nœud repris par une boucle ou un repositionnement,
    /// et la complétion d'une tâche aussi : la commande « après » n'a pas le numéro de la commande « avant ».
    /// Le couple (<see cref="IdInstance"/>, <see cref="NoExecution"/>) est unique : il sert de clé d'idempotence.
    /// </summary>
    public required long NoExecution { get; init; }
    public required string Acteur { get; init; }
    public Variables Variables { get; init; } = new();
    public Parametres Parametres { get; init; } = new();
}

public sealed class ContexteCommande : ContexteSentier;

public sealed class ContexteRequete : ContexteSentier;
