namespace Sentier.Tests;

public sealed class EnvoyerAvis(Journal journal) : ICommande
{
    public static readonly Parametre<string> MODELE = Parametre.Texte("modele");
    public static readonly Parametre<string> LANGUE = Parametre.Texte("langue");

    public Task ExecuterAsync(ContexteCommande c, CancellationToken ct)
    {
        journal.Lignes.Add($"avis:{c.Parametres.Lire(MODELE)}:{c.Parametres.Lire(LANGUE)}");
        return Task.CompletedTask;
    }
}
