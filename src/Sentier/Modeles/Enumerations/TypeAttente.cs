namespace Sentier.Modeles.Enumerations;

public sealed class TypeAttente : Enumeration<TypeAttente>
{
    public static readonly TypeAttente TACHE = new("TACHE", "Tâche");
    public static readonly TypeAttente SIGNAL = new("SIGNAL", "Signal");
    public static readonly TypeAttente TEMPS = new("TEMPS", "Temps");
    // TYP_ATTEN est un VARCHAR2(10) : le code reste « SOUS_PROC ».
    public static readonly TypeAttente SOUS_PROCESSUS = new("SOUS_PROC", "Sous-processus");

    private TypeAttente(string code, string libelle) : base(code, libelle) { }
}
