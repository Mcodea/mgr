using Mgr.Core.Adapters;
using Mgr.Core.Hashing;

namespace Mgr.Core.Import;

public sealed record SourceFingerprint(string FileName, long SizeBytes, string Sha256);

public sealed record ImportOutcome(
    SourceFingerprint Source,
    AdapterCapabilities Adapter,
    Ir.IrProject Ir,
    Inventory.Inventory Inventory,
    Equivalence.AccessAnalysis? Accesses = null);

/// <summary>Orchestration de l'import : empreinte de l'original, sélection de l'adaptateur par capacités, import.</summary>
public sealed class ImportService(IEnumerable<ISourceAdapter> adapters)
{
    private readonly IReadOnlyList<ISourceAdapter> _adapters = adapters.ToList();

    public long MaxBytes { get; init; } = SecureXml.DefaultMaxBytes;

    public ImportOutcome ImportFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new ImportException($"fichier introuvable : {path}");
        if (info.Length > MaxBytes) throw new ImportException($"fichier trop volumineux : {info.Length} octets > limite {MaxBytes}");
        var bytes = File.ReadAllBytes(path);
        return Import(bytes, info.Name);
    }

    public ImportOutcome Import(byte[] content, string fileName)
    {
        // L'empreinte est calculée sur les octets lus, avant toute interprétation (EX-IR-03).
        var fingerprint = new SourceFingerprint(fileName, content.LongLength, Sha256File.Of(content));
        var head = content.AsMemory(0, Math.Min(content.Length, 4096));
        var candidates = _adapters.Where(a => a.CanRead(head.Span)).ToList();
        if (candidates.Count == 0) throw new ImportException("aucun adaptateur ne reconnaît ce fichier");
        if (candidates.Count > 1)
            throw new ImportException("plusieurs adaptateurs reconnaissent ce fichier : " + string.Join(", ", candidates.Select(c => c.Capabilities.Family)));
        var adapter = candidates[0];
        var result = adapter.Import(content, fileName);
        return new ImportOutcome(fingerprint, adapter.Capabilities, result.Ir, result.Inventory, result.Accesses);
    }
}
