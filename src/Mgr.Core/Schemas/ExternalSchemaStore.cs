using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Schema;
using Mgr.Core.Import;

namespace Mgr.Core.Schemas;

/// <summary>Un schéma XSD fourni localement par l'utilisateur (jamais embarqué dans le dépôt public, voir docs/LICENCES_IEC_61131_10.md).</summary>
public sealed record ExternalSchema(string FileName, string Sha256, string? TargetNamespace, SchemaAttestation? Attestation);

/// <summary>
/// Déclaration de l'utilisateur dans <c>schemas.manifest.json</c> : « ce fichier (empreinte) est tel document normatif, et je détiens les droits
/// d'usage requis ». Le logiciel n'établit RIEN : il enregistre l'attestation, ne vérifie ni l'authenticité ni la licence.
/// </summary>
public sealed record SchemaAttestation(string Sha256, string Document, bool RightsHeldByUser, string? Note);

public enum SchemaCapability
{
    /// <summary>Aucun schéma de ce document n'est présent : toute fonction qui en dépend est désactivée (jamais simulée).</summary>
    Absent,
    /// <summary>Un fichier est présent mais sans attestation de droits : consultation interne seulement, pas de validation « officielle ».</summary>
    PresentNonAttested,
    /// <summary>Fichier présent et attesté par l'utilisateur : la validation XSD est possible. Cela n'établit PAS la conformité normative.</summary>
    AttestedForValidation
}

public sealed record SchemaValidationResult(bool SchemaValid, IReadOnlyList<string> Errors, string Scope)
{
    public const string ScopeText = "validation XSD seulement : n'établit pas la conformité à la norme (sémantique, contraintes hors schéma, profils)";
}

/// <summary>
/// Chargement local de schémas officiels fournis par l'utilisateur. PLCopen XML 2.01 et IEC 61131-10 sont deux documents distincts :
/// l'identification se fait par <c>Document</c> déclaré dans le manifeste, jamais par supposition sur l'espace de noms.
/// </summary>
public sealed class ExternalSchemaStore
{
    public const string ManifestName = "schemas.manifest.json";
    public const string DocPlcopenXml201 = "PLCopen XML 2.01";
    public const string DocIec6113110 = "IEC 61131-10:2019";

    public IReadOnlyList<ExternalSchema> Schemas { get; }
    public IReadOnlyList<string> Diagnostics { get; }

    private ExternalSchemaStore(IReadOnlyList<ExternalSchema> s, IReadOnlyList<string> d) { Schemas = s; Diagnostics = d; }

    public static ExternalSchemaStore Empty { get; } = new([], ["aucun répertoire de schémas configuré"]);

    public static ExternalSchemaStore Load(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return Empty;
        var diags = new List<string>();
        var atts = new List<SchemaAttestation>();
        string manifest = Path.Combine(directory, ManifestName);
        if (File.Exists(manifest))
        {
            try
            {
                atts = JsonSerializer.Deserialize<List<SchemaAttestation>>(File.ReadAllText(manifest),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            }
            catch (JsonException ex) { diags.Add($"manifeste illisible : {ex.Message}"); }
        }
        var list = new List<ExternalSchema>();
        foreach (var f in Directory.EnumerateFiles(directory, "*.xsd", SearchOption.TopDirectoryOnly).OrderBy(x => x, StringComparer.Ordinal))
        {
            byte[] bytes = File.ReadAllBytes(f);
            string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            string? tns = null;
            try { tns = SecureXml.Load(bytes).Root?.Attribute("targetNamespace")?.Value; }
            catch (ImportException ex) { diags.Add($"{Path.GetFileName(f)} : {ex.Message}"); }
            list.Add(new ExternalSchema(Path.GetFileName(f), sha, tns, atts.FirstOrDefault(a => string.Equals(a.Sha256, sha, StringComparison.OrdinalIgnoreCase))));
        }
        foreach (var a in atts.Where(a => list.All(s => !string.Equals(s.Sha256, a.Sha256, StringComparison.OrdinalIgnoreCase))))
            diags.Add($"attestation sans fichier correspondant (empreinte {a.Sha256}) : ignorée");
        return new ExternalSchemaStore(list, diags);
    }

    public SchemaCapability Capability(string document)
    {
        var mine = Schemas.Where(s => s.Attestation is not null && s.Attestation.Document == document).ToList();
        if (mine.Count > 0)
            return mine.Any(s => s.Attestation!.RightsHeldByUser) ? SchemaCapability.AttestedForValidation : SchemaCapability.PresentNonAttested;
        return Schemas.Count == 0 ? SchemaCapability.Absent : SchemaCapability.Absent; // un fichier non attesté n'est attribué à AUCUN document
    }

    /// <summary>Valide un XML contre les schémas attestés pour <paramref name="document"/>. Lève si la capacité n'est pas <c>AttestedForValidation</c>.</summary>
    public SchemaValidationResult Validate(string document, byte[] xml, string directory)
    {
        if (Capability(document) != SchemaCapability.AttestedForValidation)
            throw new InvalidOperationException($"schémas « {document} » absents ou non attestés : validation indisponible (aucune simulation)");
        var set = new XmlSchemaSet { XmlResolver = null };
        foreach (var s in Schemas.Where(s => s.Attestation is { RightsHeldByUser: true } a && a.Document == document))
        {
            using var r = XmlReader.Create(Path.Combine(directory, s.FileName), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            set.Add(null, r);
        }
        var errors = new List<string>();
        var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = set, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        settings.ValidationEventHandler += (_, e) => errors.Add($"{e.Severity} ligne {e.Exception?.LineNumber} : {e.Message}");
        try
        {
            using var rd = XmlReader.Create(new MemoryStream(xml), settings);
            while (rd.Read()) { }
        }
        catch (XmlException ex) { errors.Add($"XML mal formé : {ex.Message}"); }
        return new SchemaValidationResult(errors.Count == 0, errors, SchemaValidationResult.ScopeText);
    }
}
