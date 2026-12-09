using System.Xml;
using System.Xml.Linq;

namespace Mgr.Core.Import;

/// <summary>Lecture XML durcie (EX-SEC-01) : DTD interdites, aucun résolveur externe, taille bornée.</summary>
public static class SecureXml
{
    public const long DefaultMaxBytes = 64L * 1024 * 1024;

    public static XDocument Load(byte[] content, long maxBytes = DefaultMaxBytes)
    {
        if (content.LongLength > maxBytes)
            throw new ImportException($"fichier trop volumineux : {content.LongLength} octets > limite {maxBytes}");

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = maxBytes,
            IgnoreWhitespace = false,
            CloseInput = true,
        };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content, writable: false), settings);
            return XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            throw new ImportException($"XML invalide ou refusé : {ex.Message}", ex);
        }
    }
}
