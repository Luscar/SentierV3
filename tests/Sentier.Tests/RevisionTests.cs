namespace Sentier.Tests;

public class RevisionTests
{
    [Fact]
    public async Task L_indicateur_de_revision_est_transmis_au_bassin()
    {
        using var banc = new Banc(new Revue());
        var moteur = banc.Moteur;

        // Nœud sans déclaration : pas une tâche de révision.
        var etat = await moteur.DemarrerAsync(new DemandeDemarrage("Revue", 1, "r", "alice"));
        Assert.Equal("saisie", etat.NoeudCourant);
        Assert.False(banc.Bassin.Creees[^1].Revision);

        // Nœud déclaré avec Revision() : l'indicateur est vrai.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.Equal("revision", etat.NoeudCourant);
        Assert.True(banc.Bassin.Creees[^1].Revision);

        // Retour en saisie puis nouvelle révision : chaque tâche suit la déclaration de son nœud.
        etat = await moteur.CompleterTacheAsync(etat.RefTache!.Value, "carol", "refuser");
        Assert.False(banc.Bassin.Creees[^1].Revision);
        await moteur.CompleterTacheAsync(etat.RefTache!.Value, "bob");
        Assert.True(banc.Bassin.Creees[^1].Revision);
    }

    private sealed class Revue : IDefinitionProcessus
    {
        public string Cle => "Revue";

        public void Definir(IProcessusBuilder p) => p
            .Interactif("saisie", "SAIS", "AGENT")
            .Interactif("revision", "REVI", "REVISEUR", t => t.Revision().Sur("refuser", "saisie"))
            .Fin("revisee");
    }
}
