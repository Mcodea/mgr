using System.Text;
using System.Text.Json;
using Mgr.Core.Hashing;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Equivalence;

public static class ItemStatus
{
    /// <summary>Valeur établie à partir du source, avec sa base.</summary>
    public const string Derived = "DERIVE";
    /// <summary>Décision humaine requise : l'outil ne propose aucune valeur.</summary>
    public const string ToDecide = "A_DECIDER";
    /// <summary>Non déterminable avec les informations disponibles (ex. configuration d'E/S opaque).</summary>
    public const string Undetermined = "NON_DETERMINE";
}

/// <summary>Élément du contrat. <c>Value</c> est null dès que le statut n'est pas DERIVE.</summary>
public sealed record ContractItem(string Id, string Subject, string Status, string? Value, string Basis, IReadOnlyList<string>? Options = null);

public sealed record ContractVariable(
    string Scope, string Name, string Kind, string Type, string? Dimensions, string? AliasFor,
    string Role, string RoleBasis, int Reads, int Writes, IReadOnlyList<string> PathsRead, IReadOnlyList<string> PathsWritten);

public sealed record ContractIdentity(string SourceFileName, long SourceSizeBytes, string SourceSha256, string IrVersion, string SourceFamily, string Controller, string? ProcessorType, string? SoftwareRevision);

public sealed record ContractTask(string Name, string? Type, int? RateMs, int? Priority, int? WatchdogMs, bool? Inhibited, IReadOnlyList<string> Programs);

public sealed record ContractApproval(string By, string At, string Reference);

/// <summary>
/// Contrat d'équivalence (EX-EQV-01), généré AVANT toute conversion et INDÉPENDANT de la cible : il ne contient aucune
/// information sur le programme cible. <c>Hash</c> couvre tout le contenu hors <c>Hash</c> et <c>Approval</c>.
/// Statut : tant que des éléments sont A_DECIDER / NON_DETERMINE, <c>UnconditionalVerdictAllowed</c> est faux (EX-EQV-05).
/// </summary>
public sealed record EquivalenceContract(
    string ContractVersion,
    string Status,
    string ReviewStatus,
    ContractIdentity Identity,
    IReadOnlyList<ContractVariable> Variables,
    IReadOnlyList<ContractTask> Tasks,
    IReadOnlyList<UnspecifiedUse> UnspecifiedUses,
    int UnresolvedReferences,
    bool AccessCountsAreLowerBounds,
    IReadOnlyList<ContractItem> Items,
    bool UnconditionalVerdictAllowed,
    string? Hash,
    ContractApproval? Approval);

public static class EquivalenceContractBuilder
{
    public const string Version = "0.1.0-brouillon";
    public const string StatusDraft = "BROUILLON_NON_APPROUVE";
    public const string ReviewPending = "EN ATTENTE DE RELECTURE INDEPENDANTE";

    public static EquivalenceContract Build(ImportOutcome outcome)
    {
        if (outcome.Accesses is null)
            throw new InvalidOperationException("l'adaptateur n'a fourni aucune analyse d'accès : contrat impossible à établir");
        var ir = outcome.Ir;
        var acc = outcome.Accesses;

        var identity = new ContractIdentity(outcome.Source.FileName, outcome.Source.SizeBytes, outcome.Source.Sha256, ir.IrVersion,
            ir.SourceFamily, ir.Controller, ir.ProcessorType, ir.SoftwareRevision);

        // Variables : contrôleur, programmes, AOI. Rôle toujours INCONNU : la configuration d'E/S (opaque) n'est pas analysée.
        var byVar = acc.Facts.GroupBy(f => f.Variable, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        ContractVariable Make(IrVariable v)
        {
            var key = $"{v.Scope}/{v.Name}";
            var facts = byVar.GetValueOrDefault(key) ?? [];
            var reads = facts.Where(f => f.Access == AccessKind.Read).ToList();
            var writes = facts.Where(f => f.Access == AccessKind.Write).ToList();
            return new ContractVariable(v.Scope, v.Name, v.Kind, v.Type.Name, v.Dimensions, v.AliasFor,
                "INCONNU", "rôle (entrée/sortie/interne) non déterminable : la configuration d'E/S n'est pas analysée",
                reads.Count, writes.Count,
                reads.Select(f => f.Path).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList(),
                writes.Select(f => f.Path).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList());
        }
        var variables = ir.Globals.Concat(ir.Programs.SelectMany(p => p.Variables))
            .Concat(ir.Aois.SelectMany(a => a.Parameters.Concat(a.Locals)))
            .Select(Make).OrderBy(v => v.Scope, StringComparer.Ordinal).ThenBy(v => v.Name, StringComparer.Ordinal).ToList();

        var tasks = ir.Tasks.Select(t => new ContractTask(t.Name, t.Type, t.RateMs, t.Priority, t.WatchdogMs, t.Inhibited, t.Programs))
            .OrderBy(t => t.Name, StringComparer.Ordinal).ToList();

        var usedTypes = variables.Select(v => v.Type).Distinct(StringComparer.Ordinal).OrderBy(t => t, StringComparer.Ordinal).ToList();

        var items = new List<ContractItem>
        {
            new("EQV-OBS-01", "Observables (variables dont l'évolution est comparée)", ItemStatus.ToDecide, null,
                "aucun rôle n'est déterminable (configuration d'E/S non analysée) ; choisir parmi les variables listées"),
            new("EQV-INP-01", "Entrées admissibles (domaines de valeurs, taux de variation, séquences interdites)", ItemStatus.ToDecide, null,
                "dépend du procédé et de la configuration d'E/S"),
            new("EQV-ENV-01", "Environnement (E/S asynchrones, communications, perte de liaison, qualité des valeurs)", ItemStatus.Undetermined, null,
                "configuration d'E/S, messages et connexions non analysés"),
            new("EQV-INI-01", "États initiaux admissibles (démarrage à chaud / à froid, rémanence)", ItemStatus.ToDecide, null,
                "la rémanence et le comportement au premier cycle ne sont pas modélisés",
                ["chaud", "froid", "chaud et froid"]),
            new("EQV-TYP-01", "Correspondance des types et des unités", ItemStatus.ToDecide, null,
                "types du source utilisés : " + string.Join(", ", usedTypes) + " ; aucune correspondance cible n'est définie dans ce contrat (indépendance vis-à-vis de la cible)"),
            new("EQV-SCH-01", "Ordonnancement (tâches, priorités, préemption, cycle)", ItemStatus.ToDecide, null,
                "paramètres de tâches du source reportés dans « tasks » ; le modèle d'exécution (préemption, cycle) n'est pas construit"),
            new("EQV-HOR-01", "Horizon de comparaison (nombre de cycles ou durée)", ItemStatus.ToDecide, null, "aucun chiffre proposé (EX-VAL-06)"),
            new("EQV-TOL-01", "Tolérances numériques et temporelles (avec justification)", ItemStatus.ToDecide, null, "aucun chiffre proposé (EX-VAL-06)"),
            new("EQV-REL-01", "Relation de traces", ItemStatus.ToDecide, null,
                "à choisir et justifier par propriété (EX-EQV-02)",
                ["égalité exacte", "équivalence observationnelle", "raffinement autorisé", "correspondance temporelle bornée", "tolérance numérique"]),
            new("EQV-NDT-01", "Non-déterminisme (tâches, E/S asynchrones)", ItemStatus.ToDecide, null,
                "à modéliser explicitement (EX-EQV-03) ; aucune trace supplémentaire n'est ignorée par défaut"),
        };

        if (acc.Unspecified.Count > 0)
            items.Add(new("EQV-ACC-01", "Rôles de lecture/écriture des instructions, blocs et éléments non spécifiés", ItemStatus.Undetermined, null,
                "l'analyse des accès est PARTIELLE : " + string.Join(", ", acc.Unspecified.Select(u => $"{u.Element}×{u.Occurrences}"))));
        if (acc.UnresolvedReferences > 0)
            items.Add(new("EQV-REF-01", "Références non résolues rencontrées pendant l'analyse des accès", ItemStatus.Undetermined, null,
                $"{acc.UnresolvedReferences} référence(s) ; corriger le source ou le signaler (EX-CNV-05)"));
        var aliases = variables.Where(v => v.AliasFor is not null).Select(v => $"{v.Scope}/{v.Name}→{v.AliasFor}").ToList();
        if (aliases.Count > 0)
            items.Add(new("EQV-ALI-01", "Accès via alias non rattachés à leur variable cible", ItemStatus.Undetermined, null,
                "les accès faits par le nom d'un alias sont comptés sur l'alias, pas sur la cible : " + string.Join(", ", aliases.OrderBy(x => x, StringComparer.Ordinal))));
        var anomalies = ir.Diagnostics.Count(d => d.Severity == "ERREUR");
        if (anomalies > 0)
            items.Add(new("EQV-SRC-01", "Anomalies du source (erreurs de diagnostic de l'IR)", ItemStatus.Undetermined, null,
                $"{anomalies} erreur(s) de diagnostic : à examiner séparément ; la fidélité au source ne vaut pas conformité au procédé (EX-EQV-04)"));
        var incomplete = ir.Programs.SelectMany(p => p.Routines).Concat(ir.Aois.SelectMany(a => a.Routines)).Where(r => r.Status != "ANALYSEE").ToList();
        if (incomplete.Count > 0)
            items.Add(new("EQV-COV-01", "Routines non entièrement analysées", ItemStatus.Undetermined, null,
                string.Join(", ", incomplete.Select(r => $"{r.Name} ({r.Language}, {r.Status})").OrderBy(x => x, StringComparer.Ordinal))));
        items = items.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();

        var contract = new EquivalenceContract(Version, StatusDraft, ReviewPending, identity, variables, tasks, acc.Unspecified,
            acc.UnresolvedReferences, acc.Unspecified.Count > 0 || acc.UnresolvedReferences > 0 || incomplete.Count > 0 || ir.Diagnostics.Any(d => d.Severity == "ERREUR"), items, UnconditionalVerdictAllowed: items.All(i => i.Status == ItemStatus.Derived), Hash: null, Approval: null);
        return contract with { Hash = ComputeHash(contract) };
    }

    /// <summary>Empreinte SHA-256 du contenu canonique (hors Hash et Approval).</summary>
    public static string ComputeHash(EquivalenceContract c)
    {
        var canonical = JsonSerializer.Serialize(c with { Hash = null, Approval = null }, ImportWriter.Json);
        return Sha256File.Of(Encoding.UTF8.GetBytes(canonical));
    }

    public static bool VerifyHash(EquivalenceContract c) => c.Hash is not null && string.Equals(c.Hash, ComputeHash(c), StringComparison.Ordinal);
}
