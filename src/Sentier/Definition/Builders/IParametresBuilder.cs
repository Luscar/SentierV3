namespace Sentier;

public interface IParametresBuilder
{
    /// <summary>Affecte une valeur statique au paramètre.</summary>
    IParametresBuilder Parametre<T>(Parametre<T> parametre, T valeur);

    /// <summary>Affecte au paramètre la valeur lue d'une variable de l'instance au moment de l'appel.</summary>
    IParametresBuilder Parametre<T>(Parametre<T> parametre, Variable<T> variable);
}
