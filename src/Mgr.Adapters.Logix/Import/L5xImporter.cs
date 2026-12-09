using System.Xml;
using System.Xml.Linq;
using Mgr.Adapters.Logix.Source;
using Mgr.Core.Import;

namespace Mgr.Adapters.Logix.Import;

/// <summary>
/// Lecture d'un fichier L5X vers le modèle source (couche a).
/// Tout élément non reconnu est conservé dans <see cref="SourceProject.OtherElements"/> (R-08) ;
/// aucun élément n'est ignoré silencieusement.
/// </summary>
public static class L5xImporter
{
    public const string CategoryOpaque = "OPAQUE";
    public const string CategoryOutOfScope = "HORS_PERIMETRE";
    public const string CategoryUnknown = "INCONNU";

    // Éléments de Controller reconnus mais non analysés en J1a : conservés comme opaques.
    private static readonly Dictionary<string, string> OpaqueControllerChildren = new(StringComparer.Ordinal)
    {
        ["Modules"] = "configuration E/S et réseau non analysée en J1a (jalon J9)",
        ["RedundancyInfo"] = "redondance non analysée en J1a (jalon J10)",
        ["Security"] = "paramètres de sécurité d'accès non analysés en J1a",
        ["CST"] = "synchronisation horaire non analysée en J1a",
        ["WallClockTime"] = "horloge non analysée en J1a",
        ["Trends"] = "tendances non analysées en J1a",
        ["DataLogs"] = "journaux de données non analysés en J1a",
        ["TimeSynchronize"] = "synchronisation horaire non analysée en J1a",
        ["EthernetPorts"] = "ports Ethernet non analysés en J1a",
        ["ParameterConnections"] = "connexions de paramètres non analysées en J1a",
        ["AlarmDefinitions"] = "définitions d'alarmes non analysées en J1a",
    };

    public static SourceProject Load(byte[] content, string path, long maxBytes = SecureXml.DefaultMaxBytes)
    {
        var doc = SecureXml.Load(content, maxBytes);
        var root = doc.Root ?? throw new ImportException("document vide");
        if (root.Name.LocalName != "RSLogix5000Content")
            throw new ImportException($"racine inattendue « {root.Name.LocalName} » : RSLogix5000Content attendu");

        var others = new List<OtherElement>();
        var controller = root.Element("Controller")
            ?? throw new ImportException("élément Controller absent (export partiel non pris en charge en J1a)");

        foreach (var child in root.Elements().Where(e => e.Name.LocalName != "Controller"))
            others.Add(Other(path, child, CategoryUnknown, "élément racine non reconnu"));

        var dataTypes = new List<DataTypeDef>();
        var aois = new List<AoiDef>();
        var tags = new List<TagDef>();
        var programs = new List<ProgramDef>();
        var tasks = new List<TaskDef>();

        foreach (var child in controller.Elements())
        {
            var n = child.Name.LocalName;
            switch (n)
            {
                case "Description":
                    break;
                case "DataTypes":
                    foreach (var dt in child.Elements())
                    {
                        if (dt.Name.LocalName != "DataType") { others.Add(Other(path, dt, CategoryUnknown, "élément inattendu dans DataTypes")); continue; }
                        dataTypes.Add(ReadDataType(path, dt, others));
                    }
                    break;
                case "AddOnInstructionDefinitions":
                    foreach (var a in child.Elements())
                    {
                        if (a.Name.LocalName == "AddOnInstructionDefinition" && !IsProtected(a))
                            aois.Add(ReadAoi(path, a, others));
                        else if (a.Name.LocalName == "EncodedData" || IsProtected(a))
                            others.Add(Other(path, a, CategoryOpaque, "AOI protégée ou encodée : contenu inaccessible, jamais contourné (R-07)"));
                        else
                            others.Add(Other(path, a, CategoryUnknown, "élément inattendu dans AddOnInstructionDefinitions"));
                    }
                    break;
                case "Tags":
                    tags.AddRange(ReadTags(path, child, "Controller", others));
                    break;
                case "Programs":
                    foreach (var p in child.Elements())
                    {
                        if (p.Name.LocalName != "Program") { others.Add(Other(path, p, CategoryUnknown, "élément inattendu dans Programs")); continue; }
                        if (IsSafety(p)) { others.Add(Other(path, p, CategoryOutOfScope, "programme Safety : inventorié, jamais migré en V1 (R-07)")); continue; }
                        programs.Add(ReadProgram(path, p, others));
                    }
                    break;
                case "Tasks":
                    foreach (var t in child.Elements())
                    {
                        if (t.Name.LocalName != "Task") { others.Add(Other(path, t, CategoryUnknown, "élément inattendu dans Tasks")); continue; }
                        if (IsSafety(t)) { others.Add(Other(path, t, CategoryOutOfScope, "tâche Safety : inventoriée, jamais migrée en V1 (R-07)")); continue; }
                        tasks.Add(ReadTask(path, t, others));
                    }
                    break;
                case "SafetyInfo":
                    others.Add(Other(path, child, CategoryOutOfScope, "informations Safety : hors périmètre V1 (R-07)"));
                    break;
                default:
                    if (OpaqueControllerChildren.TryGetValue(n, out var reason))
                        others.Add(Other(path, child, CategoryOpaque, reason));
                    else
                        others.Add(Other(path, child, CategoryUnknown, "élément de Controller non reconnu"));
                    break;
            }
        }

        var info = new ControllerInfo(
            Attr(controller, "Name") ?? throw new ImportException("Controller sans attribut Name"),
            Attr(controller, "ProcessorType"),
            Attr(root, "SoftwareRevision"),
            Desc(controller),
            Attrs(controller),
            Origin(path, controller));

        return new SourceProject(
            Attr(root, "SchemaRevision"), Attr(root, "SoftwareRevision"), Attr(root, "TargetType"),
            info, dataTypes, aois, tags, programs, tasks, others);
    }

    private static DataTypeDef ReadDataType(string path, XElement dt, List<OtherElement> others)
    {
        var members = new List<MemberDef>();
        foreach (var child in dt.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Description": break;
                case "Members":
                    foreach (var m in child.Elements())
                    {
                        if (m.Name.LocalName != "Member") { others.Add(Other(path, m, CategoryUnknown, "élément inattendu dans Members")); continue; }
                        members.Add(new MemberDef(
                            Req(m, "Name"), Req(m, "DataType"), Attr(m, "Dimension") ?? "0",
                            Bool(m, "Hidden"), Attr(m, "Target"),
                            int.TryParse(Attr(m, "BitNumber"), out var b) ? b : null,
                            Desc(m), Attrs(m), Origin(path, m)));
                    }
                    break;
                default:
                    others.Add(Other(path, child, CategoryUnknown, $"élément non reconnu dans DataType {Attr(dt, "Name")}"));
                    break;
            }
        }
        return new DataTypeDef(Req(dt, "Name"), Attr(dt, "Class"), Desc(dt), members, Attrs(dt), Origin(path, dt));
    }

    private static AoiDef ReadAoi(string path, XElement a, List<OtherElement> others)
    {
        var name = Req(a, "Name");
        var parameters = new List<TagDef>();
        var locals = new List<TagDef>();
        var routines = new List<RoutineDef>();
        foreach (var child in a.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Description":
                case "RevisionNote":
                case "AdditionalHelpText":
                    break;
                case "Parameters":
                    foreach (var p in child.Elements())
                    {
                        if (p.Name.LocalName != "Parameter") { others.Add(Other(path, p, CategoryUnknown, "élément inattendu dans Parameters")); continue; }
                        parameters.Add(ReadTag(path, p, $"AOI:{name}"));
                    }
                    break;
                case "LocalTags":
                    foreach (var t in child.Elements())
                    {
                        if (t.Name.LocalName != "LocalTag") { others.Add(Other(path, t, CategoryUnknown, "élément inattendu dans LocalTags")); continue; }
                        locals.Add(ReadTag(path, t, $"AOI:{name}"));
                    }
                    break;
                case "Routines":
                    routines.AddRange(ReadRoutines(path, child, $"AOI:{name}", others));
                    break;
                default:
                    others.Add(Other(path, child, CategoryUnknown, $"élément non reconnu dans l'AOI {name}"));
                    break;
            }
        }
        return new AoiDef(name, Attr(a, "Revision"), Desc(a), parameters, locals, routines, Attrs(a), Origin(path, a));
    }

    private static ProgramDef ReadProgram(string path, XElement p, List<OtherElement> others)
    {
        var name = Req(p, "Name");
        var tags = new List<TagDef>();
        var routines = new List<RoutineDef>();
        foreach (var child in p.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Description": break;
                case "Tags": tags.AddRange(ReadTags(path, child, $"Program:{name}", others)); break;
                case "Routines": routines.AddRange(ReadRoutines(path, child, $"Program:{name}", others)); break;
                default: others.Add(Other(path, child, CategoryUnknown, $"élément non reconnu dans le programme {name}")); break;
            }
        }
        return new ProgramDef(name, Attr(p, "MainRoutineName"), Attr(p, "Class"), Desc(p), tags, routines, Attrs(p), Origin(path, p));
    }

    private static TaskDef ReadTask(string path, XElement t, List<OtherElement> others)
    {
        var scheduled = new List<string>();
        foreach (var child in t.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Description": break;
                case "EventInfo":
                    others.Add(Other(path, child, CategoryOpaque, "déclencheur d'événement non analysé en J1a"));
                    break;
                case "ScheduledPrograms":
                    foreach (var s in child.Elements())
                    {
                        if (s.Name.LocalName != "ScheduledProgram") { others.Add(Other(path, s, CategoryUnknown, "élément inattendu dans ScheduledPrograms")); continue; }
                        scheduled.Add(Req(s, "Name"));
                    }
                    break;
                default:
                    others.Add(Other(path, child, CategoryUnknown, $"élément non reconnu dans la tâche {Attr(t, "Name")}"));
                    break;
            }
        }
        return new TaskDef(Req(t, "Name"), Attr(t, "Type"), Attr(t, "Class"), scheduled, Attrs(t), Origin(path, t));
    }

    private static IEnumerable<TagDef> ReadTags(string path, XElement tagsElement, string scope, List<OtherElement> others)
    {
        foreach (var t in tagsElement.Elements())
        {
            if (t.Name.LocalName != "Tag") { others.Add(Other(path, t, CategoryUnknown, "élément inattendu dans Tags")); continue; }
            yield return ReadTag(path, t, scope);
        }
    }

    private static TagDef ReadTag(string path, XElement t, string scope) => new(
        Req(t, "Name"), scope,
        Attr(t, "TagType") ?? "Base",
        Attr(t, "DataType"),
        Attr(t, "Dimensions"),
        Attr(t, "AliasFor"),
        Attr(t, "Usage"),
        Bool(t, "Required"),
        Attr(t, "Visible") is null || Bool(t, "Visible"),
        Desc(t), Attrs(t), Origin(path, t));

    private static IEnumerable<RoutineDef> ReadRoutines(string path, XElement routinesElement, string container, List<OtherElement> others)
    {
        foreach (var r in routinesElement.Elements())
        {
            if (r.Name.LocalName != "Routine") { others.Add(Other(path, r, CategoryUnknown, "élément inattendu dans Routines")); continue; }
            var type = Attr(r, "Type") ?? "";
            List<StLine>? lines = null;
            if (type == "ST")
            {
                var st = r.Element("STContent");
                lines = st is null
                    ? new List<StLine>()
                    : st.Elements("Line").Select(l => new StLine(int.TryParse(Attr(l, "Number"), out var n) ? n : -1, l.Value)).ToList();
            }
            yield return new RoutineDef(Req(r, "Name"), type, container, Desc(r), lines, Attrs(r), Origin(path, r));
        }
    }

    private static bool IsProtected(XElement a) =>
        a.Element("EncodedData") is not null || a.Attribute("EncryptionConfig") is not null;

    private static bool IsSafety(XElement e) => string.Equals(Attr(e, "Class"), "Safety", StringComparison.OrdinalIgnoreCase);

    private static OtherElement Other(string path, XElement e, string category, string reason) =>
        new(e.Name.LocalName, Attr(e, "Name"), category, reason, Origin(path, e));

    private static string? Attr(XElement e, string name) => e.Attribute(name)?.Value;

    private static string Req(XElement e, string name) =>
        Attr(e, name) ?? throw new ImportException($"attribut obligatoire « {name} » absent sur <{e.Name.LocalName}> ligne {((IXmlLineInfo)e).LineNumber}");

    private static bool Bool(XElement e, string name) => string.Equals(Attr(e, name), "true", StringComparison.OrdinalIgnoreCase);

    private static string? Desc(XElement e) => e.Element("Description")?.Value.Trim();

    private static IReadOnlyDictionary<string, string> Attrs(XElement e) =>
        e.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);

    private static XmlOrigin Origin(string path, XElement e)
    {
        var li = (IXmlLineInfo)e;
        return new XmlOrigin(path, li.LineNumber, li.LinePosition);
    }
}
