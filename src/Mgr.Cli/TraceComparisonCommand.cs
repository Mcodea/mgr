using System.Text.Json;
using Mgr.Core.DifferentialTesting;
using Mgr.Core.Import;

namespace Mgr.Cli;

internal static class TraceComparisonCommand
{
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length != 3 || args.Skip(1).Any(path => string.IsNullOrWhiteSpace(path) || path.StartsWith('-')))
        {
            stderr.WriteLine("Usage : migrate comparer-traces <source.json> <cible.json>");
            return Program.ExitUsage;
        }

        try
        {
            var report = TraceComparison.CompareFiles(args[1], args[2]);
            stdout.WriteLine(JsonSerializer.Serialize(report, ImportWriter.Json));
            return report.FirstDifference is null ? Program.ExitOk : Program.ExitTraceDifference;
        }
        catch (InvalidDataException ex)
        {
            stderr.WriteLine($"NON_EXÉCUTÉ : {ex.Message}");
            return Program.ExitImportError;
        }
    }
}
