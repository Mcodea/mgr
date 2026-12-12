using System.Text;
using Mgr.Core.Hashing;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-03")]
public class HashingTests
{
    [Fact]
    public void Sha256_vecteur_de_reference_FIPS_180_abc()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Sha256File.Of(Encoding.ASCII.GetBytes("abc")));
    }

    [Fact]
    public void Sha256_fichier_egal_au_calcul_sur_octets()
    {
        var bytes = File.ReadAllBytes(TestData.CorpusSt);
        Assert.Equal(Sha256File.Of(bytes), Sha256File.Of(TestData.CorpusSt));
    }
}
