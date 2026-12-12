using Mgr.Core.Exec;
using Mgr.Core.Import;

namespace Mgr.Cli;

internal static class StReplayCommand
{
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length != 3 || args.Skip(1).Any(path => string.IsNullOrWhiteSpace(path) || path.StartsWith('-')))
        {
            stderr.WriteLine("Usage : migrate rejouer-st <source.L5X> <scenario.json>");
            return Program.ExitUsage;
        }

        try
        {
            var project = new ImportService(Program.Adapters()).ImportFile(args[1]);
            // Format source pris en charge par cette commande : les tags Logix de type « Base ».
            var trace = StReplay.Record(project, args[2], $"MGR {Program.ToolVersion} (rejeu ST v1)",
                isOrdinaryStorage: static variable => variable.Kind == "Base");
            stdout.Write(trace);
            stdout.Write('\n');
            return Program.ExitOk;
        }
        catch (Exception ex) when (ex is ImportException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"NON_EXÉCUTÉ : {ex.Message}");
            return Program.ExitImportError;
        }
    }
}
