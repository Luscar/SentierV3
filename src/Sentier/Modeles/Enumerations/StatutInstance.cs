namespace Sentier.Modeles.Enumerations;

public sealed class StatutInstance : Enumeration<StatutInstance>
{
    public static readonly StatutInstance EnCours = new("EN_COURS", "En cours");
    public static readonly StatutInstance Terminee = new("TERMINEE", "Terminée");
    public static readonly StatutInstance Annulee = new("ANNULEE", "Annulée");

    private StatutInstance(string code, string libelle) : base(code, libelle) { }
}
