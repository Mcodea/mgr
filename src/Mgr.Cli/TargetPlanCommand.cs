using System.Text.Json;
using Mgr.Adapters.Logix.Catalog;
using System.Security.Cryptography;
using Mgr.Core.Import;
using Mgr.Core.Migration;

namespace Mgr.Cli;

internal static class TargetPlanCommand
{
    internal static int Run(string file, string outDir, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            var outcome = new ImportService(Program.Adapters()).ImportFile(file);
            var plan = TargetPlanBuilder.Build(outcome, "M580 standard", SourceReferences);
            Directory.CreateDirectory(outDir);
            string path = Path.Combine(outDir, "plan-cible.json");

            // L'import sélectionne par contenu : même un fichier nommé plan-cible.json peut être le L5X original.
            if (File.Exists(path))
            {
                using var existing = File.OpenRead(path);
                if (existing.Length == outcome.Source.SizeBytes &&
                    Convert.ToHexStringLower(SHA256.HashData(existing)) == outcome.Source.Sha256)
                    throw new IOException("la sortie correspond au fichier source ; choisis un autre dossier");
            }

            // Remplacer l'entrée du dossier après sérialisation complète, sans écrire à travers un lien existant.
            string temp = Path.Combine(outDir, $".plan-cible-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    JsonSerializer.Serialize(stream, plan, ImportWriter.Json);
                File.Move(temp, path, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }
            stdout.WriteLine($"Plan cible : {path}");
            stdout.WriteLine($"Statut : {plan.Status} — {plan.StCalls.Count} appel(s) ST recensé(s), aucun programme cible généré.");
            return Program.ExitOk;
        }
        catch (Exception ex) when (ex is ImportException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"ÉCHEC du plan cible : {ex.Message}");
            return Program.ExitImportError;
        }
    }

    private static IReadOnlyList<string> SourceReferences(string mnemonic)
    {
        var catalog = SemanticCatalog.Logix;
        // Référencer une entrée exacte ; un renommage seul ne démontre pas la sémantique du nom rencontré.
        if (!catalog.Instructions.TryGetValue(mnemonic, out var entry)) return [];
        return entry.Editions.Where(pair => pair.Value.Page.HasValue)
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key} p. {pair.Value.Page} (référentiel source {catalog.Version})")
            .ToArray();
    }
}
