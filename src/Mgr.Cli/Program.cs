using Mgr.Adapters.Logix;
using Mgr.Core.Adapters;
using Mgr.Core.Import;

namespace Mgr.Cli;

public static class Program
{
    public const string ToolVersion = "0.1.0-j1a";

    public const int ExitOk = 0;
    public const int ExitUsage = 2;
    public const int ExitImportError = 3;
    public const int ExitTraceDifference = 4;

    public static IReadOnlyList<ISourceAdapter> Adapters() => [new LogixL5xAdapter()];

    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 1 && args[0] is "--version" or "-v") { stdout.WriteLine($"migrate {ToolVersion}"); return ExitOk; }
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h") { Usage(stdout); return args.Length == 0 ? ExitUsage : ExitOk; }
        if (args[0] == "rejouer-st") return StReplayCommand.Run(args, stdout, stderr);
        if (args[0] == "comparer-traces") return TraceComparisonCommand.Run(args, stdout, stderr);
        if (args[0] is not ("import" or "contract" or "plan-cible"))
        {
            stderr.WriteLine($"commande inconnue : {args[0]}");
            Usage(stderr);
            return ExitUsage;
        }
        string? file = null, outDir = null;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] is "--sortie" or "-o")
            {
                if (i + 1 >= args.Length) { stderr.WriteLine("--sortie attend un dossier"); return ExitUsage; }
                outDir = args[++i];
            }
            else if (file is null && !args[i].StartsWith('-')) file = args[i];
            else { stderr.WriteLine($"argument inattendu : {args[i]}"); return ExitUsage; }
        }
        if (file is null) { Usage(stderr); return ExitUsage; }
        outDir ??= Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, Path.GetFileNameWithoutExtension(file) + ".migrate");

        return args[0] switch
        {
            "import" => Import(file, outDir, stdout, stderr),
            "contract" => Contract(file, outDir, stdout, stderr),
            _ => TargetPlanCommand.Run(file, outDir, stdout, stderr)
        };
    }

    private static void Usage(TextWriter w)
    {
        w.WriteLine("Usage : migrate import <fichier source> [--sortie <dossier>]");
        w.WriteLine("        migrate contract <fichier source> [--sortie <dossier>]   (contrat d'équivalence : BROUILLON, non approuvé)");
        w.WriteLine("        migrate plan-cible <fichier source> [--sortie <dossier>]   (brouillon structurel, appels ST pour la cible M580 standard)");
        w.WriteLine("        migrate comparer-traces <source.json> <cible.json>   (comparaison exacte des relevés)");
        w.WriteLine("        migrate rejouer-st <source.L5X> <scenario.json>   (trace de l’interpréteur interne)");
        w.WriteLine("        migrate --version");
        w.WriteLine("La commande import produit inventaire.json, ir.json et manifeste.json (SHA-256). Aucune migration n'est qualifiée par cette commande.");
    }

    private static int Contract(string file, string outDir, TextWriter stdout, TextWriter stderr)
    {
        Mgr.Core.Equivalence.EquivalenceContract contract;
        try { contract = Mgr.Core.Equivalence.EquivalenceContractBuilder.Build(new ImportService(Adapters()).ImportFile(file)); }
        catch (ImportException ex) { stderr.WriteLine($"ÉCHEC : {ex.Message}"); return ExitImportError; }

        Directory.CreateDirectory(outDir);
        var path = Path.Combine(outDir, "contrat-equivalence.json");
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(contract, ImportWriter.Json) + "\n");
        var open = contract.Items.Count(i => i.Status != Mgr.Core.Equivalence.ItemStatus.Derived);
        stdout.WriteLine($"Contrat     : {path}");
        stdout.WriteLine($"Empreinte   : {contract.Hash}");
        stdout.WriteLine($"Statut      : {contract.Status} — {contract.ReviewStatus}");
        stdout.WriteLine($"Éléments    : {contract.Items.Count} dont {open} A_DECIDER ou NON_DETERMINE ; verdict inconditionnel autorisé : {(contract.UnconditionalVerdictAllowed ? "oui" : "NON")}");
        return ExitOk;
    }

    private static int Import(string file, string outDir, TextWriter stdout, TextWriter stderr)
    {
        ImportOutcome outcome;
        try
        {
            outcome = new ImportService(Adapters()).ImportFile(file);
        }
        catch (ImportException ex)
        {
            stderr.WriteLine($"ÉCHEC de l'import : {ex.Message}");
            return ExitImportError;
        }

        var written = ImportWriter.Write(outcome, outDir, ToolVersion);
        stdout.WriteLine($"Source      : {outcome.Source.FileName} ({outcome.Source.SizeBytes} octets)");
        stdout.WriteLine($"SHA-256     : {outcome.Source.Sha256}");
        stdout.WriteLine($"Adaptateur  : {outcome.Adapter.Family} {outcome.Adapter.AdapterVersion}");
        stdout.WriteLine($"Contrôleur  : {outcome.Ir.Controller} ({outcome.Ir.ProcessorType ?? "CPU non déclarée"}, v{outcome.Ir.SoftwareRevision ?? "?"})");
        stdout.WriteLine("Inventaire  : " + string.Join(", ", outcome.Inventory.CountByStatus.Select(kv => $"{kv.Key}={kv.Value}")));
        stdout.WriteLine($"Diagnostics : {outcome.Ir.Diagnostics.Count(d => d.Severity == "ERREUR")} erreur(s), {outcome.Ir.Diagnostics.Count(d => d.Severity == "AVERTISSEMENT")} avertissement(s)");
        foreach (var d in outcome.Ir.Diagnostics)
            stdout.WriteLine($"  [{d.Severity}] {d.Code} {d.Message}" + (d.Src is null ? "" : d.Src.Rung is { } rung ? $" ({d.Src.Container}/{d.Src.Routine} rung {rung}, col {d.Src.Column})" : $" ({d.Src.Container}/{d.Src.Routine} ligne {d.Src.Line}, col {d.Src.Column})"));
        stdout.WriteLine($"Sorties     : {outDir} ({string.Join(", ", written)})");
        stdout.WriteLine("Statut      : NON QUALIFIÉ (import et IR uniquement)");
        return ExitOk;
    }
}
