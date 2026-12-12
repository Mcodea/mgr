using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mgr.Core.Hashing;

namespace Mgr.Core.Import;

/// <summary>Écrit les sorties d'import (déterministes, sans horodatage) et un manifeste d'intégrité.</summary>
public static class ImportWriter
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public sealed record ManifestFile(string Name, string Sha256);
    public sealed record Manifest(string Tool, string ToolVersion, SourceFingerprint Source, object Adapter, IReadOnlyList<ManifestFile> Files, string Note);

    public static IReadOnlyList<string> Write(ImportOutcome outcome, string outDir, string toolVersion)
    {
        Directory.CreateDirectory(outDir);
        var files = new List<ManifestFile>();
        void Emit(string name, object value)
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Json) + "\n");
            File.WriteAllBytes(Path.Combine(outDir, name), bytes);
            files.Add(new ManifestFile(name, Sha256File.Of(bytes)));
        }
        Emit("inventaire.json", outcome.Inventory);
        Emit("ir.json", outcome.Ir);
        var manifest = new Manifest("migrate", toolVersion, outcome.Source, outcome.Adapter, files,
            "Manifeste d'intégrité (empreintes SHA-256) ; il n'est pas infalsifiable. Aucune migration n'est qualifiée par cette sortie.");
        var mbytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest, Json) + "\n");
        File.WriteAllBytes(Path.Combine(outDir, "manifeste.json"), mbytes);
        return files.Select(f => f.Name).Append("manifeste.json").ToList();
    }
}
