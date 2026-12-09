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

        var aois = new List<AoiInfo>();
        foreach (XElement a in ctrl.Element("AddOnInstructionDefinitions")?.Elements("AddOnInstructionDefinition") ?? Enumerable.Empty<XElement>())
        {
            string name = Attr(a, "Name") ?? "?";
            aois.Add(new AoiInfo(name, Routines(a, name)));
        }

        var programs = new List<ProgramInfo>();
        foreach (XElement p in ctrl.Element("Programs")?.Elements("Program") ?? Enumerable.Empty<XElement>())
        {
            string name = Attr(p, "Name") ?? "?";
            int tags = p.Element("Tags")?.Elements("Tag").Count() ?? 0;
            programs.Add(new ProgramInfo(name, tags, Routines(p, name)));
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
            dataTypes, aois, programs, tasks, controllerTags, modules, unknown, safety);

        return new ImportResult(sha, bytes.LongLength, inventory);
    }

    private static List<RoutineInfo> Routines(XElement owner, string ownerName) =>
        owner.Element("Routines")?.Elements("Routine")
            .Select(r => new RoutineInfo(ownerName, Attr(r, "Name") ?? "?", Attr(r, "Type") ?? "UNKNOWN"))
            .ToList() ?? new List<RoutineInfo>();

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
