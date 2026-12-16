using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-HA-01")]
[Trait("Exigence", "EX-HA-02")]
public class ProfilRedondanceTests
{
    private static IrRedundancy R(bool? e) => new(e, null, new Dictionary<string, string>());

    [Fact]
    public void Architecture_source_jamais_supposee()
    {
        Assert.Equal(Architecture.Indeterminee, RedundancyMigrationPaths.SourceArchitecture(null));
        Assert.Equal(Architecture.Indeterminee, RedundancyMigrationPaths.SourceArchitecture(R(null)));
        Assert.Equal(Architecture.Redondante, RedundancyMigrationPaths.SourceArchitecture(R(true)));
        Assert.Equal(Architecture.Standard, RedundancyMigrationPaths.SourceArchitecture(R(false)));
    }

    [Theory]
    [InlineData(Architecture.Standard, Architecture.Standard)]
    [InlineData(Architecture.Redondante, Architecture.Redondante)]
    [InlineData(Architecture.Standard, Architecture.Redondante)]
    public void Chemins_autorises(Architecture s, Architecture t)
    {
        Assert.Equal(PathVerdict.Autorise, RedundancyMigrationPaths.Evaluate(s, t, false).Verdict);
        Assert.Equal(PathVerdict.Autorise, RedundancyMigrationPaths.Evaluate(s, t, true).Verdict);
    }

    [Fact]
    public void Redondant_vers_standard_bloque_sauf_derogation()
    {
        Assert.Equal(PathVerdict.BloqueSansDerogation, RedundancyMigrationPaths.Evaluate(Architecture.Redondante, Architecture.Standard, false).Verdict);
        Assert.Equal(PathVerdict.AutoriseParDerogation, RedundancyMigrationPaths.Evaluate(Architecture.Redondante, Architecture.Standard, true).Verdict);
    }

    [Theory]
    [InlineData(Architecture.Indeterminee, Architecture.Standard)]
    [InlineData(Architecture.Standard, Architecture.Indeterminee)]
    [InlineData(Architecture.Indeterminee, Architecture.Indeterminee)]
    public void Architecture_indeterminee_donne_indetermine_meme_avec_derogation(Architecture s, Architecture t) =>
        Assert.Equal(PathVerdict.Indetermine, RedundancyMigrationPaths.Evaluate(s, t, true).Verdict);
}
