using System.Buffers;
using System.Text.Json;
using Mgr.Core.DifferentialTesting;
using Mgr.Core.Import;
using Mgr.Core.Inventory;
using Mgr.Core.Ir;
using static Mgr.Core.DifferentialTesting.TraceJson;

namespace Mgr.Core.Exec;

/// <summary>Exécute une seule routine ST à l’aide de l’interpréteur interne et écrit une trace au format du comparateur.</summary>
public static class StReplay
{
    private const int MaxCycles = 1_000;
    private const int MaxStepsPerCycle = 10_000;

    public static string Record(ImportOutcome project, string scenarioPath, string toolVersion, Func<IrVariable, bool> isOrdinaryStorage)
    {
        return TraceJson.Read(scenarioPath, (root, fingerprint) =>
        {
            RequireFields(root, "scénario", "version", "scenario", "periodMs", "program", "routine", "initial", "observables", "inputs");
            if (ReadInt(root.GetProperty("version"), "version") != 1)
                throw new InvalidDataException("Version de scénario inconnue.");
            string name = ReadText(root.GetProperty("scenario"), "scenario");
            int periodMs = ReadInt(root.GetProperty("periodMs"), "periodMs");
            if (periodMs <= 0)
                throw new InvalidDataException("La période déclarée doit être strictement positive.");

            var (program, routine) = SelectRoutine(project, ReadText(root.GetProperty("program"), "program"),
                ReadText(root.GetProperty("routine"), "routine"));
            var declarations = project.Ir.Globals.Concat(program.Variables).ToArray();
            if (declarations.Any(variable => !isOrdinaryStorage(variable)))
                throw new InvalidDataException("Le rejeu exige des variables de stockage ordinaires dans les portées utilisées.");
            var variables = declarations.ToLookup(v => v.Name, StringComparer.OrdinalIgnoreCase);
            if (variables.Any(group => group.Count() > 1))
                throw new InvalidDataException("Des variables de portées distinctes ou en doublon partagent le même nom dans l’état du modèle.");

            string[] observables = ReadObservables(root.GetProperty("observables"), variables);
            var interpreter = new IrInterpreter(MaxStepsPerCycle);
            var initial = ReadValues(root.GetProperty("initial"), "initial");
            Apply(interpreter.State, variables, initial);
            var buffer = new ArrayBufferWriter<byte>();
            using var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = ImportWriter.Json.Encoder });
            writer.WriteStartObject();
            writer.WriteNumber("version", 1);
            writer.WriteString("scenario", name);
            writer.WriteNumber("periodMs", periodMs);
            writer.WritePropertyName("origin");
            var replay = new ReplayProvenance(project.Source.Sha256, fingerprint.Sha256, program.Name, routine.Name);
            JsonSerializer.Serialize(writer, new { execution = "INTERPRETEUR_INTERNE", toolVersion, replay }, ImportWriter.Json);
            writer.WriteStartArray("cycles");
            RunCycles(root.GetProperty("inputs"), interpreter, routine, variables, initial, observables, writer);
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.Flush();
            RequireTraceSize(writer);
            return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
        });
    }

    private static (IrProgram Program, IrRoutine Routine) SelectRoutine(ImportOutcome project, string programName, string routineName)
    {
        if (project.Ir.Diagnostics.Any(d => d.Severity == "ERREUR") ||
            project.Inventory.Entries.Any(e => e.Status is InventoryStatus.OutOfScope or InventoryStatus.Unknown))
            throw new InvalidDataException("Le projet contient une erreur d’analyse ou un élément inconnu ou hors périmètre.");

        var programs = project.Ir.Programs.Where(p => p.Name == programName).ToList();
        if (programs.Count != 1)
            throw new InvalidDataException($"Programme introuvable ou ambigu : {programName}.");
        var program = programs[0];
        var routines = program.Routines.Where(r => r.Name == routineName).ToList();
        if (routines.Count != 1 || routines[0] is not { Language: "ST", Status: "ANALYSEE", Body.Count: > 0 })
            throw new InvalidDataException($"La routine {programName}/{routineName} doit être une routine ST non vide et entièrement analysée.");
        return (program, routines[0]);
    }

    private static void RunCycles(JsonElement inputsByCycle, IrInterpreter interpreter, IrRoutine routine,
        ILookup<string, IrVariable> variables, SortedDictionary<string, object> initial, string[] observables,
        Utf8JsonWriter writer)
    {
        if (inputsByCycle.ValueKind != JsonValueKind.Array || inputsByCycle.GetArrayLength() is < 1 or > MaxCycles)
            throw new InvalidDataException($"La séquence doit contenir de 1 à {MaxCycles} cycles.");
        SortedDictionary<string, object>? firstInputs = null;
        int cycle = 0;
        foreach (var element in inputsByCycle.EnumerateArray())
        {
            var inputs = ReadValues(element, $"entrées cycle {cycle}");
            if (firstInputs is not null)
                TraceReader.RequireSameSignalShape(firstInputs, inputs, $"entrées cycle {cycle}");
            firstInputs ??= inputs;
            if (cycle == 0 && inputs.Keys.Intersect(initial.Keys, StringComparer.OrdinalIgnoreCase).Any())
                throw new InvalidDataException("Une variable ne peut pas figurer à la fois dans l’état initial et dans les entrées.");
            Apply(interpreter.State, variables, inputs);
            var execution = interpreter.Run(routine);
            if (execution.Status != RunStatus.Completed)
            {
                string position = execution.Pos is { } pos ? $" (ligne {pos.Line}, colonne {pos.Column})" : "";
                throw new InvalidDataException($"Cycle {cycle}{position} : {execution.Message}");
            }
            if (execution.Assumptions.Count > 0)
                throw new InvalidDataException($"Cycle {cycle} : hypothèses non validées ({string.Join(", ", execution.Assumptions)}).");

            var outputs = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (string observable in observables)
            {
                var value = interpreter.State.Get(observable);
                outputs.Add(observable, value switch
                {
                    BoolValue b => b.V,
                    IntValue { Type: "DINT", V: >= int.MinValue and <= int.MaxValue } n => (int)n.V,
                    _ => throw new InvalidDataException($"Cycle {cycle} : valeur absente ou non prise en charge pour {observable}.")
                });
            }
            JsonSerializer.Serialize(writer, new Sample(cycle, inputs, outputs), ImportWriter.Json);
            RequireTraceSize(writer);
            cycle++;
        }
    }

    private static void RequireTraceSize(Utf8JsonWriter writer)
    {
        if (writer.BytesCommitted + writer.BytesPending + 1 > MaxBytes)
            throw new InvalidDataException("La trace dépasserait la taille admise par le comparateur.");
    }

    private static string[] ReadObservables(JsonElement element, ILookup<string, IrVariable> variables)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() == 0)
            throw new InvalidDataException("Le scénario doit déclarer au moins une observable.");
        var names = element.EnumerateArray().Select(value => ReadText(value, "observable")).ToArray();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
            throw new InvalidDataException("Une observable est déclarée plusieurs fois.");
        foreach (var name in names) FindType(variables, name);
        return names;
    }

    private static string FindType(ILookup<string, IrVariable> variables, string name)
    {
        if (variables[name].SingleOrDefault() is not { } variable || variable.Name != name ||
            variable.AliasFor is not null || variable.Dimensions is not (null or "" or "0") || variable.Type.Kind != IrType.Elementary ||
            variable.Type.Name is not ("BOOL" or "DINT"))
            throw new InvalidDataException($"Variable {name} introuvable ou non prise en charge : nom exact et scalaire BOOL ou DINT requis.");
        return variable.Type.Name;
    }

    private static void Apply(MachineState state, ILookup<string, IrVariable> variables, SortedDictionary<string, object> values)
    {
        foreach (var (name, value) in values)
        {
            var type = FindType(variables, name);
            state.Set(name, (type, value) switch
            {
                ("BOOL", bool b) => new BoolValue(b),
                ("DINT", int n) => new IntValue(type, n),
                _ => throw new InvalidDataException($"Valeur de {name} incompatible avec le type déclaré {type}.")
            });
        }
    }

    private sealed record Sample(int Cycle, SortedDictionary<string, object> Inputs, SortedDictionary<string, object> Observables);
}
