namespace Sentier.Modeles.Enumerations;

public sealed class StatutInstance : Enumeration<StatutInstance>
{
    public static readonly StatutInstance EN_COURS = new("EN_COURS", "En cours");
    public static readonly StatutInstance TERMINEE = new("TERMINEE", "Terminée");
    public static readonly StatutInstance ANNULEE = new("ANNULEE", "Annulée");

    private StatutInstance(string code, string libelle) : base(code, libelle) { }
}
