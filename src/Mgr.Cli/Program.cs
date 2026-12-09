using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using Mgr.Core;

if (args.Length != 2 || args[0] != "import")
{
    Console.Error.WriteLine("Usage : mgr import <fichier.L5X>");
    return 2;
}

try
{
    using FileStream fs = File.OpenRead(args[1]);
    ImportResult result = L5xImporter.Import(fs);
    var options = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    Console.WriteLine(JsonSerializer.Serialize(result, options));
    return 0;
}
catch (Exception ex) when (ex is IOException or XmlException or L5xFormatException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Échec de l'import : {ex.Message}");
    return 1;
}
