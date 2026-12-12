using System.Xml;
using System.Xml.Linq;
using Mgr.Adapters.Logix.Source;
using Mgr.Core.Import;

namespace Mgr.Adapters.Logix.Import;

/// <summary>
/// Lecture d'un fichier L5X vers le modèle source (couche a).
/// Exhaustivité par construction (R-08) : chaque élément XML est soit lu et marqué « traité », soit conservé
/// dans <see cref="SourceProject.OtherElements"/>. Un filet final parcourt tout le document et inventorie
/// comme INCONNU tout élément qu'aucune règle n'a traité : aucun élément ne peut être ignoré silencieusement.
/// </summary>
public sealed class L5xImporter
{
    public const string CategoryOpaque = "OPAQUE";
    public const string CategoryOutOfScope = "HORS_PERIMETRE";
    public const string CategoryUnknown = "INCONNU";

    // Éléments de Controller reconnus mais non analysés en J1a : conservés comme opaques.
    private static readonly Dictionary<string, string> OpaqueControllerChildren = new(StringComparer.Ordinal)
    {
        ["Modules"] = "configuration E/S et réseau non analysée en J1a (jalon J9)",
        ["RedundancyInfo"] = "redondance : attributs lus (IR-RED-*), synchronisation non analysée (jalon J10)",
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

    private readonly string _path;
    private readonly HashSet<XElement> _handled = new(ReferenceEqualityComparer.Instance);
    private readonly List<OtherElement> _others = [];

    private L5xImporter(string path) => _path = path;

    public static SourceProject Load(byte[] content, string path, long maxBytes = SecureXml.DefaultMaxBytes)
    {
        var doc = SecureXml.Load(content, maxBytes);
        return new L5xImporter(path).Read(doc);
    }

    private SourceProject Read(XDocument doc)
    {
        var root = doc.Root ?? throw new ImportException("document vide");
        if (root.Name.LocalName != "RSLogix5000Content")
            throw new ImportException($"racine inattendue « {root.Name.LocalName} » : RSLogix5000Content attendu");
        if (root.Name.NamespaceName != "")
            throw new ImportException($"espace de noms inattendu « {root.Name.NamespaceName} » sur la racine");
        Mark(root);

        var controllers = root.Elements("Controller").ToList();
        if (controllers.Count == 0) throw new ImportException("élément Controller absent (export partiel non pris en charge en J1a)");
        if (controllers.Count > 1) throw new ImportException($"{controllers.Count} éléments Controller : un seul attendu");
        var controller = controllers[0];
        Mark(controller);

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
                    break; // lu par Desc(controller)
                case "DataTypes":
                    Mark(child);
                    foreach (var dt in child.Elements("DataType")) dataTypes.Add(ReadDataType(dt));
                    break;
                case "AddOnInstructionDefinitions":
                    Mark(child);
                    foreach (var a in child.Elements())
                    {
                        if (a.Name.LocalName == "EncodedData" || (a.Name.LocalName == "AddOnInstructionDefinition" && IsProtected(a)))
                            Other(a, CategoryOpaque, "AOI protégée ou encodée : contenu inaccessible, jamais contourné (R-07)");
                        else if (a.Name.LocalName == "AddOnInstructionDefinition")
                            aois.Add(ReadAoi(a));
                    }
                    break;
                case "Tags":
                    Mark(child);
                    foreach (var t in child.Elements("Tag")) tags.Add(ReadTag(t, "Controller"));
                    break;
                case "Programs":
                    Mark(child);
                    foreach (var p in child.Elements("Program"))
                    {
                        if (IsSafety(p)) Other(p, CategoryOutOfScope, "programme Safety : inventorié, jamais migré en V1 (R-07)");
                        else programs.Add(ReadProgram(p));
                    }
                    break;
                case "Tasks":
                    Mark(child);
                    foreach (var t in child.Elements("Task"))
                    {
                        if (IsSafety(t)) Other(t, CategoryOutOfScope, "tâche Safety : inventoriée, jamais migrée en V1 (R-07)");
                        else tasks.Add(ReadTask(t));
                    }
                    break;
                case "SafetyInfo":
                    Other(child, CategoryOutOfScope, "informations Safety : hors périmètre V1 (R-07)");
                    break;
                default:
                    if (OpaqueControllerChildren.TryGetValue(n, out var reason)) Other(child, CategoryOpaque, reason);
                    break; // sinon : le filet final l'inventorie comme INCONNU
            }
        }

        var info = new ControllerInfo(
            Attr(controller, "Name") ?? throw new ImportException("Controller sans attribut Name"),
            Attr(controller, "ProcessorType"),
            Attr(root, "SoftwareRevision"),
            Desc(controller),
            Attrs(controller),
            Origin(controller));

        SafetyNet(root);

        return new SourceProject(
            Attrs(root), Attr(root, "SchemaRevision"), Attr(root, "SoftwareRevision"), Attr(root, "TargetType"),
            info, dataTypes, aois, tags, programs, tasks, _others);
    }

    /// <summary>Inventorie comme INCONNU chaque élément le plus haut qu'aucune règle n'a traité.</summary>
    private void SafetyNet(XElement root)
    {
        foreach (var e in root.Descendants())
        {
            if (_handled.Contains(e)) continue;
            if (e.Ancestors().Any(a => _handled.Contains(a) && IsSubtreeOwner(a))) continue;
            if (e.Ancestors().Any(a => !_handled.Contains(a))) continue; // un ancêtre est déjà signalé
            _others.Add(new OtherElement(e.Name.LocalName, Attr(e, "Name"), CategoryUnknown,
                $"élément non traité par l'importeur (parent : <{e.Parent?.Name.LocalName}>)", Origin(e), Raw(e)));
        }
    }

    // Éléments dont tout le sous-arbre a été consommé d'un bloc (texte brut ou contenu opaque conservé).
    private readonly HashSet<XElement> _subtreeOwners = new(ReferenceEqualityComparer.Instance);
    private bool IsSubtreeOwner(XElement e) => _subtreeOwners.Contains(e);

    private void Mark(XElement e) => _handled.Add(e);

    private void MarkSubtree(XElement e)
    {
        _handled.Add(e);
        _subtreeOwners.Add(e);
    }

    private void Other(XElement e, string category, string reason)
    {
        MarkSubtree(e);
        _others.Add(new OtherElement(e.Name.LocalName, Attr(e, "Name"), category, reason, Origin(e), Raw(e)));
    }

    private DataTypeDef ReadDataType(XElement dt)
    {
        Mark(dt);
        var members = new List<MemberDef>();
        foreach (var ms in dt.Elements("Members"))
        {
            Mark(ms);
            foreach (var m in ms.Elements("Member"))
            {
                Mark(m);
                members.Add(new MemberDef(
                    Req(m, "Name"), Req(m, "DataType"), Attr(m, "Dimension") ?? "0",
                    Bool(m, "Hidden"), Attr(m, "Target"),
                    ParseIntAttr(m, "BitNumber"),
                    Desc(m), Attrs(m), Origin(m)));
            }
        }
        return new DataTypeDef(Req(dt, "Name"), Attr(dt, "Class"), Desc(dt), members, Attrs(dt), Origin(dt));
    }

    private AoiDef ReadAoi(XElement a)
    {
        Mark(a);
        var name = Req(a, "Name");
        var parameters = new List<TagDef>();
        var locals = new List<TagDef>();
        var routines = new List<RoutineDef>();
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var child in a.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Description": break;
                case "RevisionNote":
                case "AdditionalHelpText":
                    texts[child.Name.LocalName] = Text(child);
                    break;
                case "Parameters":
                    Mark(child);
                    foreach (var p in child.Elements("Parameter")) parameters.Add(ReadTag(p, $"AOI:{name}"));
                    break;
                case "LocalTags":
                    Mark(child);
                    foreach (var t in child.Elements("LocalTag")) locals.Add(ReadTag(t, $"AOI:{name}"));
                    break;
                case "Routines":
                    Mark(child);
                    routines.AddRange(ReadRoutines(child, $"AOI:{name}"));
                    break;
            }
        }
        return new AoiDef(name, Attr(a, "Revision"), Desc(a), texts, parameters, locals, routines, Attrs(a), Origin(a));
    }

    private ProgramDef ReadProgram(XElement p)
    {
        Mark(p);
        var name = Req(p, "Name");
        var tags = new List<TagDef>();
        var routines = new List<RoutineDef>();
        foreach (var child in p.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Tags":
                    Mark(child);
                    foreach (var t in child.Elements("Tag")) tags.Add(ReadTag(t, $"Program:{name}"));
                    break;
                case "Routines":
                    Mark(child);
                    routines.AddRange(ReadRoutines(child, $"Program:{name}"));
                    break;
            }
        }
        return new ProgramDef(name, Attr(p, "MainRoutineName"), Attr(p, "Class"), Desc(p), tags, routines, Attrs(p), Origin(p));
    }

    private TaskDef ReadTask(XElement t)
    {
        Mark(t);
        var scheduled = new List<string>();
        foreach (var child in t.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "EventInfo":
                    Other(child, CategoryOpaque, "déclencheur d'événement non analysé en J1a");
                    break;
                case "ScheduledPrograms":
                    Mark(child);
                    foreach (var s in child.Elements("ScheduledProgram"))
                    {
                        Mark(s);
                        scheduled.Add(Req(s, "Name"));
                    }
                    break;
            }
        }
        return new TaskDef(Req(t, "Name"), Attr(t, "Type"), Attr(t, "Class"), Desc(t), scheduled, Attrs(t), Origin(t));
    }

    private TagDef ReadTag(XElement t, string scope)
    {
        Mark(t);
        var data = new List<TagData>();
        var comments = new List<OperandComment>();
        foreach (var child in t.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Data":
                case "DefaultData":
                    MarkSubtree(child);
                    // Conservé brut : l'interprétation des valeurs initiales est une tâche sémantique ultérieure.
                    data.Add(new TagData(child.Name.LocalName, Attr(child, "Format"),
                        child.HasElements ? string.Concat(child.Nodes().Select(n => n.ToString(SaveOptions.DisableFormatting))) : child.Value));
                    break;
                case "Comments":
                    Mark(child);
                    foreach (var c in child.Elements("Comment"))
                    {
                        comments.Add(new OperandComment(Req(c, "Operand"), Text(c)));
                    }
                    break;
            }
        }
        return new TagDef(
            Req(t, "Name"), scope,
            Attr(t, "TagType") ?? "Base",
            Attr(t, "DataType"),
            Attr(t, "Dimensions"),
            Attr(t, "AliasFor"),
            Attr(t, "Usage"),
            Bool(t, "Required"),
            Attr(t, "Visible") is null || Bool(t, "Visible"),
            Desc(t), data, comments, Attrs(t), Origin(t));
    }

    private static readonly Dictionary<string, string> ContentElement = new(StringComparer.Ordinal)
    {
        ["ST"] = "STContent", ["RLL"] = "RLLContent", ["FBD"] = "FBDContent", ["SFC"] = "SFCContent",
    };

    private IEnumerable<RoutineDef> ReadRoutines(XElement routinesElement, string container)
    {
        foreach (var r in routinesElement.Elements("Routine"))
        {
            Mark(r);
            var type = Attr(r, "Type") ?? "";
            List<StLine>? lines = null;
            string? raw = null;
            List<RungDef>? rungs = null;
            List<FbdSheetDef>? sheets = null;
            List<SfcElementDef>? sfc = null;
            if (type == "ST")
            {
                lines = [];
                foreach (var st in r.Elements("STContent"))
                {
                    Mark(st);
                    foreach (var l in st.Elements("Line"))
                    {
                        Mark(l); // un sous-élément inattendu dans <Line> est signalé par le filet, pas absorbé
                        // Numéro illisible : conservé avec la valeur sentinelle -1 et signalé par l'IR (IR-ST-02).
                        lines.Add(new StLine(int.TryParse(Attr(l, "Number"), System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1,
                            string.Concat(l.Nodes().OfType<XText>().Select(x => x.Value))));
                    }
                }
            }
            else if (ContentElement.TryGetValue(type, out var ce))
            {
                // Contenu non analysé en J1a mais conservé intégralement (opaque, pas perdu).
                var content = r.Element(ce);
                if (content is not null)
                {
                    raw = content.ToString(SaveOptions.DisableFormatting);
                    if (type == "RLL")
                    {
                        // RLL analysé : les rungs sont lus ; tout autre sous-élément est signalé par le filet.
                        Mark(content);
                        rungs = [];
                        foreach (var rung in content.Elements("Rung")) rungs.Add(ReadRung(rung));
                    }
                    else if (type == "FBD")
                    {
                        Mark(content);
                        sheets = [];
                        foreach (var sh in content.Elements("Sheet")) sheets.Add(ReadSheet(sh));
                    }
                    else if (type == "SFC")
                    {
                        Mark(content);
                        sfc = ReadSfc(content);
                    }
                    else MarkSubtree(content);
                }
                else if (type == "RLL")
                {
                    // Routine RLL exportée sans élément de contenu (observé dans un export réel : routine Prescan vide d'une AOI) :
                    // aucun contenu n'est caché, la routine est analysée comme vide ; tout autre sous-élément reste signalé par le filet.
                    rungs = [];
                }
            }
            yield return new RoutineDef(Req(r, "Name"), type, container, Desc(r), lines, raw, rungs, sheets, sfc, Attrs(r), Origin(r));
        }
    }

    private static readonly HashSet<string> FbdElements = new(StringComparer.Ordinal) { "IRef", "ORef", "Block", "Function", "Wire", "FeedbackWire", "ICon", "OCon", "AddOnInstruction", "JSR", "SBR", "RET", "TextBox", "Attachment" };

    private static readonly HashSet<string> SfcElements = new(StringComparer.Ordinal) { "Step", "Transition", "Branch", "DirectedLink", "Stop", "SbrRet", "TextBox", "Attachment" };

    /// <summary>
    /// Éléments et sous-éléments DOCUMENTÉS par 1756-RM014 chap. 11 (p. 256-276) : Step{Preset, LimitHigh, LimitLow, Action{Preset, Body}},
    /// Transition{Condition}, Branch{Leg}, SbrRet, Stop, DirectedLink, TextBox{Text}, Attachment. Tout autre élément n'est PAS traité :
    /// le filet final l'inventorie INCONNU avec son contenu brut.
    /// </summary>
    private List<SfcElementDef> ReadSfc(XElement content)
    {
        var list = new List<SfcElementDef>();
        foreach (var c in content.Elements())
        {
            var kind = c.Name.LocalName;
            if (!SfcElements.Contains(kind)) continue;
            Mark(c);
            List<SfcPartDef>? parts = null;
            if (kind == "Step")
            {
                parts = [];
                foreach (var p in c.Elements())
                    switch (p.Name.LocalName)
                    {
                        case "Preset" or "LimitHigh" or "LimitLow": parts.Add(SfcStPart(p.Name.LocalName, p)); break;
                        case "Action":
                            Mark(p);
                            var kids = new List<SfcPartDef>();
                            foreach (var k in p.Elements())
                                if (k.Name.LocalName is "Preset" or "Body") kids.Add(SfcStPart(k.Name.LocalName, k));
                            parts.Add(new SfcPartDef("Action", Attrs(p), null, null, Origin(p), kids));
                            break;
                    }
            }
            else if (kind == "Transition")
            {
                parts = [];
                foreach (var p in c.Elements("Condition")) parts.Add(SfcStPart("Condition", p));
            }
            else if (kind == "TextBox")
            {
                // Deux formes documentées : texte direct (tableau p. 274) ou enfant <Text> (exemple officiel p. 276).
                parts = [];
                var t = c.Element("Text");
                if (t is not null) { Mark(t); parts.Add(new SfcPartDef("Text", Attrs(t), null, string.Concat(t.Nodes().OfType<XText>().Select(x => x.Value)), Origin(t))); }
                var direct = string.Concat(c.Nodes().OfType<XText>().Select(x => x.Value));
                if (direct.Trim().Length > 0) parts.Add(new SfcPartDef("Text", new Dictionary<string, string>(), null, direct, Origin(c)));
            }
            list.Add(new SfcElementDef(kind, null, Attrs(c), Origin(c), parts));
            if (kind == "Branch")
                foreach (var leg in c.Elements("Leg"))
                {
                    Mark(leg);
                    list.Add(new SfcElementDef("Leg", Attr(c, "ID"), Attrs(leg), Origin(leg)));
                }
        }
        return list;
    }

    private SfcPartDef SfcStPart(string role, XElement holder)
    {
        Mark(holder);
        var lines = new List<StLine>();
        foreach (var st in holder.Elements("STContent"))
        {
            Mark(st);
            foreach (var l in st.Elements("Line"))
            {
                Mark(l);
                lines.Add(new StLine(int.TryParse(Attr(l, "Number"), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1,
                    string.Concat(l.Nodes().OfType<XText>().Select(x => x.Value))));
            }
        }
        return new SfcPartDef(role, Attrs(holder), lines, null, Origin(holder));
    }

    private FbdSheetDef ReadSheet(XElement sheet)
    {
        Mark(sheet);
        var elements = new List<FbdElementDef>();
        string? sheetName = null;
        foreach (var c in sheet.Elements())
        {
            var n = c.Name.LocalName;
            if (FbdElements.Contains(n))
            {
                Mark(c);
                // Sous-éléments documentés (RM014 p. 233-236) : <Array Name Operand/> d'un bloc, <InOutParameter Name Argument/> d'une instruction Add-On.
                List<FbdElementDef>? kids = null;
                var childName = n == "Block" ? "Array" : n == "AddOnInstruction" ? "InOutParameter" : null;
                if (n == "TextBox")
                {
                    // Texte : enfant <Text> (export réel) ou texte direct (RM014 p. 242) ; zone vide possible.
                    kids = [];
                    var t = c.Element("Text");
                    if (t is not null) { Mark(t); kids.Add(new FbdElementDef("Text", new Dictionary<string, string> { ["valeur"] = string.Concat(t.Nodes().OfType<XText>().Select(x => x.Value)) }, Origin(t))); }
                    var direct = string.Concat(c.Nodes().OfType<XText>().Select(x => x.Value));
                    if (direct.Trim().Length > 0) kids.Add(new FbdElementDef("Text", new Dictionary<string, string> { ["valeur"] = direct }, Origin(c)));
                }
                else if (childName is not null)
                {
                    kids = [];
                    foreach (var k in c.Elements(childName)) { Mark(k); kids.Add(new FbdElementDef(childName, Attrs(k), Origin(k))); }
                }
                elements.Add(new FbdElementDef(n, Attrs(c), Origin(c), kids));
            }
            else if (n == "Description")
            {
                // RM014 p. 228 : le nom de la feuille est stocké dans <Description> sous <Sheet>.
                Mark(c);
                sheetName = Text(c);
            }
            // tout autre élément : signalé INCONNU par le filet final
        }
        var number = Attr(sheet, "Number");
        int num = int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : -1;
        return new FbdSheetDef(num, elements, Attrs(sheet), Origin(sheet), sheetName);
    }

    private RungDef ReadRung(XElement rung)
    {
        Mark(rung);
        string? comment = null;
        var texts = rung.Elements("Text").ToList();
        foreach (var c in rung.Elements("Comment")) comment = Text(c);
        foreach (var t in texts) Mark(t);
        if (texts.Count != 1)
            throw new ImportException($"rung ligne {((IXmlLineInfo)rung).LineNumber} : {texts.Count} éléments <Text> (un seul attendu)");
        var number = Attr(rung, "Number");
        int n = int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : -1;
        return new RungDef(n, Attr(rung, "Type"), comment, texts[0].Value, Attrs(rung), Origin(rung));
    }

    private static bool IsProtected(XElement a) =>
        a.Element("EncodedData") is not null || a.Attribute("EncryptionConfig") is not null;

    private static bool IsSafety(XElement e) => string.Equals(Attr(e, "Class"), "Safety", StringComparison.OrdinalIgnoreCase);

    private static string Raw(XElement e) => e.ToString(SaveOptions.DisableFormatting);

    private static string? Attr(XElement e, string name) => e.Attribute(name)?.Value;

    private static string Req(XElement e, string name) =>
        Attr(e, name) ?? throw new ImportException($"attribut obligatoire « {name} » absent sur <{e.Name.LocalName}> ligne {((IXmlLineInfo)e).LineNumber}");

    private static bool Bool(XElement e, string name) => string.Equals(Attr(e, name), "true", StringComparison.OrdinalIgnoreCase);

    private static int? ParseIntAttr(XElement e, string name)
    {
        var v = Attr(e, name);
        if (v is null) return null;
        if (int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var i)) return i;
        throw new ImportException($"attribut {name}=\"{v}\" non entier sur <{e.Name.LocalName}> ligne {((IXmlLineInfo)e).LineNumber}");
    }

    /// <summary>Description : texte simple, ou descriptions localisées « [langue] texte ». Sous-éléments inconnus → filet.</summary>
    private string? Desc(XElement e)
    {
        var d = e.Element("Description");
        return d is null ? null : Text(d);
    }

    private string Text(XElement e)
    {
        Mark(e);
        if (!e.HasElements) return e.Value;
        var parts = new List<string>();
        foreach (var l in e.Elements("LocalizedDescription").Concat(e.Elements("LocalizedComment")))
        {
            Mark(l);
            parts.Add($"[{Attr(l, "Lang") ?? "?"}] {string.Concat(l.Nodes().OfType<XText>().Select(x => x.Value))}");
        }
        return string.Join("\n", parts);
    }

    private static IReadOnlyDictionary<string, string> Attrs(XElement e) =>
        e.Attributes().Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);

    private XmlOrigin Origin(XElement e)
    {
        var li = (IXmlLineInfo)e;
        return new XmlOrigin(_path, li.LineNumber, li.LinePosition);
    }
}
