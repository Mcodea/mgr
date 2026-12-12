using System.Text.Json;
using Mgr.Core.Import;
using static Mgr.Core.DifferentialTesting.TraceJson;

namespace Mgr.Core.DifferentialTesting;

public sealed record ReplayProvenance(string ProjectSha256, string ScenarioSha256, string Program, string Routine);
public sealed record TraceOrigin(SourceFingerprint File, string Execution, string ToolVersion, ReplayProvenance? Replay = null);

internal sealed record Trace(string Scenario, int PeriodMs, TraceOrigin Origin, IReadOnlyList<TraceCycle> Cycles);
internal sealed record TraceCycle(SortedDictionary<string, object> Inputs, SortedDictionary<string, object> Observables);

internal static class TraceReader
{
    internal static Trace Read(string path) => TraceJson.Read(path, Parse);

    private static Trace Parse(JsonElement root, SourceFingerprint fingerprint)
    {
        RequireFields(root, "trace", "version", "scenario", "periodMs", "origin", "cycles");
        if (ReadInt(root.GetProperty("version"), "version") != 1)
            throw new InvalidDataException("Version de trace inconnue.");

        var scenario = ReadText(root.GetProperty("scenario"), "scenario");
        var periodMs = ReadInt(root.GetProperty("periodMs"), "periodMs");
        if (periodMs <= 0)
            throw new InvalidDataException("La période déclarée doit être strictement positive.");

        var origin = root.GetProperty("origin");
        bool hasReplay = origin.ValueKind == JsonValueKind.Object && origin.TryGetProperty("replay", out _);
        if (hasReplay)
            RequireFields(origin, "origin", "execution", "toolVersion", "replay");
        else
            RequireFields(origin, "origin", "execution", "toolVersion");
        var execution = ReadText(origin.GetProperty("execution"), "execution");
        if (execution is not ("SYNTHETIQUE" or "INTERPRETEUR_INTERNE" or "SIMULATEUR_CONSTRUCTEUR" or "BANC_AUTORISE"))
            throw new InvalidDataException("Origine d’exécution inconnue.");
        var toolVersion = ReadText(origin.GetProperty("toolVersion"), "toolVersion");
        var replay = hasReplay ? ReadReplay(origin.GetProperty("replay"), execution) : null;

        var cycles = root.GetProperty("cycles");
        if (cycles.ValueKind != JsonValueKind.Array || cycles.GetArrayLength() == 0)
            throw new InvalidDataException("La trace doit contenir au moins un cycle.");

        var result = new List<TraceCycle>(cycles.GetArrayLength());
        foreach (var sample in cycles.EnumerateArray())
        {
            var label = $"cycle {result.Count}";
            RequireFields(sample, label, "cycle", "inputs", "observables");
            if (ReadInt(sample.GetProperty("cycle"), label) != result.Count)
                throw new InvalidDataException($"Numéro inattendu au {label}. Les cycles doivent se suivre à partir de 0.");

            var inputs = ReadValues(sample.GetProperty("inputs"), label + " / inputs");
            var observables = ReadValues(sample.GetProperty("observables"), label + " / observables");
            if (observables.Count == 0)
                throw new InvalidDataException($"Aucune observable au {label}.");
            if (result.Count > 0)
            {
                RequireSameSignalShape(result[0].Inputs, inputs, label + " / inputs");
                RequireSameSignalShape(result[0].Observables, observables, label + " / observables");
            }
            result.Add(new TraceCycle(inputs, observables));
        }
        return new Trace(scenario, periodMs, new TraceOrigin(fingerprint, execution, toolVersion, replay), result);
    }

    private static ReplayProvenance ReadReplay(JsonElement element, string execution)
    {
        if (execution != "INTERPRETEUR_INTERNE")
            throw new InvalidDataException("La provenance du rejeu est réservée à l’interpréteur interne.");
        RequireFields(element, "replay", "projectSha256", "scenarioSha256", "program", "routine");
        return new ReplayProvenance(
            ReadHash(element.GetProperty("projectSha256"), "projectSha256"),
            ReadHash(element.GetProperty("scenarioSha256"), "scenarioSha256"),
            ReadText(element.GetProperty("program"), "program"),
            ReadText(element.GetProperty("routine"), "routine"));
    }

    private static string ReadHash(JsonElement value, string label)
    {
        var hash = ReadText(value, label);
        if (hash.Length != 64 || !hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new InvalidDataException($"{label} doit être une empreinte SHA-256 hexadécimale minuscule.");
        return hash;
    }

    internal static void RequireSameSignalShape(SortedDictionary<string, object> expected,
        SortedDictionary<string, object> actual, string label)
    {
        if (expected.Count != actual.Count)
            throw new InvalidDataException($"{label} : nombre de signaux différent.");
        foreach (var signal in expected)
        {
            if (!actual.TryGetValue(signal.Key, out var value))
                throw new InvalidDataException($"{label} : signal {signal.Key} manquant.");
            if (signal.Value.GetType() != value.GetType())
                throw new InvalidDataException($"{label} : type différent pour {signal.Key}.");
        }
    }
}
