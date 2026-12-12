using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Core.Exec;
using Mgr.Core.Gen;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// Interpréteur de référence ST sur l'IR (porté depuis l'autre branche, J3). Les valeurs attendues sont reprises à l'identique
/// de l'interpréteur d'origine (R-03 : aucune attente modifiée pour faire passer un test). Le moteur n'est PAS qualifié.
/// </summary>
[Trait("Exigence", "EX-EQV-05")]
[Trait("Exigence", "R-08")]
public class IrInterpreterTests
{
    private const string Udt =
        "<DataTypes><DataType Name=\"UDT_Moteur\" Family=\"NoFamily\" Class=\"User\"><Members>" +
        "<Member Name=\"ZZZZZZZZZZUDT_Moteur0\" DataType=\"SINT\" Dimension=\"0\" Radix=\"Decimal\" Hidden=\"true\" ExternalAccess=\"Read/Write\"/>" +
        "<Member Name=\"Running\" DataType=\"BIT\" Dimension=\"0\" Radix=\"Decimal\" Hidden=\"false\" Target=\"ZZZZZZZZZZUDT_Moteur0\" BitNumber=\"0\" ExternalAccess=\"Read/Write\"/>" +
        "<Member Name=\"Cpt\" DataType=\"DINT\" Dimension=\"0\" Radix=\"Decimal\" Hidden=\"false\" ExternalAccess=\"Read/Write\"/>" +
        "</Members></DataType></DataTypes>";

    private static ImportOutcome Import(string tags, string st)
    {
        var sb = new StringBuilder();
        string[] lines = st.Split('\n');
        for (int i = 0; i < lines.Length; i++) sb.Append($"<Line Number=\"{i}\"><![CDATA[{lines[i]}]]></Line>\n");
        byte[] bytes = TestData.L5x(Udt + $"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>\n{sb}</STContent></Routine></Routines></Program></Programs>");
        return new ImportService([new LogixL5xAdapter()]).Import(bytes, "t.L5X");
    }

    private static IReadOnlyList<IrStmt> Body(string tags, string st) => Import(tags, st).Ir.Programs.Single().Routines.Single().Body!;

    private static ExecutionResult Run(IrInterpreter it, string tags, string st) => it.Run(Body(tags, st));

    private static string Tag(string n, string t, string d = "") => TestData.Tag(n, t, d);
    private static long Int(IrInterpreter it, string key) => ((IntValue)it.State.Get(key)!).V;
    private static bool Bool(IrInterpreter it, string key) => ((BoolValue)it.State.Get(key)!).V;

    [Fact]
    public void Plusieurs_balayages_etat_persistant_membres_UDT()
    {
        string tags = Tag("StartCmd", "BOOL") + Tag("Counter", "DINT") + Tag("Motor1", "UDT_Moteur");
        var body = Body(tags, "IF StartCmd THEN Counter := Counter + 1; Motor1.Running := TRUE; Motor1.Cpt := Motor1.Cpt + 2; END_IF;");
        var it = new IrInterpreter();
        it.State.Set("StartCmd", new BoolValue(true));

        var r1 = it.Run(body);
        Assert.Equal(RunStatus.Completed, r1.Status);
        Assert.Equal(1, Int(it, "Counter"));
        Assert.True(Bool(it, "Motor1.Running"));
        Assert.Contains("LECTURE_NON_INITIALISEE:Counter", r1.Assumptions);

        var r2 = it.Run(body);
        Assert.Equal(2, Int(it, "Counter"));
        Assert.Equal(4, Int(it, "Motor1.Cpt"));
        Assert.DoesNotContain("LECTURE_NON_INITIALISEE:Counter", r2.Assumptions);

        it.State.Set("StartCmd", new BoolValue(false));
        it.Run(body);
        Assert.Equal(2, Int(it, "Counter"));
    }

    [Fact]
    public void Depassement_dint_arrete_l_execution_sans_deviner()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("x", "DINT") + Tag("y", "DINT"), "x := 2147483647; y := x + 1;");
        Assert.Equal(RunStatus.Unsupported, r.Status);
        Assert.Contains("Dépassement", r.Message);
        Assert.Equal(2147483647L, Int(it, "x"));
        Assert.Null(it.State.Get("y"));
        Assert.NotNull(r.Pos);
    }

    [Fact]
    public void Conversion_real_vers_entier_arrondi_vers_le_pair()
    {
        var it = new IrInterpreter();
        var res = Run(it, Tag("a", "DINT") + Tag("b", "DINT") + Tag("c", "DINT") + Tag("r", "REAL"), "a := 2.5; b := 3.5; c := -2.5; r := 3 * 1.5;");
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(2, Int(it, "a"));
        Assert.Equal(4, Int(it, "b"));
        Assert.Equal(-2, Int(it, "c"));
        Assert.Equal(4.5f, ((RealValue)it.State.Get("r")!).V);
    }

    [Fact]
    public void Troncature_vers_sint_et_int()
    {
        // 16#0001_0081 (65 665) -> INT 16#0081 (129), SINT 16#81 (-127).
        var it = new IrInterpreter();
        var r = Run(it, Tag("s", "SINT") + Tag("i", "INT"), "s := 65665; i := 65665;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(-127, Int(it, "s"));
        Assert.Equal(129, Int(it, "i"));
        Assert.Contains("TRONCATURE_ENTIER_A_L_AFFECTATION", r.Assumptions);
    }

    [Fact]
    public void Logique_booleenne_et_hypothese_sans_court_circuit()
    {
        var it = new IrInterpreter();
        it.State.Set("a", new IntValue("DINT", 5));
        it.State.Set("b", new BoolValue(false));
        var r = Run(it, Tag("a", "DINT") + Tag("b", "BOOL") + Tag("r", "BOOL"), "IF a > 3 AND NOT b THEN r := TRUE; END_IF;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.True(Bool(it, "r"));
        Assert.Contains("EVALUATION_DES_DEUX_OPERANDES_SANS_COURT_CIRCUIT", r.Assumptions);
    }

    [Fact]
    public void Boucle_for_pas_positif_pas_negatif_et_valeur_finale()
    {
        string tags = Tag("s", "DINT") + Tag("i", "DINT");
        var it = new IrInterpreter();
        Run(it, tags, "s := 0; FOR i := 1 TO 10 DO s := s + i; END_FOR;");
        Assert.Equal(55, Int(it, "s"));
        Assert.Equal(11, Int(it, "i"));
        Run(it, tags, "s := 0; FOR i := 1 TO 10 BY 2 DO s := s + i; END_FOR;");
        Assert.Equal(25, Int(it, "s"));
        var r = Run(it, tags, "s := 0; FOR i := 3 TO 1 BY -1 DO s := s * 10 + i; END_FOR;");
        Assert.Equal(321, Int(it, "s"));
        Assert.Contains("FOR_VALEUR_FINALE_DU_COMPTEUR_NON_VERIFIEE", r.Assumptions);
    }

    [Fact]
    public void Exit_quitte_la_boucle_et_conserve_le_compteur()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("s", "DINT") + Tag("i", "DINT"), "s := 0; FOR i := 1 TO 10 DO IF i = 4 THEN EXIT; END_IF; s := s + i; END_FOR;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(6, Int(it, "s"));
        Assert.Equal(4, Int(it, "i"));
    }

    [Fact]
    public void Exit_hors_boucle_et_return()
    {
        var it = new IrInterpreter();
        Assert.Equal(RunStatus.Unsupported, Run(it, Tag("x", "DINT"), "EXIT;").Status);
        var r = Run(it, Tag("x", "DINT"), "x := 1; RETURN; x := 2;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(1, Int(it, "x"));
    }

    [Fact]
    public void While_et_repeat_until()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("n", "DINT"), "n := 5; WHILE n > 0 DO n := n - 1; END_WHILE; REPEAT n := n + 2; UNTIL n >= 5 END_REPEAT;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(6, Int(it, "n"));
    }

    [Fact]
    public void Case_listes_intervalles_negatifs_et_else()
    {
        const string st = "CASE n OF 1: r := 10; 2,3: r := 20; 4..6: r := 30; -3..-1: r := 40; 16#10: r := 50; ELSE r := 99; END_CASE;";
        foreach ((long n, long expected) in new[] { (1L, 10L), (3L, 20L), (5L, 30L), (-2L, 40L), (16L, 50L), (9L, 99L) })
        {
            var it = new IrInterpreter();
            it.State.Set("n", new IntValue("DINT", n));
            var res = Run(it, Tag("n", "DINT") + Tag("r", "DINT"), st);
            Assert.Equal(RunStatus.Completed, res.Status);
            Assert.Equal(expected, Int(it, "r"));
        }
    }

    [Fact]
    public void Case_etiquette_non_litterale_est_non_prise_en_charge()
    {
        var it = new IrInterpreter();
        it.State.Set("n", new IntValue("DINT", 1));
        var r = Run(it, Tag("n", "DINT") + Tag("k", "DINT") + Tag("r", "DINT"), "CASE n OF k: r := 1; END_CASE;");
        Assert.Equal(RunStatus.Unsupported, r.Status);
    }

    [Fact]
    public void Tableaux_et_acces_aux_bits()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("Arr", "DINT", "3") + Tag("i", "DINT") + Tag("w", "DINT"), "i := 2; Arr[1] := 7; Arr[i] := Arr[1] + 1; w.0 := TRUE; w.3 := TRUE;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(7, Int(it, "Arr[1]"));
        Assert.Equal(8, Int(it, "Arr[2]"));
        Assert.Equal(9, Int(it, "w"));
    }

    [Fact]
    public void Tableau_a_deux_dimensions_et_indexation_partielle()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("M", "DINT", "2 3"), "M[1,2] := 5;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(5, Int(it, "M[1,2]"));
        Assert.Equal(RunStatus.Fault, Run(it, Tag("M", "DINT", "2 3"), "M[2,0] := 1;").Status);
    }

    [Fact]
    public void Index_hors_limites_est_une_faute()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("Arr", "DINT", "3"), "Arr[3] := 1;");
        Assert.Equal(RunStatus.Fault, r.Status);
        Assert.Contains("Index hors limites", r.Message);
        Assert.NotNull(r.Pos);
    }

    [Fact]
    public void Boucle_infinie_arretee_par_la_limite_d_etapes()
    {
        var it = new IrInterpreter(1000);
        var r = Run(it, Tag("x", "DINT"), "WHILE TRUE DO x := 1; END_WHILE;");
        Assert.Equal(RunStatus.Fault, r.Status);
        Assert.Contains("Boucle trop longue", r.Message);
        Assert.Equal(1001, r.Steps);
    }

    [Fact]
    public void Instruction_non_modelisee_ou_non_analysee_arrete_l_execution()
    {
        string tags = Tag("MyTimer", "FBD_TIMER") + Tag("a", "DINT");
        var it = new IrInterpreter();
        var call = Run(it, tags, "TONR(MyTimer);");
        Assert.Equal(RunStatus.Unsupported, call.Status);
        Assert.Contains("TONR", call.Message);
        var bad = Run(it, tags, "a := ;");
        Assert.Equal(RunStatus.Unsupported, bad.Status);
        Assert.Contains("non analysée", bad.Message);
    }

    [Fact]
    public void Divisions_hypotheses_exercees_et_cas_non_etablis()
    {
        string tags = Tag("q", "DINT") + Tag("m", "DINT") + Tag("z", "REAL");
        var it = new IrInterpreter();
        var ok = Run(it, tags, "q := 7 / 2; m := 7 MOD 4;");
        Assert.Equal(RunStatus.Completed, ok.Status);
        Assert.Equal(3, Int(it, "q"));
        Assert.Equal(3, Int(it, "m"));
        Assert.Contains("DIVISION_ENTIERE_TRONQUEE_NON_VERIFIEE", ok.Assumptions);
        Assert.Contains("MOD_SIGNE_DU_DIVIDENDE_NON_VERIFIE", ok.Assumptions);
        Assert.Equal(RunStatus.Unsupported, Run(it, tags, "q := 7 / 0;").Status);
        Assert.Equal(RunStatus.Unsupported, Run(it, tags, "z := 1.0 / 0.0;").Status);
    }

    // ----- comportements propres à l'exécution sur IR (la résolution est faite par l'adaptateur) -----

    [Fact]
    public void Symbole_non_resolu_ou_type_non_modelise_ne_s_execute_pas()
    {
        var it = new IrInterpreter();
        var r = Run(it, Tag("a", "DINT"), "a := b + 1;");
        Assert.Equal(RunStatus.Unsupported, r.Status);
        Assert.Contains("non résolu", r.Message);
        Assert.Null(it.State.Get("a"));

        var s = Run(it, Tag("t", "STRING"), "t := 'x';");
        Assert.Equal(RunStatus.Unsupported, s.Status);
    }

    [Fact]
    public void Acces_bit_sur_type_non_entier_ou_bit_variable_non_pris_en_charge()
    {
        var it = new IrInterpreter();
        Assert.Equal(RunStatus.Unsupported, Run(it, Tag("r", "REAL") + Tag("b", "BOOL"), "b := r.1;").Status);
        Assert.Equal(RunStatus.Unsupported, Run(it, Tag("w", "DINT") + Tag("i", "DINT") + Tag("b", "BOOL"), "i := 1; b := w.[i];").Status);
    }

    [Fact]
    public void Affectation_entier_vers_bool_non_etablie_et_non_retentive_signalee()
    {
        var it = new IrInterpreter();
        Assert.Equal(RunStatus.Unsupported, Run(it, Tag("b", "BOOL"), "b := 1;").Status);
        var r = Run(it, Tag("x", "DINT"), "x [:=] 3;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(3, Int(it, "x"));
        Assert.Contains("AFFECTATION_NON_RETENTIVE_TRAITEE_COMME_AFFECTATION_SIMPLE", r.Assumptions);
    }

    [Fact]
    public void Routine_opaque_ou_non_ST_jamais_executee()
    {
        var it = new IrInterpreter();
        var opaque = new IrRoutine("R", "FBD", "OPAQUE", "langage non analysé", null);
        var r = it.Run(opaque);
        Assert.Equal(RunStatus.Unsupported, r.Status);
        Assert.Contains("non exécutable", r.Message);
    }

    [Fact]
    public void Cycle_et_etat_interne_aucune_instruction_de_bloc_n_est_simulee()
    {
        // Les blocs de temporisation/comptage (états internes, cycles) ne sont PAS modélisés : arrêt explicite, jamais de valeur devinée.
        var it = new IrInterpreter();
        var r = Run(it, Tag("T1", "TIMER"), "T1.PRE := 100; TONR(T1);");
        Assert.Equal(RunStatus.Unsupported, r.Status);
    }

    [Fact]
    public void Real_32_bits_precision_et_promotion_entiere()
    {
        var it = new IrInterpreter();
        // 16777217 n'est pas représentable en float32 : arrondi IEEE signalé comme hypothèse.
        var r = Run(it, Tag("f", "REAL"), "f := 16777217;");
        Assert.Equal(RunStatus.Completed, r.Status);
        Assert.Equal(16777216f, ((RealValue)it.State.Get("f")!).V);
        Assert.Contains("ENTIER_VERS_REEL_ARRONDI_IEEE_NON_VERIFIE", r.Assumptions);

        var p = Run(it, Tag("a", "SINT") + Tag("b", "SINT") + Tag("c", "SINT"), "a := 100; b := 100; c := a + b;");
        Assert.Equal(RunStatus.Completed, p.Status);
        Assert.Equal(-56, Int(it, "c")); // 200 promu en DINT puis tronqué à l'affectation (hypothèses signalées)
        Assert.Contains("PROMOTION_ENTIERS_VERS_DINT", p.Assumptions);
        Assert.Contains("TRONCATURE_ENTIER_A_L_AFFECTATION", p.Assumptions);
    }
}
