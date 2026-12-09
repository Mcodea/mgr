using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Mgr.Core;

namespace Mgr.Core.Tests;

public class HashingTests
{
    [Fact]
    public void Sha256_vecteur_connu_abc()
    {
        // Vecteur standard FIPS 180-2 pour "abc".
        string hex = Hashing.Sha256Hex(Encoding.ASCII.GetBytes("abc"));
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hex);
    }
}

public class L5xImporterTests
{
    private static string SamplePath => Path.Combine(AppContext.BaseDirectory, "corpus", "demo_st.L5X");

    private static ImportResult ImportString(string xml) =>
        L5xImporter.Import(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    [Fact]
    public void Echantillon_inventaire_complet()
    {
        using var fs = File.OpenRead(SamplePath);
        ImportResult r = L5xImporter.Import(fs);
        Inventory inv = r.Inventory;

        Assert.Equal("DemoST", inv.ControllerName);
        Assert.Equal("1756-L83E", inv.ProcessorType);
        Assert.Equal("33.00", inv.SoftwareRevision);
        Assert.Equal(new[] { "MotorData" }, inv.DataTypes);

        AoiInfo aoi = Assert.Single(inv.AddOnInstructions);
        Assert.Equal("ScaleValue", aoi.Name);
        Assert.Equal("ST", Assert.Single(aoi.Routines).Language);

        ProgramInfo prog = Assert.Single(inv.Programs);
        Assert.Equal("MainProgram", prog.Name);
        Assert.Equal(1, prog.TagCount);
        Assert.Equal(new[] { "ST", "RLL" }, prog.Routines.Select(x => x.Language).ToArray());

        TaskInfo task = Assert.Single(inv.Tasks);
        Assert.Equal("CONTINUOUS", task.Type);
        Assert.Equal(new[] { "MainProgram" }, task.ScheduledPrograms);

        Assert.Equal(2, inv.ControllerTagCount);
        Assert.Empty(inv.SafetyObjects);
    }

    [Fact]
    public void Element_non_interprete_reste_inconnu()
    {
        using var fs = File.OpenRead(SamplePath);
        Inventory inv = L5xImporter.Import(fs).Inventory;
        Assert.Contains("Controller/Trends", inv.UnknownElements);
    }

    [Fact]
    public void Empreinte_egale_au_calcul_independant()
    {
        byte[] bytes = File.ReadAllBytes(SamplePath);
        string expected = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        using var fs = File.OpenRead(SamplePath);
        ImportResult r = L5xImporter.Import(fs);
        Assert.Equal(expected, r.Sha256);
        Assert.Equal(bytes.LongLength, r.SizeBytes);
    }

    [Fact]
    public void Lignes_st_conservees_exactement_avec_numero_et_ligne_xml()
    {
        using var fs = File.OpenRead(SamplePath);
        Inventory inv = L5xImporter.Import(fs).Inventory;
        RoutineInfo main = inv.Programs[0].Routines.Single(r => r.Name == "MainRoutine");

        Assert.NotNull(main.StLines);
        Assert.Null(main.Rungs);
        IReadOnlyList<StLine> lines = main.StLines!;
        Assert.Equal(4, lines.Count);
        Assert.Equal(new[] { 0, 1, 2, 3 }, lines.Select(l => l.Number).ToArray());
        Assert.Equal("IF StartCmd THEN", lines[0].Text);
        Assert.Equal("    Counter := Counter + 1;", lines[1].Text); // indentation préservée
        Assert.Equal("END_IF;", lines[3].Text);
        Assert.All(lines, l => Assert.True(l.XmlLine > 0));
        Assert.True(lines[0].XmlLine < lines[3].XmlLine);
    }

    [Fact]
    public void Echelon_rll_extrait_sans_interpretation()
    {
        using var fs = File.OpenRead(SamplePath);
        Inventory inv = L5xImporter.Import(fs).Inventory;
        RoutineInfo ladder = inv.Programs[0].Routines.Single(r => r.Name == "LadderRoutine");

        Assert.NotNull(ladder.Rungs);
        Assert.Null(ladder.StLines);
        Rung rung = Assert.Single(ladder.Rungs!);
        Assert.Equal(0, rung.Number);
        Assert.Equal("N", rung.Type);
        Assert.Equal("XIC(StartCmd)OTE(Motor1.Running);", rung.Text);
        Assert.Null(rung.Comment);
        Assert.True(rung.XmlLine > 0);
    }

    [Fact]
    public void Code_st_de_l_aoi_extrait()
    {
        using var fs = File.OpenRead(SamplePath);
        Inventory inv = L5xImporter.Import(fs).Inventory;
        RoutineInfo logic = Assert.Single(inv.AddOnInstructions[0].Routines);

        StLine line = Assert.Single(logic.StLines!);
        Assert.Equal("OutValue := InValue * 2.0;", line.Text);
    }

    [Fact]
    public void Routines_fbd_et_sfc_signalees_non_analysees()
    {
        const string xml =
            "<RSLogixProject><Controller Name=\"C\"><Programs><Program Name=\"P\"><Routines>" +
            "<Routine Name=\"F\" Type=\"FBD\"><FBDContent/></Routine>" +
            "<Routine Name=\"S\" Type=\"SFC\"><SFCContent/></Routine>" +
            "</Routines></Program></Programs></Controller></RSLogixProject>";
        Inventory inv = ImportString(xml).Inventory;

        RoutineInfo fbd = inv.Programs[0].Routines.Single(r => r.Name == "F");
        Assert.Null(fbd.StLines);
        Assert.Null(fbd.Rungs);
        Assert.Contains(inv.UnknownElements, s => s.StartsWith("Routine:P/F (FBD", StringComparison.Ordinal));
        Assert.Contains(inv.UnknownElements, s => s.StartsWith("Routine:P/S (SFC", StringComparison.Ordinal));
    }

    [Fact]
    public void Doctype_refuse_pour_bloquer_xxe()
    {
        const string xxe = "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]>" +
                           "<RSLogixProject><Controller Name=\"&e;\"/></RSLogixProject>";
        Assert.Throws<XmlException>(() => ImportString(xxe));
    }

    [Fact]
    public void Racine_inattendue_refusee()
    {
        Assert.Throws<L5xFormatException>(() => ImportString("<Autre/>"));
    }

    [Fact]
    public void Controller_absent_refuse()
    {
        Assert.Throws<L5xFormatException>(() => ImportString("<RSLogixProject/>"));
    }

    [Fact]
    public void Objet_safety_detecte_et_signale()
    {
        const string xml =
            "<RSLogixProject SoftwareRevision=\"33.00\"><Controller Name=\"C\">" +
            "<Programs><Program Name=\"SafeProg\" Class=\"Safety\"><Routines/></Program></Programs>" +
            "</Controller></RSLogixProject>";
        Inventory inv = ImportString(xml).Inventory;
        Assert.Contains("Program:SafeProg", inv.SafetyObjects);
    }

    [Fact]
    public void Modules_signales_comme_non_analyses()
    {
        const string xml =
            "<RSLogixProject><Controller Name=\"C\"><Modules><Module Name=\"Local\"/></Modules></Controller></RSLogixProject>";
        Inventory inv = ImportString(xml).Inventory;
        Assert.Equal(1, inv.ModuleCount);
        Assert.Contains(inv.UnknownElements, s => s.StartsWith("Controller/Modules", StringComparison.Ordinal));
    }
}
