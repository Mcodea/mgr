using System.Text.Json;
using Mgr.Core.Hashing;
using Mgr.Core.Import;

namespace Mgr.Core.DifferentialTesting;

internal static class TraceJson
{
    internal const int MaxBytes = 8 * 1024 * 1024;

    internal static T Read<T>(string path, Func<JsonElement, SourceFingerprint, T> parse)
    {
        try
        {
            using var stream = File.OpenRead(path);
            long length = stream.Length;
            if (length > MaxBytes)
                throw new InvalidDataException("La taille maximale du fichier est de 8 Mio.");

            var bytes = new byte[(int)length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("La taille du fichier a changé pendant la lecture.");
            // UTF-8 : accepter le BOM que certains outils Windows ajoutent, mais hacher les octets d’origine.
            var json = bytes.AsMemory();
            if (json.Span.StartsWith(System.Text.Encoding.UTF8.Preamble))
                json = json[System.Text.Encoding.UTF8.Preamble.Length..];

            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 8
            });
            var fingerprint = new SourceFingerprint(Path.GetFileName(path), length, Sha256File.Of(bytes));
            return parse(document.RootElement, fingerprint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException
            or InvalidOperationException or ArgumentException)
        {
            throw new InvalidDataException($"{path} : {ex.Message}", ex);
        }
    }

    internal static SortedDictionary<string, object> ReadValues(JsonElement element, string label)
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

    internal static void RequireFields(JsonElement element, string label, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            element.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !element.TryGetProperty(field, out _)))
            throw new InvalidDataException($"{label} doit contenir exactement ces champs : {string.Join(", ", fields)}.");
    }

    internal static int ReadInt(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int parsed))
            throw new InvalidDataException($"{label} doit être un entier signé sur 32 bits.");
        return parsed;
    }

    internal static string ReadText(JsonElement value, string label)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } parsed || string.IsNullOrWhiteSpace(parsed))
            throw new InvalidDataException($"{label} doit être un texte non vide.");
        return parsed;
    }
}
