using System.Text;

namespace Mgr.Core.Tests;

internal static class TestData
{
    public static string RepoRoot
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d is not null && !File.Exists(Path.Combine(d.FullName, "Mgr.slnx"))) d = d.Parent;
            return d?.FullName ?? throw new InvalidOperationException("racine du dépôt introuvable");
        }
    }

    public static string CorpusSt => Path.Combine(RepoRoot, "corpus", "synthetique", "j1a-st", "Projet_ST_Fictif.L5X");

    /// <summary>Construit un L5X fictif minimal autour du contenu fourni pour l'élément Controller.</summary>
    public static byte[] L5x(string controllerInner, string extraRoot = "") => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<RSLogix5000Content SchemaRevision=\"1.0\" SoftwareRevision=\"33.00\" TargetType=\"Controller\">\n" +
        "<Controller Use=\"Target\" Name=\"Fictif\" ProcessorType=\"1756-L83E\">\n" +
        controllerInner + "\n</Controller>\n" + extraRoot + "</RSLogix5000Content>\n");

    /// <summary>Programme ST fictif « P » avec les tags et lignes fournis.</summary>
    public static byte[] StProgram(string tagsXml, params string[] lines)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Length; i++) sb.Append($"<Line Number=\"{i}\"><![CDATA[{lines[i]}]]></Line>\n");
        return L5x($"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tagsXml}</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>\n{sb}</STContent></Routine></Routines></Program></Programs>");
    }

    public static string Tag(string name, string type, string dims = "") =>
        $"<Tag Name=\"{name}\" TagType=\"Base\" DataType=\"{type}\"" + (dims == "" ? "" : $" Dimensions=\"{dims}\"") + "/>";
}
