namespace Mgr.Core.Import;

public sealed class ImportException(string message, Exception? inner = null) : Exception(message, inner);
