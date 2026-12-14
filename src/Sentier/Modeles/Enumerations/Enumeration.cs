using System.Reflection;

namespace Sentier.Modeles.Enumerations;

/// <summary>
/// Énumération à valeurs nommées : chaque valeur porte son code en base et son libellé, déclarés une seule fois.
/// Les valeurs sont des instances uniques, d'où l'égalité par référence.
/// </summary>
public abstract class Enumeration<T> : IEquatable<T>
    where T : Enumeration<T>
{
    // GetValue déclenche l'initialisation statique de T : les champs sont remplis quand on les lit.
    private static readonly Lazy<IReadOnlyDictionary<string, T>> PAR_CODE = new(() =>
        typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(f => f.FieldType == typeof(T))
            .Select(f => (T)f.GetValue(null)!)
            .ToDictionary(e => e.Code));

    /// <summary>Code stocké en base.</summary>
    public string Code { get; }

    /// <summary>Libellé affiché à l'utilisateur.</summary>
    public string Libelle { get; }

    protected Enumeration(string code, string libelle)
    {
        Code = code;
        Libelle = libelle;
    }

    public static IEnumerable<T> Tous => PAR_CODE.Value.Values;

    public static T De(string code) =>
        PAR_CODE.Value.TryGetValue(code, out var valeur)
            ? valeur
            : throw new SentierException($"Le code « {code} » est inconnu pour {typeof(T).Name}.");

    public static T? DeNullable(string? code) => code is null ? null : De(code);

    public override string ToString() => Code;
    public bool Equals(T? other) => ReferenceEquals(this, other);
    public override bool Equals(object? obj) => ReferenceEquals(this, obj);
    public override int GetHashCode() => Code.GetHashCode(StringComparison.Ordinal);
}
