using Mgr.Adapters.Logix;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>Redondance déclarée dans la source (EX-HA-01 amorce) : lue sans valeur par défaut, activée ⇒ signalée, jamais migrée silencieusement.</summary>
[Trait("Exigence", "EX-HA-01")]
[Trait("Exigence", "R-08")]
public class RedondanceTests
{
    private static ImportOutcome Imp(string inner) =>
        new ImportService([new LogixL5xAdapter()]).Import(TestData.L5x(inner), "t.L5X");

    [Fact]
    public void Redondance_desactivee_lue_sans_avertissement()
    {
        var o = Imp("<RedundancyInfo Enabled=\"false\" KeepTestEditsOnSwitchOver=\"false\"/>");
        Assert.Equal(false, o.Ir.Redundancy!.Enabled);
        Assert.Equal(false, o.Ir.Redundancy.KeepTestEditsOnSwitchOver);
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code.StartsWith("IR-RED", StringComparison.Ordinal));
    }

    [Fact]
    public void Redondance_activee_signalee_non_modelisee()
    {
        var o = Imp("<RedundancyInfo Enabled=\"true\" KeepTestEditsOnSwitchOver=\"true\" IOMemoryPadPercentage=\"90\"/>");
        Assert.Equal(true, o.Ir.Redundancy!.Enabled);
        Assert.Equal("90", o.Ir.Redundancy.Attributes["IOMemoryPadPercentage"]);
        var d = Assert.Single(o.Ir.Diagnostics, x => x.Code == "IR-RED-01");
        Assert.Equal("AVERTISSEMENT", d.Severity);
        Assert.Contains("pas modélisés", d.Message);
    }

    [Fact]
    public void Absence_de_declaration_n_est_pas_non_redondant()
    {
        var o = Imp("");
        Assert.Null(o.Ir.Redundancy);
    }

    [Fact]
    public void Attribut_illisible_ou_absent_reste_inconnu()
    {
        var bad = Imp("<RedundancyInfo Enabled=\"peut-etre\"/>");
        Assert.Null(bad.Ir.Redundancy!.Enabled);
        Assert.Contains(bad.Ir.Diagnostics, d => d.Code == "IR-RED-02");
        Assert.Contains(bad.Ir.Diagnostics, d => d.Code == "IR-RED-03");

        var missing = Imp("<RedundancyInfo KeepTestEditsOnSwitchOver=\"false\"/>");
        Assert.Null(missing.Ir.Redundancy!.Enabled);
        Assert.Contains(missing.Ir.Diagnostics, d => d.Code == "IR-RED-03");
    }
}
