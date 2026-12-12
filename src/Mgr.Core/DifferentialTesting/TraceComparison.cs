namespace Mgr.Core.DifferentialTesting;

public sealed record TraceDifference(int Cycle, string Observable, object Source, object Target,
    IReadOnlyDictionary<string, object> Inputs)
{
    public string Criticality => "A_CONFIRMER";
}

public sealed record TraceComparisonResult(string Scenario, int PeriodMs, int CycleCount, int ObservableCount,
    TraceOrigin Source, TraceOrigin Target, TraceDifference? FirstDifference)
{
    public string Status => FirstDifference is null ? "AUCUN_ÉCART_OBSERVÉ" : "DIVERGENCE_DÉMONTRÉE";
    public string Scope => "Comparaison exacte des échantillons fournis. Origine, période et états initiaux non vérifiés. Aucune équivalence ni qualification déduite.";
}

public static class TraceComparison
{
    /// <summary>Compare les traces enregistrées, sans utiliser le générateur, un interpréteur ou un oracle commun.</summary>
    public static TraceComparisonResult CompareFiles(string sourcePath, string targetPath)
    {
        var source = TraceReader.Read(sourcePath);
        var target = TraceReader.Read(targetPath);
        if (!string.Equals(source.Scenario, target.Scenario, StringComparison.Ordinal))
            throw new InvalidDataException("Les traces doivent déclarer le même scénario.");
        if (source.PeriodMs != target.PeriodMs)
            throw new InvalidDataException("Les périodes déclarées diffèrent.");
        if (source.Cycles.Count != target.Cycles.Count)
            throw new InvalidDataException("Le nombre de cycles diffère. Aucune comparaison sur un préfixe.");

        TraceReader.RequireSameSignalShape(source.Cycles[0].Inputs, target.Cycles[0].Inputs, "Entrées source/cible");
        TraceReader.RequireSameSignalShape(source.Cycles[0].Observables, target.Cycles[0].Observables, "Observables source/cible");
        TraceDifference? first = null;
        for (int cycle = 0; cycle < source.Cycles.Count; cycle++)
        {
            var a = source.Cycles[cycle];
            var b = target.Cycles[cycle];
            foreach (var input in a.Inputs)
            {
                if (!Equals(input.Value, b.Inputs[input.Key]))
                    throw new InvalidDataException($"Entrée {input.Key} différente au cycle {cycle}.");
            }

            // Valider les entrées de toute la trace même si une divergence est déjà localisée.
            if (first is not null) continue;
            foreach (var observable in a.Observables)
            {
                var targetValue = b.Observables[observable.Key];
                if (Equals(observable.Value, targetValue)) continue;
                first = new TraceDifference(cycle, observable.Key, observable.Value, targetValue, a.Inputs);
                break;
            }
        }

        return new TraceComparisonResult(source.Scenario, source.PeriodMs, source.Cycles.Count,
            source.Cycles[0].Observables.Count, source.Origin, target.Origin, first);
    }
}
