using Mgr.Adapters.Logix;
using Mgr.Core.Import;

namespace Mgr.Core.Tests;

/// <summary>
/// Régressions issues d'un import de fichiers L5X RÉELS (bibliothèque publique sous licence MIT, non copiée dans ce dépôt).
/// Les cas ci-dessous sont des REPRODUCTIONS MINIMALES FICTIVES de constructions observées dans ces exports ; aucun contenu réel n'est reproduit.
/// </summary>
[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-01")]
public class RealWorldRegressionTests
{
    private static ImportOutcome Imp(byte[] b) => new ImportService([new LogixL5xAdapter()]).Import(b, "t.L5X");

    private const string Udt =
        "<DataTypes><DataType Name=\"U_Obj\" Family=\"NoFamily\" Class=\"User\"><Members>" +
        "<Member Name=\"Data\" DataType=\"SINT\" Dimension=\"8\" Radix=\"Decimal\" Hidden=\"false\" ExternalAccess=\"Read/Write\"/>" +
        "<Member Name=\"Un\" DataType=\"SINT\" Dimension=\"0\" Radix=\"Decimal\" Hidden=\"false\" ExternalAccess=\"Read/Write\"/>" +
        "</Members></DataType></DataTypes>";

    private static byte[] WithUdt(string line)
    {
        var lines = $"<Line Number=\"0\"><![CDATA[{line}]]></Line>";
        return TestData.L5x(Udt +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("o", "U_Obj") + TestData.Tag("b", "SINT") +
            "</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>" + lines + "</STContent></Routine></Routines></Program></Programs>");
    }

    [Fact]
    public void Membre_d_UDT_avec_Dimension_est_un_tableau_et_s_indexe_sans_erreur()
    {
        var o = Imp(WithUdt("b := o.Data[3];"));
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        Assert.Equal("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Membre_d_UDT_tableau_reste_controle_nombre_d_indices_et_membre_scalaire_non_indexable()
    {
        Assert.Contains(Imp(WithUdt("b := o.Data[1,2];")).Ir.Diagnostics, d => d.Code == "IR-TYP-06");
        Assert.Contains(Imp(WithUdt("b := o.Un[1];")).Ir.Diagnostics, d => d.Code == "IR-TYP-06");
        // Le membre tableau utilisé sans indice dans une affectation scalaire n'est pas accepté silencieusement.
        Assert.Contains(Imp(WithUdt("b := o.Data;")).Ir.Diagnostics, d => d.Code == "IR-TYP-09" && d.Severity == "ERREUR");
    }

    private static byte[] WithAoi(string line, string aliasTarget = "Inp.1")
    {
        const string aoi =
            "<AddOnInstructionDefinitions><AddOnInstructionDefinition Name=\"A1\" Revision=\"1.0\"><Parameters>" +
            "<Parameter Name=\"Inp\" TagType=\"Base\" DataType=\"DINT\" Usage=\"Input\" Required=\"false\" Visible=\"true\"/>" +
            "<Parameter Name=\"Inp_Bit\" TagType=\"Alias\" Usage=\"Input\" AliasFor=\"@T@\" Required=\"false\" Visible=\"false\"/>" +
            "</Parameters><LocalTags/><Routines><Routine Name=\"Logic\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[]]></Line></STContent></Routine></Routines>" +
            "</AddOnInstructionDefinition></AddOnInstructionDefinitions>";
        return TestData.L5x(aoi.Replace("@T@", aliasTarget) +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("i", "A1") + TestData.Tag("f", "BOOL") +
            "</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[" + line + "]]></Line></STContent></Routine></Routines></Program></Programs>");
    }

    [Fact]
    public void Parametre_AOI_alias_sans_DataType_prend_le_type_de_sa_cible()
    {
        var o = Imp(WithAoi("f := i.Inp_Bit;"));
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        // Le type dérivé est vraiment BOOL : lu dans un contexte numérique il ne passe pas inaperçu.
        Assert.Contains(o.Ir.Programs[0].Routines[0].Body!.OfType<Mgr.Core.Ir.IrAssign>(), a => a.Value.Type.Name == "BOOL");
    }

    [Fact]
    public void Parametre_AOI_alias_vers_cible_inexistante_reste_signale()
    {
        var o = Imp(WithAoi("f := i.Inp_Bit;", "Absent.1"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        Assert.NotEqual("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Membre_vraiment_absent_d_une_AOI_reste_une_erreur()
    {
        Assert.Contains(Imp(WithAoi("f := i.Inexistant;")).Ir.Diagnostics, d => d.Code == "IR-TYP-01");
    }
}
