using System.Xml;
using System.Xml.Linq;

namespace Mgr.Core;

public sealed class L5xFormatException : Exception
{
    public L5xFormatException(string message) : base(message) { }
}

/// <summary>
/// Lecture sécurisée d'un L5X et inventaire des objets (J1a).
/// Limites actuelles : inventaire seulement, aucune analyse du contenu des routines ni de la sémantique.
/// La structure attendue est celle de docs/formats/L5X.md (hypothèses à valider sur de vrais exports).
/// </summary>
public static class L5xImporter
{
    /// <summary>Taille maximale acceptée (défense contre les fichiers hostiles).</summary>
    public const long MaxBytes = 256L * 1024 * 1024;

    private static readonly HashSet<string> KnownControllerChildren = new(StringComparer.Ordinal)
    {
        "DataTypes", "Modules", "AddOnInstructionDefinitions", "Tags", "Programs", "Tasks"
    };

    public static ImportResult Import(Stream input)
    {
        byte[] bytes = ReadLimited(input);
        string sha = Hashing.Sha256Hex(bytes);

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, // XXE et expansion d'entités interdites (EX-SEC-01)
            XmlResolver = null,
            MaxCharactersInDocument = 400_000_000,
            IgnoreComments = false
        };

        XDocument doc;
        using (var ms = new MemoryStream(bytes, writable: false))
        using (var reader = XmlReader.Create(ms, settings))
        {
            doc = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }

        XElement root = doc.Root ?? throw new L5xFormatException("Document XML sans élément racine.");
        if (root.Name.LocalName != "RSLogixProject")
            throw new L5xFormatException($"Racine inattendue '{root.Name.LocalName}' : RSLogixProject attendu.");

        XElement ctrl = root.Element("Controller")
            ?? throw new L5xFormatException("Élément Controller absent : export partiel non pris en charge en J1a.");

        var unknown = new List<string>();
        foreach (XElement e in root.Elements().Where(e => e.Name.LocalName != "Controller"))
            unknown.Add($"RSLogixProject/{e.Name.LocalName}");
        foreach (XElement e in ctrl.Elements().Where(e => !KnownControllerChildren.Contains(e.Name.LocalName)))
            unknown.Add($"Controller/{e.Name.LocalName}");

        var dataTypes = ctrl.Element("DataTypes")?.Elements("DataType")
            .Select(d => Attr(d, "Name") ?? "?").ToList() ?? new List<string>();

        var userTypes = ctrl.Element("DataTypes")?.Elements("DataType")
            .Select(d => new UdtInfo(
                Attr(d, "Name") ?? "?",
                d.Element("Members")?.Elements("Member")
                    .Select(m => new UdtMember(
                        Attr(m, "Name") ?? "?",
                        Attr(m, "DataType") ?? "UNKNOWN",
                        Attr(m, "Dimension"),
                        string.Equals(Attr(m, "Hidden"), "true", StringComparison.OrdinalIgnoreCase)))
                    .ToList() ?? new List<UdtMember>()))
            .ToList() ?? new List<UdtInfo>();

        var aois = new List<AoiInfo>();
        foreach (XElement a in ctrl.Element("AddOnInstructionDefinitions")?.Elements("AddOnInstructionDefinition") ?? Enumerable.Empty<XElement>())
        {
            string name = Attr(a, "Name") ?? "?";
            var parameters = a.Element("Parameters")?.Elements("Parameter")
                .Select(x => new AoiParameter(Attr(x, "Name") ?? "?", Attr(x, "DataType"), Attr(x, "Usage")))
                .ToList() ?? new List<AoiParameter>();
            aois.Add(new AoiInfo(name, Routines(a, name, unknown), parameters, ReadTags(a.Element("LocalTags"), "LocalTag")));
        }

        var programs = new List<ProgramInfo>();
        foreach (XElement p in ctrl.Element("Programs")?.Elements("Program") ?? Enumerable.Empty<XElement>())
        {
            string name = Attr(p, "Name") ?? "?";
            int tags = p.Element("Tags")?.Elements("Tag").Count() ?? 0;
            programs.Add(new ProgramInfo(name, tags, Routines(p, name, unknown), ReadTags(p.Element("Tags"), "Tag")));
        }

        var tasks = new List<TaskInfo>();
        foreach (XElement t in ctrl.Element("Tasks")?.Elements("Task") ?? Enumerable.Empty<XElement>())
        {
            var scheduled = t.Element("ScheduledPrograms")?.Elements("ScheduledProgram")
                .Select(s => Attr(s, "Name") ?? "?").ToList() ?? new List<string>();
            tasks.Add(new TaskInfo(Attr(t, "Name") ?? "?", Attr(t, "Type") ?? "UNKNOWN", Attr(t, "Priority"), scheduled));
        }

        int controllerTags = ctrl.Element("Tags")?.Elements("Tag").Count() ?? 0;
        int modules = ctrl.Element("Modules")?.Elements("Module").Count() ?? 0;
        if (modules > 0)
            unknown.Add($"Controller/Modules ({modules} module(s) non analysé(s) : E/S et réseau)");

        var safety = new List<string>();
        foreach (XElement e in root.Descendants())
        {
            bool byClass = string.Equals(Attr(e, "Class"), "Safety", StringComparison.OrdinalIgnoreCase);
            bool byName = e.Name.LocalName.Contains("Safety", StringComparison.OrdinalIgnoreCase);
            if (byClass || byName)
                safety.Add($"{e.Name.LocalName}:{Attr(e, "Name") ?? "-"}");
        }

        var inventory = new Inventory(
            Attr(ctrl, "Name"), Attr(ctrl, "ProcessorType"),
            Attr(root, "SoftwareRevision"), Attr(root, "SchemaRevision"),
            dataTypes, aois, programs, tasks, controllerTags, modules, unknown, safety,
            userTypes, ReadTags(ctrl.Element("Tags"), "Tag"));

        return new ImportResult(sha, bytes.LongLength, inventory);
    }

    private static List<RoutineInfo> Routines(XElement owner, string ownerName, List<string> unknown)
    {
        var result = new List<RoutineInfo>();
        foreach (XElement r in owner.Element("Routines")?.Elements("Routine") ?? Enumerable.Empty<XElement>())
        {
            string name = Attr(r, "Name") ?? "?";
            string lang = Attr(r, "Type") ?? "UNKNOWN";
            IReadOnlyList<StLine>? st = null;
            IReadOnlyList<Rung>? rungs = null;

            switch (lang)
            {
                case "ST":
                    XElement? stContent = r.Element("STContent");
                    if (stContent is null)
                        unknown.Add($"Routine:{ownerName}/{name} (ST: STContent absent)");
                    else
                        st = ReadStLines(stContent);
                    break;
                case "RLL":
                    XElement? rllContent = r.Element("RLLContent");
                    if (rllContent is null)
                        unknown.Add($"Routine:{ownerName}/{name} (RLL: RLLContent absent)");
                    else
                        rungs = ReadRungs(rllContent, ownerName, name, unknown);
                    break;
                default:
                    unknown.Add($"Routine:{ownerName}/{name} ({lang}: contenu non analysé)");
                    break;
            }

            result.Add(new RoutineInfo(ownerName, name, lang, st, rungs));
        }
        return result;
    }

    private static List<StLine> ReadStLines(XElement stContent)
    {
        var lines = new List<StLine>();
        int index = 0;
        foreach (XElement l in stContent.Elements("Line"))
        {
            int number = int.TryParse(Attr(l, "Number"), out int n) ? n : index;
            lines.Add(new StLine(number, l.Value, LineOf(l)));
            index++;
        }
        return lines;
    }

    private static List<Rung> ReadRungs(XElement rllContent, string ownerName, string routineName, List<string> unknown)
    {
        var rungs = new List<Rung>();
        int index = 0;
        foreach (XElement r in rllContent.Elements("Rung"))
        {
            int number = int.TryParse(Attr(r, "Number"), out int n) ? n : index;
            XElement? text = r.Element("Text");
            if (text is null)
                unknown.Add($"Rung:{ownerName}/{routineName}#{number} (Text absent)");
            rungs.Add(new Rung(number, Attr(r, "Type") ?? "UNKNOWN", text?.Value ?? "", r.Element("Comment")?.Value, LineOf(r)));
            index++;
        }
        return rungs;
    }

    private static List<TagInfo> ReadTags(XElement? container, string elementName) =>
        container?.Elements(elementName)
            .Select(t => new TagInfo(
                Attr(t, "Name") ?? "?",
                Attr(t, "TagType") ?? "Base",
                Attr(t, "DataType"),
                Attr(t, "Dimensions"),
                Attr(t, "AliasFor")))
            .ToList() ?? new List<TagInfo>();

    private static int LineOf(XElement e)
    {
        var info = (IXmlLineInfo)e;
        return info.HasLineInfo() ? info.LineNumber : 0;
    }

    private static string? Attr(XElement e, string name) => (string?)e.Attribute(name);

    private static byte[] ReadLimited(Stream input)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (ms.Length + n > MaxBytes)
                throw new L5xFormatException($"Fichier trop volumineux (limite {MaxBytes} octets).");
            ms.Write(buffer, 0, n);
        }
        return ms.ToArray();
    }
}
