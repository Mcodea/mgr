using System.Text;
using Mgr.Core.Exec;
using Mgr.Core.Ir;
using Mgr.Core.St;

namespace Mgr.Core.Tests;

public class StInterpreterTests
{
    private static string SamplePath => Path.Combine(AppContext.BaseDirectory, "corpus", "demo_st.L5X");

    private static string Tag(string name, string type, string? dims = null) =>
        $"<Tag Name=\"{name}\" TagType=\"Base\" DataType=\"{type}\"" + (dims is null ? "" : $" Dimensions=\"{dims}\"") + "/>";

    private static StInterpreter Make(string controllerTags, int maxSteps = 100_000)
    {
        string xml =
            "<RSLogixProject><Controller Name=\"C\">" +
            "<Tags>" + controllerTags + "</Tags>" +
            "<Programs><Program Name=\"P\"><Routines><Routine Name=\"R\" Type=\"ST\"><STContent/></Routine></Routines></Program></Programs>" +
            "</Controller></RSLogixProject>";
        Inventory inv = L5xImporter.Import(new MemoryStream(Encoding.UTF8.GetBytes(xml))).Inventory;
        SymbolScope scope = SymbolScope.ForRoutine(inv, inv.Programs[0].Routines[0]);
        return new StInterpreter(scope, maxSteps);
    }

    private static ExecutionResult Run(StInterpreter it, string st) => it.Run(StParser.ParseText(st).Statements);

    private static long Int(StInterpreter it, string key) => ((IntValue)it.State.Get(key)!).V;

    private static bool Bool(StInterpreter it, string key) => ((BoolValue)it.State.Get(key)!).V;

    [Fact]
    public void Echantillon_plusieurs_balayages_etat_persistant()
    {
        using var fs = File.OpenRead(SamplePath);
        Inventory inv = L5xImporter.Import(fs).Inventory;
        RoutineInfo main = inv.Programs[0].Routines.Single(r => r.Name == "MainRoutine");
        var it = new StInterpreter(SymbolScope.ForRoutine(inv, main));
        IReadOnlyList<Stmt> program = StParser.Parse(main.StLines!).Statements;

        it.State.Set("StartCmd", new BoolValue(true));

        ExecutionResult r1 = it.Run(program);
        Assert.Equal(RunStatus.Completed, r1.Status);
        Assert.Equal(1, Int(it, "Counter"));
        Assert.True(Bool(it, "Motor1.Running"));
        Assert.Contains("LECTURE_NON_INITIALISEE:Counter", r1.Assumptions); // valeur initiale non fournie : zéro par défaut, signalé

        ExecutionResult r2 = it.Run(program);
        Assert.Equal(2, Int(it, "Counter"));
        Assert.DoesNotContain("LECTURE_NON_INITIALISEE:Counter", r2.Assumptions);

        it.State.Set("StartCmd", new BoolValue(false));
        it.Run(program);
        Assert.Equal(2, Int(it, "Counter"));
    }

    [Fact]
    public void Depassement_dint_arrete_l_execution_sans_deviner()
    {
        StInterpreter it = Make(Tag("x", "DINT") + Tag("y", "DINT"));
        ExecutionResult r = Run(it, "x := 2147483647; y := x + 1;");
        Assert.Equal(RunStatus.Unsupported, r.Status);
        Assert.Contains("Dépassement", r.Message);
        Assert.Equal(2147483647L, Int(it, "x"));
        Assert.Null(it.State.Get("y"));
    }

    [Fact]
    public void Conversion_real_vers_entier_arrondi_vers_le_pair()
    {
        StInterpreter it = Make(Tag("a", "DINT") + Tag("b", "DINT") + Tag("c", "DINT") + Tag("r", "REAL"));
        ExecutionResult res = Run(it, "a := 2.5; b := 3.5; c := -2.5; r := 3 * 1.5;");
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(2, Int(it, "a"));
        Assert.Equal(4, Int(it, "b"));
        Assert.Equal(-2, Int(it, "c"));
        Assert.Equal(4.5f, ((RealValue)it.State.Get("r")!).V);
    }

    [Fact]
    public void Troncature_vers_sint_et_int_comme_dans_la_documentation()
    {
        // Exemple de la documentation Rockwell : 16#0001_0081 (65 665) -> INT 16#0081 (129), SINT 16#81 (-127).
        StInterpreter it = Make(Tag("s", "SINT") + Tag("i", "INT"));
        ExecutionResult r = Run(it, "s := 65665; i := 65665;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(-127, Int(it, "s"));
        Assert.Equal(129, Int(it, "i"));
        Assert.Contains("TRONCATURE_ENTIER_A_L_AFFECTATION", r.Assumptions);
    }

    [Fact]
    public void Logique_booleenne_et_hypothese_sans_court_circuit()
    {
        StInterpreter it = Make(Tag("a", "DINT") + Tag("b", "BOOL") + Tag("r", "BOOL"));
        it.State.Set("a", new IntValue("DINT", 5));
        it.State.Set("b", new BoolValue(false));
        ExecutionResult r = Run(it, "IF a > 3 AND NOT b THEN r := TRUE; END_IF;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.True(Bool(it, "r"));
        Assert.Contains("EVALUATION_DES_DEUX_OPERANDES_SANS_COURT_CIRCUIT", r.Assumptions);
    }

    [Fact]
    public void Boucle_for_pas_positif_pas_negatif_et_valeur_finale()
    {
        StInterpreter it = Make(Tag("s", "DINT") + Tag("i", "DINT"));

        Run(it, "s := 0; FOR i := 1 TO 10 DO s := s + i; END_FOR;");
        Assert.Equal(55, Int(it, "s"));
        Assert.Equal(11, Int(it, "i"));

        Run(it, "s := 0; FOR i := 1 TO 10 BY 2 DO s := s + i; END_FOR;");
        Assert.Equal(25, Int(it, "s"));

        ExecutionResult r = Run(it, "s := 0; FOR i := 3 TO 1 BY -1 DO s := s * 10 + i; END_FOR;");
        Assert.Equal(321, Int(it, "s"));
        Assert.Contains("FOR_VALEUR_FINALE_DU_COMPTEUR_NON_VERIFIEE", r.Assumptions);
    }

    [Fact]
    public void Exit_quitte_la_boucle_et_conserve_le_compteur()
    {
        StInterpreter it = Make(Tag("s", "DINT") + Tag("i", "DINT"));
        ExecutionResult r = Run(it, "s := 0; FOR i := 1 TO 10 DO IF i = 4 THEN EXIT; END_IF; s := s + i; END_FOR;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(6, Int(it, "s"));
        Assert.Equal(4, Int(it, "i"));
    }

    [Fact]
    public void While_et_repeat_until()
    {
        StInterpreter it = Make(Tag("n", "DINT"));
        ExecutionResult r = Run(it, "n := 5; WHILE n > 0 DO n := n - 1; END_WHILE; REPEAT n := n + 2; UNTIL n >= 5 END_REPEAT;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(6, Int(it, "n"));
    }

    [Fact]
    public void Case_listes_intervalles_et_else()
    {
        const string st = "CASE n OF 1: r := 10; 2,3: r := 20; 4..6: r := 30; ELSE r := 99; END_CASE;";
        foreach ((long n, long expected) in new[] { (1L, 10L), (3L, 20L), (5L, 30L), (9L, 99L) })
        {
            StInterpreter it = Make(Tag("n", "DINT") + Tag("r", "DINT"));
            it.State.Set("n", new IntValue("DINT", n));
            ExecutionResult res = Run(it, st);
            Assert.Equal(RunStatus.Completed, res.Status);
            Assert.Equal(expected, Int(it, "r"));
        }
    }

    [Fact]
    public void Tableaux_et_acces_aux_bits()
    {
        StInterpreter it = Make(Tag("Arr", "DINT", "3") + Tag("i", "DINT") + Tag("w", "DINT"));
        ExecutionResult r = Run(it, "i := 2; Arr[1] := 7; Arr[i] := Arr[1] + 1; w.0 := TRUE; w.3 := TRUE;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(7, Int(it, "Arr[1]"));
        Assert.Equal(8, Int(it, "Arr[2]"));
        Assert.Equal(9, Int(it, "w")); // bits 0 et 3
    }

    [Fact]
    public void Index_hors_limites_est_une_faute()
    {
        StInterpreter it = Make(Tag("Arr", "DINT", "3"));
        ExecutionResult r = Run(it, "Arr[3] := 1;");
        Assert.Equal(RunStatus.Fault, r.Status);
        Assert.Contains("Index hors limites", r.Message);
        Assert.NotNull(r.Pos);
    }

    [Fact]
    public void Boucle_infinie_arretee_par_la_limite_d_etapes()
    {
        StInterpreter it = Make(Tag("x", "DINT"), maxSteps: 1000);
        ExecutionResult r = Run(it, "WHILE TRUE DO x := 1; END_WHILE;");
        Assert.Equal(RunStatus.Fault, r.Status);
        Assert.Contains("Boucle trop longue", r.Message);
    }

    [Fact]
    public void Instruction_non_modelisee_ou_non_analysee_arrete_l_execution()
    {
        StInterpreter it = Make(Tag("MyTimer", "FBD_TIMER") + Tag("a", "DINT"));

        ExecutionResult call = Run(it, "TONR(MyTimer);");
        Assert.Equal(RunStatus.Unsupported, call.Status);
        Assert.Contains("TONR", call.Message);

        ExecutionResult bad = Run(it, "a := ;");
        Assert.Equal(RunStatus.Unsupported, bad.Status);
        Assert.Contains("non analysée", bad.Message);
    }

    [Fact]
    public void Divisions_hypotheses_exercees_et_cas_non_etablis()
    {
        StInterpreter it = Make(Tag("q", "DINT") + Tag("m", "DINT") + Tag("z", "REAL"));

        ExecutionResult ok = Run(it, "q := 7 / 2; m := 7 MOD 4;");
        Assert.Equal(RunStatus.Completed, ok.Status);
        Assert.Equal(3, Int(it, "q"));
        Assert.Equal(3, Int(it, "m"));
        Assert.Contains("DIVISION_ENTIERE_TRONQUEE_NON_VERIFIEE", ok.Assumptions);
        Assert.Contains("MOD_SIGNE_DU_DIVIDENDE_NON_VERIFIE", ok.Assumptions);

        Assert.Equal(RunStatus.Unsupported, Run(it, "q := 7 / 0;").Status);
        Assert.Equal(RunStatus.Unsupported, Run(it, "z := 1.0 / 0.0;").Status);
    }
}
