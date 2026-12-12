using Mgr.Core.Ir;

namespace Mgr.Core.Exec;

/// <summary>Valeur d'exécution. Seuls BOOL, SINT, INT, DINT, LINT et REAL (32 bits) sont modélisés.</summary>
public abstract record Value;

public sealed record BoolValue(bool V) : Value;

/// <summary>Entier signé. <paramref name="Type"/> : SINT, INT, DINT ou LINT (majuscules).</summary>
public sealed record IntValue(string Type, long V) : Value;

public sealed record RealValue(float V) : Value;

/// <summary>Mode de balayage : normal, prescan ou postscan (documentés par instruction ; modélisés pour le sous-ensemble ladder seulement).</summary>
public enum ScanMode { Normal, Prescan, Postscan }

public enum RunStatus
{
    /// <summary>La routine s'est terminée ; les hypothèses exercées sont listées dans le résultat.</summary>
    Completed,
    /// <summary>Un comportement non établi ou non modélisé a été rencontré : AUCUN verdict ne peut s'appuyer sur ce résultat.</summary>
    Unsupported,
    /// <summary>Faute simulée (index hors limites, boucle trop longue).</summary>
    Fault
}

/// <param name="Assumptions">Hypothèses de modèle effectivement exercées pendant l'exécution. Un verdict d'équivalence qui s'appuie
/// sur cette exécution est conditionnel à ces hypothèses (EX-EQV-05).</param>
public sealed record ExecutionResult(RunStatus Status, string? Message, SrcRef? Pos, int Steps, IReadOnlyList<string> Assumptions);

/// <summary>État des variables entre les balayages. Clés insensibles à la casse : « Counter », « Motor1.Running », « Arr[3] ».</summary>
public sealed class MachineState
{
    private readonly Dictionary<string, Value> _values = new(StringComparer.OrdinalIgnoreCase);

    public Value? Get(string key) => _values.TryGetValue(key, out Value? v) ? v : null;

    public void Set(string key, Value value) => _values[key] = value;

    public IReadOnlyDictionary<string, Value> Snapshot() =>
        new Dictionary<string, Value>(_values, StringComparer.OrdinalIgnoreCase);
}

internal sealed class StopException(RunStatus status, string message, SrcRef pos) : Exception(message)
{
    public RunStatus Status { get; } = status;
    public SrcRef Pos { get; } = pos;
}
