namespace Sentier.Tests;

/// <summary>Sous-processus avec un point d'attente.</summary>
public sealed class Comptabilisation : IDefinitionProcessus
{
    public const string CLE_DEFINITION = "Compta";
    public string Cle => CLE_DEFINITION;

    public void Definir(IProcessusBuilder p) => p
        .Interactif("comptabiliser", "COMPTA", "COMPTABLE")
        .Fin("comptabilisee");
}
