using System.Text;
using System.Xml.Linq;
using Mgr.Core.Ir;
using Mgr.Core.Schemas;

namespace Mgr.Core.Gen;

/// <summary>Résultat d'export PLCopen : <c>Xml</c> est null si l'export est refusé ou si le fichier ne valide pas. <c>Validation</c> est le résultat de la validation XSD locale (jamais une conformité normative).</summary>
public sealed record PlcopenExport(byte[]? Xml, IReadOnlyList<string> Diagnostics, IReadOnlyList<string> Skipped, SchemaValidationResult? Validation);

/// <summary>
/// Sérialisation PLCopen XML 2.01 (périmètre ST, variables élémentaires). DEUX garde-fous (docs/LICENCES_IEC_61131_10.md, D-12) :
/// 1) sans schéma PLCopen 2.01 attesté par l'utilisateur, AUCUN fichier n'est émis (pas de fichier présenté comme conforme) ;
/// 2) le fichier émis est validé contre ce schéma local, et le résultat est rendu — l'espace de noms et la structure ci-dessous sont des
///    hypothèses de travail (spécification non lue en entier), jamais une preuve de conformité. Toute entité hors périmètre est listée dans <c>Skipped</c>.
/// </summary>
public static class PlcopenXmlExporter
{
    public const string Namespace = "http://www.plcopen.org/xml/tc6_0201";
    private static readonly HashSet<string> Elementary = ["BOOL", "SINT", "INT", "DINT", "LINT", "REAL", "LREAL"];

    public static PlcopenExport Export(IrProject ir, ExternalSchemaStore store, string schemaDirectory, DateTime? creationUtc = null)
    {
        if (store.Capability(ExternalSchemaStore.DocPlcopenXml201) != SchemaCapability.AttestedForValidation)
            return new(null, ["Export PLCopen refusé : schéma « PLCopen XML 2.01 » absent ou non attesté (aucun fichier émis)."], [], null);

        var skipped = new List<string>();
        XNamespace ns = Namespace;
        XNamespace xh = "http://www.w3.org/1999/xhtml";
        var pous = new XElement(ns + "pous");
        foreach (var prog in ir.Programs)
        {
            var vars = new XElement(ns + "localVars");
            foreach (var v in prog.Variables)
            {
                if (v.Type.Kind != IrType.Elementary || !Elementary.Contains(v.Type.Name) || v.Dimensions is not null || v.AliasFor is not null)
                { skipped.Add($"variable {prog.Name}.{v.Name} : type {v.Type.Name} hors périmètre"); continue; }
                vars.Add(new XElement(ns + "variable", new XAttribute("name", v.Name), new XElement(ns + "type", new XElement(ns + v.Type.Name))));
            }
            foreach (var r in prog.Routines)
            {
                if (r.Language != "ST" || r.Body is null || r.Status != "ANALYSEE")
                { skipped.Add($"routine {prog.Name}.{r.Name} : langage/statut {r.Language}/{r.Status} hors périmètre"); continue; }
                var em = IrStEmitter.Emit(r.Body);
                if (em.NotEmitted.Count > 0)
                { skipped.Add($"routine {prog.Name}.{r.Name} : {em.NotEmitted.Count} instruction(s) non prise(s) en charge"); continue; }
                var iface = new XElement(ns + "interface");
                if (vars.HasElements) iface.Add(new XElement(vars));
                pous.Add(new XElement(ns + "pou", new XAttribute("name", $"{prog.Name}_{r.Name}"), new XAttribute("pouType", "program"),
                    iface, new XElement(ns + "body", new XElement(ns + "ST", new XElement(xh + "xhtml", em.Text)))));
            }
        }
        string ts = (creationUtc ?? DateTime.UtcNow).ToString("yyyy-MM-ddTHH:mm:ss");
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(ns + "project",
                new XElement(ns + "fileHeader", new XAttribute("companyName", "MGR"), new XAttribute("productName", "MGR"), new XAttribute("productVersion", "0"), new XAttribute("creationDateTime", ts)),
                new XElement(ns + "contentHeader", new XAttribute("name", ir.Controller), new XAttribute("modificationDateTime", ts)),
                new XElement(ns + "types", new XElement(ns + "dataTypes"), pous),
                new XElement(ns + "instances", new XElement(ns + "configurations"))));
        byte[] xml = new UTF8Encoding(false).GetBytes(doc.Declaration + "\n" + doc.Root);
        var val = store.Validate(ExternalSchemaStore.DocPlcopenXml201, xml, schemaDirectory);
        var diags = new List<string>();
        if (!val.SchemaValid) diags.Add("Le fichier émis ne valide PAS contre le schéma local : structure à corriger, fichier non utilisable.");
        return new(val.SchemaValid ? xml : null, diags, skipped, val);
    }
}
