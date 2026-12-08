using System.Text.RegularExpressions;
using Sentier.Persistance;
namespace Sentier.Tests;

public class SchemaTests
{
    /// <summary>docs/sql/oracle/creation.sql reprend, dans l'ordre, les scripts générés par le package.</summary>
    [Fact]
    public void Script_Oracle_de_la_documentation_conforme_au_package()
    {
        var options = new OptionsSentier { Prefixe = "AT", Suffixe = "TAXE" };
        var attendus = SchemaSentier.Creation(DialecteSentier.Oracle, options).Select(Normaliser);

        var fichier = File.ReadAllText(Path.Combine(Racine(), "docs", "sql", "oracle", "creation.sql"));
        var sansCommentaires = Regex.Replace(fichier, "--[^\n]*", "");
        var instructions = sansCommentaires.Split(';').Select(Normaliser).Where(i => i.Length > 0);

        Assert.Equal(attendus, instructions);
    }

    private static string Normaliser(string sql) => Regex.Replace(sql, @"\s+", " ").Replace("( ", "(").Replace(" )", ")").Trim();

    private static string Racine()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "Sentier.slnx"))) dossier = dossier.Parent;
        return dossier?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable.");
    }
}
