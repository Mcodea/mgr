using System.Text.Json;
using Mgr.Core.Hashing;
using Mgr.Core.Import;

namespace Mgr.Core.DifferentialTesting;

public sealed record TraceOrigin(SourceFingerprint File, string Execution, string ToolVersion);

internal sealed record Trace(string Scenario, int PeriodMs, TraceOrigin Origin, IReadOnlyList<TraceCycle> Cycles);
internal sealed record TraceCycle(SortedDictionary<string, object> Inputs, SortedDictionary<string, object> Observables);

internal static class TraceReader
{
    private const int MaxBytes = 8 * 1024 * 1024;

    internal static Trace Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            long length = stream.Length;
            if (length > MaxBytes)
                throw new InvalidDataException("La taille maximale d’une trace est de 8 Mio.");

            var bytes = new byte[(int)length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("La taille de la trace a changé pendant la lecture.");
            // UTF-8 : accepter le BOM que certains outils Windows ajoutent, mais hacher les octets d’origine.
            var json = bytes.AsMemory();
            if (json.Span.StartsWith(System.Text.Encoding.UTF8.Preamble))
                json = json[System.Text.Encoding.UTF8.Preamble.Length..];

            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 8
            });
            var root = document.RootElement;
            RequireFields(root, "trace", "version", "scenario", "periodMs", "origin", "cycles");
            if (ReadInt(root.GetProperty("version"), "version") != 1)
                throw new InvalidDataException("Version de trace inconnue.");

            var scenario = ReadText(root.GetProperty("scenario"), "scenario");
            var periodMs = ReadInt(root.GetProperty("periodMs"), "periodMs");
            if (periodMs <= 0)
                throw new InvalidDataException("La période déclarée doit être strictement positive.");

            var origin = root.GetProperty("origin");
            RequireFields(origin, "origin", "execution", "toolVersion");
            var execution = ReadText(origin.GetProperty("execution"), "execution");
            if (execution is not ("SYNTHETIQUE" or "INTERPRETEUR_INTERNE" or "SIMULATEUR_CONSTRUCTEUR" or "BANC_AUTORISE"))
                throw new InvalidDataException("Origine d’exécution inconnue.");
            var toolVersion = ReadText(origin.GetProperty("toolVersion"), "toolVersion");
            var fingerprint = new SourceFingerprint(Path.GetFileName(path), length, Sha256File.Of(bytes));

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
            return new Trace(scenario, periodMs, new TraceOrigin(fingerprint, execution, toolVersion), result);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException
            or InvalidOperationException or ArgumentException)
        {
            throw new InvalidDataException($"{path} : {ex.Message}", ex);
        }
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

    private static SortedDictionary<string, object> ReadValues(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{label} doit être un objet de signaux.");
        var values = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var field in element.EnumerateObject())
        {
            if (string.IsNullOrWhiteSpace(field.Name))
                throw new InvalidDataException($"{label} contient un nom de signal vide.");
            values.Add(field.Name, field.Value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => ReadInt(field.Value, $"{label} / {field.Name}")
            });
        }
        return values;
    }

    private static void RequireFields(JsonElement element, string label, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            element.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !element.TryGetProperty(field, out _)))
            throw new InvalidDataException($"{label} doit contenir exactement ces champs : {string.Join(", ", fields)}.");
    }

    private static int ReadInt(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int parsed))
            throw new InvalidDataException($"{label} doit être un entier signé sur 32 bits.");
        return parsed;
    }

    private static string ReadText(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } parsed || string.IsNullOrWhiteSpace(parsed))
            throw new InvalidDataException($"{label} doit être un texte non vide.");
        return parsed;
    }
}
