using System.Security.Cryptography;

namespace Mgr.Core;

/// <summary>Empreintes d'intégrité des fichiers originaux (EX-IR-03).</summary>
public static class Hashing
{
    public static string Sha256Hex(ReadOnlySpan<byte> data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
