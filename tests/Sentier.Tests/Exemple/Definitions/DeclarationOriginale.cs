namespace Sentier.Tests;

/// <summary>Définition d'essai, calquée sur l'esquisse du document de besoins.</summary>
public sealed class DeclarationOriginale : IDefinitionProcessus
{
    public static readonly Variable<string> LANGUE = Variable.Texte("langue");
    public static readonly Variable<decimal> MONTANT = Variable.Decimal("montant");
    public static readonly Variable<bool> VERIFIEE = Variable.Booleen("verifiee");
    public static readonly Variable<string> REFERENCE = Variable.Texte("reference");

    public string Cle => "DeclOrign";

    public void Definir(IProcessusBuilder p) => p
        .Systeme<ValiderDeclaration>("valider")
        .Systeme<EnvoyerAvis>("notifier", a => a
            .Parametre(EnvoyerAvis.MODELE, "AVIS_RECEPTION")
            .Parametre(EnvoyerAvis.LANGUE, LANGUE))
        .SousProcessus("identification", Identification.CLE_DEFINITION)
        .Decision<DoitEtreVerifiee>("a-verifier", d => d
            .Si(true, "verification")
            .Sinon("comptabilisation"))
        .Interactif("verification", "VERIF", "VERIFICATEUR", t => t
            .Avant<PreparerVerification>()
            .Apres<ConsignerVerification>()
            .Transition("acceptee", "comptabilisation")
            .Transition("refusee", "valider")
            .Transition("doublon", "fin-doublon"))
        .SousProcessus("comptabilisation", Comptabilisation.CLE_DEFINITION)
        .AttenteSignal("attente-paiement", "paiement-recu", s => s
            .Signal("paiement-refuse", "fin-annulee"))
        .AttenteTemps("delai-grace", TimeSpan.FromDays(2))
        .Fin("cotisee")

        .Fin("fin-doublon", "doublon")
        .Fin("fin-annulee", "annulee");
}
