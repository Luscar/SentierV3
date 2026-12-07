namespace Sentier;

/// <summary>
/// Règle d'assignation d'un nœud interactif : désigne le logon transmis au bassin dans
/// <see cref="DemandeTache.AssignerA"/>. Quand la règle ne désigne personne (variable vide, nœud jamais complété),
/// la tâche va à la file du rôle. Le bassin reste maître de l'assignation.
/// </summary>
public sealed class Assignation
{
    internal enum Sorte { Acteur, Createur, CompleteurDe, Variable }

    private Assignation(Sorte sorte, string? noeud = null, Variable<string>? variable = null)
    {
        Type = sorte;
        Noeud = noeud;
        LogonVariable = variable;
    }

    internal Sorte Type { get; }
    internal string? Noeud { get; }
    internal Variable<string>? LogonVariable { get; }

    /// <summary>L'acteur de l'appel qui crée la tâche (démarrage, complétion de la tâche précédente, signal, interruption, échéance).</summary>
    public static Assignation Acteur { get; } = new(Sorte.Acteur);

    /// <summary>L'acteur qui a démarré le processus (instance de tête, même dans un sous-processus).</summary>
    public static Assignation Createur { get; } = new(Sorte.Createur);

    /// <summary>
    /// Le dernier acteur qui a complété la tâche du nœud interactif <paramref name="noeud"/> de la même définition,
    /// dans le même processus. Exemple : retour en correction après un refus, la tâche va au correcteur.
    /// Lu dans l'historique : exige <see cref="OptionsSentier.HistoriqueActif"/>. Une sortie par échéance ou par
    /// repositionnement n'est pas une complétion.
    /// </summary>
    public static Assignation CompleteurDe(string noeud) => new(Sorte.CompleteurDe, noeud: Garde.Nom(noeud, "nœud"));

    /// <summary>Le logon porté par une variable de l'instance.</summary>
    public static Assignation Variable(Variable<string> logon) => new(Sorte.Variable, variable: logon ?? throw new ArgumentNullException(nameof(logon)));

    public override string ToString() => Type switch
    {
        Sorte.CompleteurDe => $"CompleteurDe({Noeud})",
        Sorte.Variable => $"Variable({LogonVariable})",
        _ => Type.ToString(),
    };
}
