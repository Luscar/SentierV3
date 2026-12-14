namespace Sentier;

public interface IDecisionBuilder
{
    /// <summary>Branche prise quand le résultat égale <paramref name="valeur"/>.</summary>
    IDecisionBuilder Si(object valeur, string noeud);

    /// <summary>Branche par défaut, obligatoire.</summary>
    IDecisionBuilder Sinon(string noeud);

    /// <summary>Affecte une valeur statique au paramètre.</summary>
    IDecisionBuilder Parametre<T>(Parametre<T> parametre, T valeur);

    /// <summary>Affecte au paramètre la valeur lue d'une variable de l'instance au moment de l'appel.</summary>
    IDecisionBuilder Parametre<T>(Parametre<T> parametre, Variable<T> variable);
}
