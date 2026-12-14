using System.Text.Json;

namespace Sentier;

/// <summary>Variables d'une instance. Conservées en JSON avec l'instance.</summary>
public sealed class Variables
{
    private readonly Dictionary<string, JsonElement> valeurs;

    public Variables() => valeurs = new(StringComparer.Ordinal);

    private Variables(Dictionary<string, JsonElement> valeurs) => this.valeurs = valeurs;

    public bool Contient<T>(Variable<T> variable) => valeurs.ContainsKey(variable.Nom);

    /// <summary>Lit la variable ; absente, retourne la valeur par défaut du type.</summary>
    public T? Lire<T>(Variable<T> variable)
        => valeurs.TryGetValue(variable.Nom, out var element) ? element.Deserialize<T>() : default;

    public Variables Ecrire<T>(Variable<T> variable, T valeur)
    {
        valeurs[variable.Nom] = JsonSerializer.SerializeToElement(valeur);
        return this;
    }

    public void Retirer<T>(Variable<T> variable) => valeurs.Remove(variable.Nom);

    public IReadOnlyCollection<string> Noms => valeurs.Keys;

    internal void Appliquer(Donnees? donnees)
    {
        if (donnees is null) return;
        foreach (var (nom, valeur) in donnees.Valeurs) valeurs[nom] = valeur;
    }

    /// <summary>Verse des valeurs indexées par nom de variable ; chaque valeur est sérialisée selon son type réel.</summary>
    internal void Appliquer(IReadOnlyDictionary<string, object?>? valeurs)
    {
        if (valeurs is null) return;
        foreach (var (nom, valeur) in valeurs)
        {
            if (string.IsNullOrWhiteSpace(nom)) throw new ArgumentException("Le nom d'une variable est vide.", nameof(valeurs));
            this.valeurs[nom] = JsonSerializer.SerializeToElement(valeur, valeur?.GetType() ?? typeof(object));
        }
    }

    internal void Fusionner(Variables autres)
    {
        foreach (var (nom, valeur) in autres.valeurs) valeurs[nom] = valeur;
    }

    internal Variables Copier() => new(new Dictionary<string, JsonElement>(valeurs, StringComparer.Ordinal));

    /// <summary>Chaque variable et sa valeur en JSON, pour l'affichage.</summary>
    internal IEnumerable<(string Nom, string Json)> EnTexte() => valeurs.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => (v.Key, v.Value.GetRawText()));

    internal string VersJson() => JsonSerializer.Serialize(valeurs);

    internal static Variables DeJson(string? json)
        => string.IsNullOrWhiteSpace(json)
            ? new Variables()
            : new Variables(new Dictionary<string, JsonElement>(
                JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [], StringComparer.Ordinal));
}
