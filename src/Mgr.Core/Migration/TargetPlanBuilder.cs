using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Migration;

public static class TargetPlanBuilder
{
    public static TargetPlan Build(ImportOutcome outcome, string targetProfile, Func<string, IReadOnlyList<string>> sourceReferences)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetProfile);
        ArgumentNullException.ThrowIfNull(sourceReferences);

        var ir = outcome.Ir;
        var scan = new StCallScan(sourceReferences);
        var programs = ir.Programs.Select(p => new SourceProgram(p.Name, p.MainRoutine, p.Variables,
            scan.Routines("Program:" + p.Name, p.Routines))).ToList();
        var aois = ir.Aois.Select(a => new SourceAoi(a.Name, a.Revision, a.Parameters, a.Locals,
            scan.Routines("AOI:" + a.Name, a.Routines))).ToList();
        var declarations = new SourceDeclarations(ir.IrVersion, ir.SourceFamily, ir.Controller, ir.ProcessorType,
            ir.SoftwareRevision, ir.Types, ir.Globals, programs, aois, ir.Tasks, ir.Redundancy);
        return new TargetPlan(outcome.Source, targetProfile, declarations, scan.Calls, scan.Issues,
            ir.Diagnostics, outcome.Inventory);
    }

    private sealed class StCallScan(Func<string, IReadOnlyList<string>> references)
    {
        public List<StCallOccurrence> Calls { get; } = [];
        public List<PlanIssue> Issues { get; } = [];

        public IReadOnlyList<SourceRoutine> Routines(string container, IReadOnlyList<IrRoutine> routines)
        {
            foreach (var r in routines)
            {
                if (r.Language != "ST")
                    Issues.Add(new("PLAN-LANG", $"Le relevé des appels couvre seulement les routines ST (langage source : {r.Language}).", container, r.Name));
                else if (r.Status == "OPAQUE" || r.Body is null)
                    Issues.Add(new("PLAN-OPAQUE", r.Reason ?? "Corps ST indisponible.", container, r.Name));
                else
                {
                    if (r.Status != "ANALYSEE")
                        Issues.Add(new("PLAN-PARTIEL", r.Reason ?? "Analyse source incomplète.", container, r.Name));
                    Statements(r.Body);
                }
            }
            return routines.Select(r => new SourceRoutine(r.Name, r.Language, r.Status, r.Reason)).ToList();
        }

        private void Issue(string code, string reason, SrcRef src, string? text = null) =>
            Issues.Add(new(code, reason, src.Container, src.Routine, src, text));

        private void Statements(IReadOnlyList<IrStmt> statements)
        {
            foreach (var statement in statements)
            {
                switch (statement)
                {
                    case IrAssign assign:
                        Expression(assign.Target);
                        Expression(assign.Value);
                        break;
                    case IrCallStmt call:
                        Expression(call.Call);
                        break;
                    case IrIf conditional:
                        foreach (var b in conditional.Branches)
                        {
                            Expression(b.Condition);
                            Statements(b.Body);
                        }
                        if (conditional.Else is not null) Statements(conditional.Else);
                        break;
                    case IrCase selection:
                        Expression(selection.Selector);
                        foreach (var b in selection.Branches) Statements(b.Body);
                        if (selection.Else is not null) Statements(selection.Else);
                        break;
                    case IrFor loop:
                        Expression(loop.Variable);
                        Expression(loop.From);
                        Expression(loop.To);
                        if (loop.By is not null) Expression(loop.By);
                        Statements(loop.Body);
                        break;
                    case IrWhile loop:
                        Expression(loop.Condition);
                        Statements(loop.Body);
                        break;
                    case IrRepeat loop:
                        Statements(loop.Body);
                        Expression(loop.Until);
                        break;
                    case IrUnknownStmt unknown:
                        Issue("PLAN-INCONNU", unknown.Reason, unknown.Src, unknown.Text);
                        break;
                    case IrExit or IrReturn:
                        break;
                    default:
                        Issue("PLAN-INCONNU", $"Instruction IR non parcourue : {statement.GetType().Name}", statement.Src);
                        break;
                }
            }
        }

        private void Expression(IrExpr expr)
        {
            switch (expr)
            {
                case IrCall call:
                    var refs = call.CalleeKind == "INSTRUCTION" ? references(call.Callee) : [];
                    Calls.Add(new(call.Src, call.Callee, call.CalleeKind, refs));
                    foreach (var arg in call.Args) Expression(arg);
                    break;
                case IrMember member:
                    Expression(member.Target);
                    break;
                case IrBit bit:
                    Expression(bit.Target);
                    break;
                case IrBitVar bit:
                    Expression(bit.Target);
                    Expression(bit.Index);
                    break;
                case IrIndex index:
                    Expression(index.Target);
                    foreach (var i in index.Indices) Expression(i);
                    break;
                case IrUnary unary:
                    Expression(unary.Operand);
                    break;
                case IrBinary binary:
                    Expression(binary.Left);
                    Expression(binary.Right);
                    break;
                case IrLiteral or IrVarRef or IrOmitted:
                    break;
                default:
                    Issue("PLAN-INCONNU", $"Expression IR non parcourue : {expr.GetType().Name}", expr.Src);
                    break;
            }
        }
    }
}
