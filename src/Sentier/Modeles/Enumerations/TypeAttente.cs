namespace Sentier.Modeles.Enumerations;

public sealed class TypeAttente : Enumeration<TypeAttente>
{
    public static readonly TypeAttente Tache = new("TACHE", "Tâche");
    public static readonly TypeAttente Signal = new("SIGNAL", "Signal");
    public static readonly TypeAttente Temps = new("TEMPS", "Temps");
    // TYP_ATTEN est un VARCHAR2(10) : le code reste « SOUS_PROC ».
    public static readonly TypeAttente SousProcessus = new("SOUS_PROC", "Sous-processus");

    private TypeAttente(string code, string libelle) : base(code, libelle) { }
}
