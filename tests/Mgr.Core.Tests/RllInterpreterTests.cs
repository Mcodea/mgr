using Mgr.Adapters.Logix;
using Mgr.Core.Exec;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// Exécution ladder (XIC, XIO, OTE, OTL, OTU) sur l'IR ; actions d'exécution relues dans 1756-RM018B p. 83-89
/// (tableaux « Condition/State / Action Taken »). Le reste du ladder n'est pas modélisé (Unsupported).
/// </summary>
[Trait("Exigence", "EX-EQV-05")]
[Trait("Exigence", "R-08")]
public class RllInterpreterTests
{
    private static string Tag(string n, string t = "BOOL") => TestData.Tag(n, t);

    private static IrRoutine Routine(string tags, params string[] rungs)
    {
        var rs = string.Concat(rungs.Select((r, i) => $"<Rung Number=\"{i}\" Type=\"N\"><Text><![CDATA[{r}]]></Text></Rung>"));
        byte[] b = TestData.L5x($"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent>{rs}</RLLContent></Routine></Routines></Program></Programs>");
        return new ImportService([new LogixL5xAdapter()]).Import(b, "t.L5X").Ir.Programs.Single().Routines.Single();
    }

    private static bool B(IrInterpreter it, string k) => ((BoolValue)it.State.Get(k)!).V;
    private static void Set(IrInterpreter it, string k, bool v) => it.State.Set(k, new BoolValue(v));

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void Xic_xio_ote_table_de_verite(bool a, bool b, bool expected)
    {
        var r = Routine(Tag("a") + Tag("b") + Tag("o"), "XIC(a)XIO(b)OTE(o);");
        var it = new IrInterpreter();
        Set(it, "a", a); Set(it, "b", b);
        var res = it.Run(r);
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(expected, B(it, "o"));
    }

    [Fact]
    public void Ote_efface_le_bit_quand_le_rung_est_faux()
    {
        var r = Routine(Tag("a") + Tag("o"), "XIC(a)OTE(o);");
        var it = new IrInterpreter();
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "o"));
        Set(it, "a", false); it.Run(r);
        Assert.False(B(it, "o"));
    }

    [Fact]
    public void Otl_et_otu_ne_changent_rien_quand_le_rung_est_faux()
    {
        var r = Routine(Tag("a") + Tag("l") + Tag("u"), "XIC(a)OTL(l)OTU(u);");
        var it = new IrInterpreter();
        Set(it, "l", false); Set(it, "u", true); Set(it, "a", false);
        it.Run(r);
        Assert.False(B(it, "l")); Assert.True(B(it, "u"));
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "l")); Assert.False(B(it, "u"));
        Set(it, "a", false); it.Run(r); // verrouillage conservé
        Assert.True(B(it, "l"));
    }

    [Fact]
    public void Branches_en_parallele_ou_logique_et_hypothese_d_ordre()
    {
        var r = Routine(Tag("a") + Tag("b") + Tag("c") + Tag("o"), "[XIC(a),XIC(b)XIC(c)]OTE(o);");
        foreach ((bool a, bool b, bool c, bool exp) in new[] { (false, false, false, false), (true, false, false, true), (false, true, false, false), (false, true, true, true) })
        {
            var it = new IrInterpreter();
            Set(it, "a", a); Set(it, "b", b); Set(it, "c", c);
            var res = it.Run(r);
            Assert.Equal(exp, B(it, "o"));
            Assert.Contains("ORDRE_D_EXECUTION_DES_JAMBES_DE_BRANCHE_NON_VERIFIE", res.Assumptions);
        }
    }

    [Fact]
    public void Branche_apres_une_entree_fausse_herite_de_la_condition_du_rung()
    {
        var r = Routine(Tag("a") + Tag("b") + Tag("c") + Tag("o"), "XIC(a)[XIC(b),XIC(c)]OTE(o);");
        var it = new IrInterpreter();
        Set(it, "a", false); Set(it, "b", true); Set(it, "c", true);
        it.Run(r);
        Assert.False(B(it, "o"));
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "o"));
    }

    [Fact]
    public void Prescan_efface_ote_et_ne_touche_ni_otl_ni_otu_postscan_idem()
    {
        var r = Routine(Tag("a") + Tag("e") + Tag("l") + Tag("u"), "XIC(a)OTE(e)OTL(l)OTU(u);");
        foreach (var mode in new[] { ScanMode.Prescan, ScanMode.Postscan })
        {
            var it = new IrInterpreter();
            Set(it, "a", true); Set(it, "e", true); Set(it, "l", false); Set(it, "u", true);
            var res = it.Run(r, mode);
            Assert.Equal(RunStatus.Completed, res.Status);
            Assert.False(B(it, "e"));
            Assert.False(B(it, "l"));
            Assert.True(B(it, "u"));
        }
    }

    [Fact]
    public void Instruction_non_modelisee_inconnue_ou_rung_non_analyse_arrete_l_execution()
    {
        var it = new IrInterpreter();
        var ton = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)TONR(T,?,?);");
        Assert.Equal(RunStatus.Unsupported, it.Run(ton).Status);
        var mov = Routine(Tag("a") + TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT"), "XIC(a)CPT(y,x);");
        var res = it.Run(mov);
        Assert.Equal(RunStatus.Unsupported, res.Status);
        Assert.Contains("CPT", res.Message);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(Tag("a"), "XIC(a"), ScanMode.Normal).Status);
    }

    [Fact]
    public void Operande_non_booleen_ou_non_resolu_non_pris_en_charge()
    {
        var it = new IrInterpreter();
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("x", "DINT"), "XIC(x);")).Status);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine("", "XIC(ghost);")).Status);
    }

    [Fact]
    public void Prescan_non_modelise_hors_ladder()
    {
        var it = new IrInterpreter();
        var st = new IrRoutine("R", "ST", "ANALYSEE", null, []);
        Assert.Equal(RunStatus.Unsupported, it.Run(st, ScanMode.Prescan).Status);
    }

    // ----- compteurs : organigrammes RM018B (CTU p. 99-100, CTD p. 94-95), RES p. 105-106 -----

    private static long L(IrInterpreter it, string k) => ((IntValue)it.State.Get(k)!).V;
    private static void SetL(IrInterpreter it, string k, long v) => it.State.Set(k, new IntValue("DINT", v));

    [Fact]
    public void Ctu_compte_les_fronts_montants_et_positionne_dn()
    {
        var r = Routine(Tag("a") + TestData.Tag("C", "COUNTER"), "XIC(a)CTU(C,2,0);");
        var it = new IrInterpreter();
        SetL(it, "C.PRE", 2); SetL(it, "C.ACC", 0);
        Set(it, "a", true); it.Run(r);
        Assert.Equal(1, L(it, "C.ACC")); Assert.True(B(it, "C.CU")); Assert.False(B(it, "C.DN"));
        it.Run(r); // rung toujours vrai : pas de nouveau front
        Assert.Equal(1, L(it, "C.ACC"));
        Set(it, "a", false); it.Run(r);
        Assert.False(B(it, "C.CU")); Assert.Equal(1, L(it, "C.ACC"));
        Set(it, "a", true); var res = it.Run(r);
        Assert.Equal(2, L(it, "C.ACC")); Assert.True(B(it, "C.DN"));
        Assert.Contains("PRESET_ET_ACCUM_OPERANDES_IGNORES_VALEURS_DU_TAG_UTILISEES", res.Assumptions);
        Set(it, "a", false); it.Run(r);
        Assert.True(B(it, "C.DN")); // DN conservé tant que ACC >= PRE
    }

    [Fact]
    public void Ctu_prescan_positionne_cu_pour_eviter_l_increment_du_premier_balayage()
    {
        var r = Routine(Tag("a") + TestData.Tag("C", "COUNTER"), "XIC(a)CTU(C,5,0);");
        var it = new IrInterpreter();
        SetL(it, "C.PRE", 5); SetL(it, "C.ACC", 0); Set(it, "a", true);
        it.Run(r, ScanMode.Prescan);
        Assert.True(B(it, "C.CU"));
        it.Run(r);
        Assert.Equal(0, L(it, "C.ACC"));
    }

    [Fact]
    public void Ctd_decremente_sur_front_montant_dn_selon_acc_et_pre()
    {
        var r = Routine(Tag("a") + TestData.Tag("C", "COUNTER"), "XIC(a)CTD(C,0,0);");
        var it = new IrInterpreter();
        SetL(it, "C.PRE", 0); SetL(it, "C.ACC", 2); Set(it, "a", true);
        it.Run(r);
        Assert.Equal(1, L(it, "C.ACC")); Assert.True(B(it, "C.CD")); Assert.True(B(it, "C.DN")); // ACC(1) >= PRE(0)
        Set(it, "a", false); it.Run(r); Set(it, "a", true); it.Run(r);
        Assert.Equal(0, L(it, "C.ACC"));
        Set(it, "a", false); it.Run(r); Set(it, "a", true); it.Run(r);
        Assert.Equal(-1, L(it, "C.ACC")); Assert.False(B(it, "C.DN")); // ACC(-1) < PRE(0)
    }

    [Fact]
    public void Res_efface_acc_et_bits_seulement_si_le_rung_est_vrai()
    {
        var r = Routine(Tag("a") + TestData.Tag("C", "COUNTER"), "XIC(a)RES(C);");
        var it = new IrInterpreter();
        SetL(it, "C.ACC", 7); Set(it, "C.DN", true); Set(it, "C.CU", true);
        Set(it, "a", false); it.Run(r);
        Assert.Equal(7, L(it, "C.ACC"));
        Set(it, "a", true); var res = it.Run(r);
        Assert.Equal(0, L(it, "C.ACC")); Assert.False(B(it, "C.DN")); Assert.False(B(it, "C.CU"));
        Assert.Contains("RES_EFFACE_ACC_ET_TOUS_LES_BITS_D_ETAT_DE_LA_STRUCTURE", res.Assumptions);
    }

    [Fact]
    public void Depassement_de_acc_et_type_non_modelise_arretent_l_execution()
    {
        var it = new IrInterpreter();
        var r = Routine(Tag("a") + TestData.Tag("C", "COUNTER"), "XIC(a)CTU(C,5,0);");
        SetL(it, "C.PRE", 5); SetL(it, "C.ACC", int.MaxValue); Set(it, "a", true);
        var res = it.Run(r);
        Assert.Equal(RunStatus.Unsupported, res.Status);
        Assert.Contains("dépassement", res.Message);
        var t = Routine(Tag("a") + TestData.Tag("T", "CONTROL"), "XIC(a)RES(T);");
        Assert.Equal(RunStatus.Unsupported, it.Run(t).Status);
    }

    [Fact]
    public void Ov_ou_un_actif_inhibe_la_mise_a_jour_de_dn()
    {
        var r = Routine(Tag("a") + TestData.Tag("C", "COUNTER"), "XIC(a)CTU(C,1,0);");
        var it = new IrInterpreter();
        SetL(it, "C.PRE", 1); SetL(it, "C.ACC", 0); Set(it, "C.OV", true); Set(it, "C.DN", false); Set(it, "a", true);
        it.Run(r);
        Assert.Equal(1, L(it, "C.ACC"));
        Assert.False(B(it, "C.DN")); // ACC >= PRE mais OV actif : DN non touché

        var it2 = new IrInterpreter();
        SetL(it2, "C.PRE", 1); SetL(it2, "C.ACC", 0); Set(it2, "C.UN", true); Set(it2, "C.DN", false); Set(it2, "a", true);
        it2.Run(r);
        Assert.False(B(it2, "C.DN")); // UN actif : DN non touché non plus
    }

    // ----- TON : tableau d'exécution et organigramme RM018B p. 130-131 -----

    private static IrRoutine TonRoutine() => Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)TON(T,1000,0);");

    [Fact]
    public void Ton_accumule_le_temps_et_positionne_dn_a_la_valeur_de_consigne()
    {
        var r = TonRoutine();
        var it = new IrInterpreter();
        SetL(it, "T.PRE", 1000); SetL(it, "T.ACC", 0); Set(it, "a", true);
        foreach (var m in new[] { "EN", "TT", "DN" }) Set(it, "T." + m, false); // valeurs initiales du tag
        it.CurrentTimeMs = 100; it.Run(r);                     // premier balayage : EN, TT ; ACC inchangé
        Assert.True(B(it, "T.EN")); Assert.True(B(it, "T.TT")); Assert.False(B(it, "T.DN")); Assert.Equal(0, L(it, "T.ACC"));
        it.CurrentTimeMs = 500; it.Run(r);
        Assert.Equal(400, L(it, "T.ACC")); Assert.True(B(it, "T.TT"));
        it.CurrentTimeMs = 1100; var res = it.Run(r);
        Assert.Equal(1000, L(it, "T.ACC")); Assert.True(B(it, "T.DN")); Assert.False(B(it, "T.TT"));
        Assert.Contains("HORLOGE_FOURNIE_PAR_L_APPELANT_REPLI_69_MINUTES_NON_MODELISE", res.Assumptions);
        it.CurrentTimeMs = 5100; it.Run(r);                    // DN vrai : l'accumulation est suspendue
        Assert.Equal(1000, L(it, "T.ACC")); Assert.True(B(it, "T.DN")); Assert.False(B(it, "T.TT"));
    }

    [Fact]
    public void Ton_rung_faux_ou_prescan_efface_tout()
    {
        var r = TonRoutine();
        foreach (var scenario in new[] { "faux", "prescan", "postscan" })
        {
            var it = new IrInterpreter { CurrentTimeMs = 10 };
            SetL(it, "T.PRE", 1000); SetL(it, "T.ACC", 300);
            Set(it, "T.EN", true); Set(it, "T.TT", true); Set(it, "T.DN", true);
            Set(it, "a", scenario != "faux");
            it.Run(r, scenario == "prescan" ? ScanMode.Prescan : scenario == "postscan" ? ScanMode.Postscan : ScanMode.Normal);
            Assert.Equal(0, L(it, "T.ACC"));
            Assert.False(B(it, "T.EN")); Assert.False(B(it, "T.TT")); Assert.False(B(it, "T.DN"));
        }
    }

    [Fact]
    public void Ton_sans_horloge_ou_avec_valeur_negative_ou_timer_t()
    {
        var r = TonRoutine();
        var it = new IrInterpreter();
        SetL(it, "T.PRE", 10); Set(it, "a", true);
        Assert.Equal(RunStatus.Unsupported, it.Run(r).Status);        // pas d'horloge : jamais de temps inventé
        it.CurrentTimeMs = 0; SetL(it, "T.PRE", -1);
        var f = it.Run(r);
        Assert.Equal(RunStatus.Fault, f.Status); Assert.Contains("code 34", f.Message);
        var t = Routine(Tag("a") + TestData.Tag("T", "TIMER_T"), "XIC(a)TON(T,0,0);");
        Assert.Equal(RunStatus.Unsupported, it.Run(t).Status);
    }

    [Fact]
    public void Ton_acc_negatif_faute_et_depassement_sature_a_la_valeur_maximale()
    {
        var r = TonRoutine();
        var it = new IrInterpreter { CurrentTimeMs = 0 };
        SetL(it, "T.PRE", 10); SetL(it, "T.ACC", -5); Set(it, "a", true);
        Assert.Equal(RunStatus.Fault, it.Run(r).Status);

        var o = new IrInterpreter { CurrentTimeMs = 0 };
        SetL(o, "T.PRE", int.MaxValue); SetL(o, "T.ACC", int.MaxValue - 5); Set(o, "a", true);
        foreach (var m in new[] { "TT", "DN" }) Set(o, "T." + m, false);
        Set(o, "T.EN", true); o.State.Set("T.#last_time", new IntValue("LINT", 0));
        o.CurrentTimeMs = 100; o.Run(r);
        Assert.Equal(int.MaxValue, L(o, "T.ACC")); Assert.True(B(o, "T.DN")); Assert.False(B(o, "T.TT"));
    }

    // ----- TOF (RM018B p. 121-122) et RTO (p. 110-111) -----

    private static void Init(IrInterpreter it, long pre, long acc, bool en, bool tt, bool dn)
    {
        SetL(it, "T.PRE", pre); SetL(it, "T.ACC", acc);
        Set(it, "T.EN", en); Set(it, "T.TT", tt); Set(it, "T.DN", dn);
    }

    [Fact]
    public void Tof_rung_vrai_positionne_en_et_dn_puis_rung_faux_temporise_le_retour()
    {
        var r = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)TOF(T,1000,0);");
        var it = new IrInterpreter { CurrentTimeMs = 100 };
        Init(it, 1000, 0, false, false, false);
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "T.EN")); Assert.True(B(it, "T.DN")); Assert.False(B(it, "T.TT")); Assert.Equal(0, L(it, "T.ACC"));

        Set(it, "a", false); it.CurrentTimeMs = 200; it.Run(r);      // 1er balayage faux : amorce last_time
        Assert.False(B(it, "T.EN")); Assert.True(B(it, "T.TT")); Assert.True(B(it, "T.DN")); Assert.Equal(0, L(it, "T.ACC"));
        it.CurrentTimeMs = 700; it.Run(r);
        Assert.Equal(500, L(it, "T.ACC")); Assert.True(B(it, "T.DN"));
        it.CurrentTimeMs = 1200; var res = it.Run(r);
        Assert.Equal(1000, L(it, "T.ACC")); Assert.False(B(it, "T.DN")); Assert.False(B(it, "T.TT"));
        Assert.Contains("HORLOGE_FOURNIE_PAR_L_APPELANT_REPLI_69_MINUTES_NON_MODELISE", res.Assumptions);
        it.CurrentTimeMs = 9000; it.Run(r);                          // DN faux : accumulation interrompue
        Assert.Equal(1000, L(it, "T.ACC")); Assert.False(B(it, "T.TT"));
    }

    [Fact]
    public void Tof_rung_vrai_remet_acc_a_zero()
    {
        var r = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)TOF(T,1000,0);");
        var it = new IrInterpreter();
        Init(it, 1000, 640, false, true, false); Set(it, "a", true);
        it.Run(r);
        Assert.Equal(0, L(it, "T.ACC")); Assert.True(B(it, "T.DN")); Assert.True(B(it, "T.EN")); Assert.False(B(it, "T.TT"));
    }

    [Fact]
    public void Tof_prescan_et_postscan_acc_egal_pre()
    {
        var r = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)TOF(T,1000,0);");
        foreach (var mode in new[] { ScanMode.Prescan, ScanMode.Postscan })
        {
            var it = new IrInterpreter();
            Init(it, 1000, 3, true, true, true); Set(it, "a", true);
            it.Run(r, mode);
            Assert.Equal(1000, L(it, "T.ACC")); Assert.False(B(it, "T.EN")); Assert.False(B(it, "T.TT")); Assert.False(B(it, "T.DN"));
        }
    }

    [Fact]
    public void Rto_conserve_acc_et_dn_quand_le_rung_est_faux_et_reprend()
    {
        var r = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)RTO(T,1000,0);");
        var it = new IrInterpreter { CurrentTimeMs = 0 };
        Init(it, 1000, 0, false, false, false);
        Set(it, "a", true); it.Run(r);
        it.CurrentTimeMs = 300; it.Run(r);
        Assert.Equal(300, L(it, "T.ACC"));
        Set(it, "a", false); it.CurrentTimeMs = 400; it.Run(r);
        Assert.Equal(300, L(it, "T.ACC")); Assert.False(B(it, "T.EN")); Assert.False(B(it, "T.TT"));
        Set(it, "a", true); it.CurrentTimeMs = 5000; it.Run(r);      // reprise : amorce last_time, ACC inchangé
        Assert.Equal(300, L(it, "T.ACC"));
        it.CurrentTimeMs = 5700; it.Run(r);
        Assert.Equal(1000, L(it, "T.ACC")); Assert.True(B(it, "T.DN"));
        Set(it, "a", false); it.Run(r);
        Assert.True(B(it, "T.DN")); Assert.Equal(1000, L(it, "T.ACC")); // RES seule remet à zéro
    }

    [Fact]
    public void Rto_prescan_efface_en_tt_seulement_postscan_sans_action()
    {
        var r = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)RTO(T,1000,0);");
        var pre = new IrInterpreter();
        Init(pre, 1000, 300, true, true, true); Set(pre, "a", true);
        pre.Run(r, ScanMode.Prescan);
        Assert.False(B(pre, "T.EN")); Assert.False(B(pre, "T.TT")); Assert.True(B(pre, "T.DN")); Assert.Equal(300, L(pre, "T.ACC"));
        var post = new IrInterpreter();
        Init(post, 1000, 300, true, true, true); Set(post, "a", true);
        post.Run(r, ScanMode.Postscan);
        Assert.True(B(post, "T.EN")); Assert.True(B(post, "T.TT"));
    }

    // ----- comparaisons ladder (RM018B p. 309 et suivantes) -----

    [Theory]
    [InlineData("EQ", 3, 3, true)] [InlineData("EQ", 3, 4, false)]
    [InlineData("NE", 3, 4, true)] [InlineData("NE", 3, 3, false)]
    [InlineData("GT", 4, 3, true)] [InlineData("GT", 3, 3, false)]
    [InlineData("GE", 3, 3, true)] [InlineData("GE", 2, 3, false)]
    [InlineData("LT", 2, 3, true)] [InlineData("LT", 3, 3, false)]
    [InlineData("LE", 3, 3, true)] [InlineData("LE", 4, 3, false)]
    [InlineData("EQU", 3, 3, true)] [InlineData("GRT", 4, 3, true)] [InlineData("GEQ", 3, 3, true)] [InlineData("LEQ", 3, 3, true)] [InlineData("NEQ", 3, 4, true)]
    public void Comparaisons_entieres_et_anciens_mnemoniques(string op, long a, long b, bool expected)
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + Tag("o"), $"{op}(x,y)OTE(o);");
        var it = new IrInterpreter();
        SetL(it, "x", a); SetL(it, "y", b);
        Assert.Equal(RunStatus.Completed, it.Run(r).Status);
        Assert.Equal(expected, B(it, "o"));
    }

    [Fact]
    public void Comparaison_mixte_entier_reel_immediat_nan_et_rung_faux()
    {
        var it = new IrInterpreter();
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("f", "REAL") + Tag("o"), "EQ(x,f)OTE(o);");
        SetL(it, "x", 2); it.State.Set("f", new RealValue(2.0f)); it.Run(r);
        Assert.True(B(it, "o"));
        var imm = Routine(TestData.Tag("f", "REAL") + Tag("o"), "GT(f,1.5)OTE(o);");
        it.Run(imm);
        Assert.True(B(it, "o"));

        // NaN fourni par l'état : faux pour =, >, >=, <, <= et vrai pour <> (documenté).
        foreach ((string op, bool exp) in new[] { ("EQ", false), ("GT", false), ("GE", false), ("LT", false), ("LE", false), ("NE", true) })
        {
            var n = Routine(TestData.Tag("f", "REAL") + Tag("o"), $"{op}(f,f)OTE(o);");
            var itn = new IrInterpreter();
            itn.State.Set("f", new RealValue(float.NaN));
            Assert.Equal(RunStatus.Completed, itn.Run(n).Status);
            Assert.Equal(exp, B(itn, "o"));
        }

        var off = Routine(Tag("a") + TestData.Tag("x", "DINT") + Tag("o"), "XIC(a)EQ(x,x)OTE(o);");
        var it2 = new IrInterpreter(); Set(it2, "a", false); SetL(it2, "x", 1); it2.Run(off);
        Assert.False(B(it2, "o"));
    }

    [Fact]
    public void Comparaison_ambigue_LES_et_operande_booleen_non_executes()
    {
        var it = new IrInterpreter();
        var les = Routine(TestData.Tag("x", "DINT") + Tag("o"), "LES(x,1)OTE(o);");
        var res = it.Run(les);
        Assert.Equal(RunStatus.Unsupported, res.Status);
        Assert.Contains("ambigu", res.Message);
        var b = Routine(Tag("a") + Tag("o"), "EQ(a,a)OTE(o);");
        Assert.Equal(RunStatus.Unsupported, it.Run(b).Status);
    }

    // ----- MOV / MOVE (RM018B p. 468-469 et 780-781) -----

    [Theory]
    [InlineData("MOV")]
    [InlineData("MOVE")]
    public void Mov_copie_la_source_et_ne_touche_pas_la_destination_si_rung_faux(string op)
    {
        IrRoutine r;
        r = Routine(Tag("a") + TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT"), $"XIC(a){op}(x,y);");
        var it = new IrInterpreter();
        SetL(it, "x", 42); SetL(it, "y", 7); Set(it, "a", false);
        it.Run(r);
        Assert.Equal(7, L(it, "y"));
        Set(it, "a", true);
        var res = it.Run(r);
        Assert.Equal(42, L(it, "y")); Assert.Equal(42, L(it, "x"));
        Assert.Equal(op == "MOVE" ? "MOVE" : "MOV", ((IrRllInstr)Assert.IsType<IrRllInstr>(r.Rungs![0].Elements![1])).Name);
        Assert.Null(it.State.Get("S:V"));
        Assert.Contains("INDICATEURS_S_N_S_Z_S_C_ET_FAUTE_MINEURE_DE_DEPASSEMENT_NON_MODELISES", res.Assumptions);
    }

    [Fact]
    public void Mov_vers_destination_trop_petite_positionne_sv_et_tronque()
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("s", "SINT"), "MOV(x,s);");
        var it = new IrInterpreter();
        SetL(it, "x", 65665);
        var res = it.Run(r);
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(-127, ((IntValue)it.State.Get("s")!).V);
        Assert.True(B(it, "S:V"));
        Assert.Contains("TRONCATURE_ENTIER_A_L_AFFECTATION", res.Assumptions);
    }

    [Fact]
    public void Mov_dans_la_plage_ne_positionne_pas_sv()
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("s", "SINT"), "MOV(x,s);");
        var it = new IrInterpreter();
        SetL(it, "x", 65665); it.Run(r);
        Set(it, "S:V", false);
        SetL(it, "x", 100); it.Run(r);
        Assert.Equal(100, ((IntValue)it.State.Get("s")!).V);
        Assert.False(B(it, "S:V"));
    }

    [Fact]
    public void Mov_reel_vers_entier_arrondi_pair_immediat_et_hors_plage()
    {
        var it = new IrInterpreter();
        var r = Routine(TestData.Tag("d", "DINT"), "MOV(2.5,d);");
        it.Run(r);
        Assert.Equal(2, L(it, "d"));
        var big = Routine(TestData.Tag("d", "DINT"), "MOV(3000000000.0,d);");
        Assert.Equal(RunStatus.Unsupported, it.Run(big).Status);
    }

    // ----- ADD / SUB / MUL (RM018B p. 385, 406, 421 ; indicateurs p. 780-781) -----

    [Theory]
    [InlineData("ADD", 7, 5, 12)]
    [InlineData("SUB", 7, 5, 2)]
    [InlineData("MUL", 7, 5, 35)]
    [InlineData("SUB", 5, 7, -2)]
    public void Arithmetique_entiere_et_indicateurs_zero_negatif(string op, long a, long b, long expected)
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "DINT"), $"{op}(x,y,d);");
        var it = new IrInterpreter();
        SetL(it, "x", a); SetL(it, "y", b);
        var res = it.Run(r);
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(expected, L(it, "d"));
        Assert.False(B(it, "S:Z")); Assert.Equal(expected < 0, B(it, "S:N"));
        Assert.Null(it.State.Get("S:V"));
        Assert.Contains("INDICATEURS_S_C_EFFACEMENT_DE_S_V_ET_FAUTE_MINEURE_NON_MODELISES", res.Assumptions);
    }

    [Fact]
    public void Resultat_nul_positionne_sz_et_rung_faux_ne_fait_rien()
    {
        var r = Routine(Tag("a") + TestData.Tag("x", "DINT") + TestData.Tag("d", "DINT"), "XIC(a)SUB(x,x,d);");
        var it = new IrInterpreter();
        SetL(it, "x", 9); SetL(it, "d", 99); Set(it, "a", false);
        it.Run(r);
        Assert.Equal(99, L(it, "d")); Assert.Null(it.State.Get("S:Z"));
        Set(it, "a", true); it.Run(r);
        Assert.Equal(0, L(it, "d")); Assert.True(B(it, "S:Z")); Assert.False(B(it, "S:N"));
    }

    [Fact]
    public void Somme_de_sint_promue_puis_tronquee_a_la_destination_donne_sv()
    {
        // Exemple du manuel : un SINT qui passe de 127 à -128 génère un dépassement.
        var r = Routine(TestData.Tag("a", "SINT") + TestData.Tag("d", "SINT"), "ADD(a,1,d);");
        var it = new IrInterpreter();
        it.State.Set("a", new IntValue("SINT", 127));
        var res = it.Run(r);
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(-128, ((IntValue)it.State.Get("d")!).V);
        Assert.True(B(it, "S:V")); Assert.True(B(it, "S:N"));
        Assert.Contains("PROMOTION_ENTIERS_VERS_DINT", res.Assumptions);
    }

    [Fact]
    public void Sv_n_est_pas_repositionne_par_une_operation_dans_la_plage_et_indicateurs_reels()
    {
        var it = new IrInterpreter();
        var r = Routine(TestData.Tag("a", "SINT") + TestData.Tag("d", "SINT"), "ADD(a,1,d);");
        it.State.Set("a", new IntValue("SINT", 127)); it.Run(r);
        Set(it, "S:V", false);
        it.State.Set("a", new IntValue("SINT", 1)); it.Run(r);
        Assert.False(B(it, "S:V"));

        var f = Routine(TestData.Tag("f", "REAL") + TestData.Tag("d", "REAL"), "SUB(f,0.5,d);");
        it.State.Set("f", new RealValue(0.25f)); it.Run(f);
        Assert.True(B(it, "S:N")); Assert.False(B(it, "S:Z"));
        it.State.Set("f", new RealValue(0.5f)); it.Run(f);
        Assert.True(B(it, "S:Z")); Assert.False(B(it, "S:N"));
    }

    [Fact]
    public void Arithmetique_reelle_melange_et_cas_non_etablis()
    {
        var it = new IrInterpreter();
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("f", "REAL") + TestData.Tag("d", "REAL"), "MUL(x,f,d);");
        SetL(it, "x", 3); it.State.Set("f", new RealValue(1.5f)); it.Run(r);
        Assert.Equal(4.5f, ((RealValue)it.State.Get("d")!).V);
        // dépassement du type promu (DINT) : comportement non établi
        var o = Routine(TestData.Tag("x", "DINT") + TestData.Tag("d", "DINT"), "ADD(x,1,d);");
        SetL(it, "x", int.MaxValue);
        Assert.Equal(RunStatus.Unsupported, it.Run(o).Status);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(Tag("a") + Tag("b") + Tag("c"), "ADD(a,b,c);")).Status);
    }

    // ----- DIV (RM018B p. 395-399 et notes) -----

    [Theory]
    [InlineData(7, 2, 3)]
    [InlineData(-7, 2, -3)]
    [InlineData(6, 3, 2)]
    public void Div_entiere_tronquee(long a, long b, long expected)
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "DINT"), "DIV(x,y,d);");
        var it = new IrInterpreter();
        SetL(it, "x", a); SetL(it, "y", b);
        Assert.Equal(RunStatus.Completed, it.Run(r).Status);
        Assert.Equal(expected, L(it, "d"));
    }

    [Fact]
    public void Div_par_zero_entier_donne_source_a_et_reel_donne_plus_infini()
    {
        var it = new IrInterpreter();
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "DINT"), "DIV(x,y,d);");
        SetL(it, "x", 9); SetL(it, "y", 0);
        var res = it.Run(r);
        Assert.Equal(9, L(it, "d"));
        Assert.Contains("DIV_ENTIERE_PAR_ZERO_RESULTAT_EGAL_A_SOURCE_A", res.Assumptions);
        Assert.Contains("DIV_FAUTE_MINEURE_ET_S_V_PAR_ZERO_NON_MODELISES", res.Assumptions);

        var f = Routine(TestData.Tag("a", "REAL") + TestData.Tag("b", "REAL") + TestData.Tag("d", "REAL"), "DIV(a,b,d);");
        it.State.Set("a", new RealValue(-3f)); it.State.Set("b", new RealValue(0f));
        var rf = it.Run(f);
        Assert.Equal(float.PositiveInfinity, ((RealValue)it.State.Get("d")!).V);
        Assert.Contains("DIV_REELLE_PAR_ZERO_PLUS_INFINI_QUEL_QUE_SOIT_A", rf.Assumptions);
        Assert.False(B(it, "S:N"));
        it.State.Set("a", new RealValue(0f)); it.Run(f); // 0/0 : le manuel donne +infini sans distinction
        Assert.Equal(float.PositiveInfinity, ((RealValue)it.State.Get("d")!).V);
    }

    [Fact]
    public void Div_reelle_melange_et_cas_non_etablis()
    {
        var it = new IrInterpreter();
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("f", "REAL") + TestData.Tag("d", "REAL"), "DIV(x,f,d);");
        SetL(it, "x", 3); it.State.Set("f", new RealValue(2f)); it.Run(r);
        Assert.Equal(1.5f, ((RealValue)it.State.Get("d")!).V);
        var ir = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "REAL"), "DIV(x,y,d);");
        SetL(it, "y", 2);
        Assert.Equal(RunStatus.Unsupported, it.Run(ir).Status);
        var rung = Routine(Tag("a") + TestData.Tag("x", "DINT") + TestData.Tag("d", "DINT"), "XIC(a)DIV(x,x,d);");
        Set(it, "a", false); SetL(it, "d", 5); it.Run(rung);
        Assert.Equal(5, L(it, "d"));
        var big = Routine(TestData.Tag("x", "DINT") + TestData.Tag("d", "SINT"), "DIV(x,1,d);");
        SetL(it, "x", 300); it.Run(big);
        Assert.True(B(it, "S:V"));
    }

    // ----- NEG, ABS, CLR, MOD -----

    [Theory]
    [InlineData("NEG", 5, -5)]
    [InlineData("NEG", -5, 5)]
    [InlineData("NEG", 0, 0)]
    [InlineData("ABS", -7, 7)]
    [InlineData("ABS", 7, 7)]
    public void Neg_et_abs_entiers(string op, long x, long expected)
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("d", "DINT"), $"{op}(x,d);");
        var it = new IrInterpreter();
        SetL(it, "x", x);
        Assert.Equal(RunStatus.Completed, it.Run(r).Status);
        Assert.Equal(expected, L(it, "d"));
        Assert.Equal(expected == 0, B(it, "S:Z")); Assert.Equal(expected < 0, B(it, "S:N"));
    }

    [Fact]
    public void Neg_abs_reels_clr_et_depassements()
    {
        var it = new IrInterpreter();
        it.State.Set("f", new RealValue(2.5f));
        it.Run(Routine(TestData.Tag("f", "REAL") + TestData.Tag("d", "REAL"), "NEG(f,d);"));
        Assert.Equal(-2.5f, ((RealValue)it.State.Get("d")!).V);
        it.Run(Routine(TestData.Tag("d", "REAL"), "ABS(d,d);"));
        Assert.Equal(2.5f, ((RealValue)it.State.Get("d")!).V);
        SetL(it, "k", 99);
        it.Run(Routine(TestData.Tag("k", "DINT"), "CLR(k);"));
        Assert.Equal(0, L(it, "k")); Assert.True(B(it, "S:Z"));
        SetL(it, "m", int.MinValue);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("m", "DINT") + TestData.Tag("d", "DINT"), "NEG(m,d);")).Status);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("m", "DINT") + TestData.Tag("d", "DINT"), "ABS(m,d);")).Status);
        // NEG d'un SINT promu puis tronqué : -(-128) = 128 -> SINT = -128 avec S:V
        it.State.Set("s", new IntValue("SINT", -128));
        it.Run(Routine(TestData.Tag("s", "SINT") + TestData.Tag("e", "SINT"), "NEG(s,e);"));
        Assert.Equal(-128, ((IntValue)it.State.Get("e")!).V); Assert.True(B(it, "S:V"));
    }

    [Theory]
    [InlineData(7, 3, 1)]
    [InlineData(-7, 3, -1)]
    [InlineData(7, -3, 1)]
    [InlineData(6, 3, 0)]
    public void Mod_selon_l_algorithme_du_manuel(long a, long b, long expected)
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "DINT"), "MOD(x,y,d);");
        var it = new IrInterpreter();
        SetL(it, "x", a); SetL(it, "y", b);
        Assert.Equal(RunStatus.Completed, it.Run(r).Status);
        Assert.Equal(expected, L(it, "d"));
    }

    [Fact]
    public void Mod_par_zero_et_reel_non_etablis()
    {
        var it = new IrInterpreter();
        SetL(it, "x", 5); SetL(it, "y", 0);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "DINT"), "MOD(x,y,d);")).Status);
        it.State.Set("f", new RealValue(5f));
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("f", "REAL") + TestData.Tag("d", "REAL"), "MOD(f,f,d);")).Status);
    }

    // ----- AND / OR / XOR / NOT -----

    [Theory]
    [InlineData("AND", 12, 10, 8)]
    [InlineData("OR", 12, 10, 14)]
    [InlineData("XOR", 12, 10, 6)]
    [InlineData("AND", -1, 5, 5)]
    [InlineData("XOR", 5, 5, 0)]
    [InlineData("OR", -8, 3, -5)]
    public void Operations_binaires_dint(string op, long a, long b, long expected)
    {
        var r = Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "DINT"), $"{op}(x,y,d);");
        var it = new IrInterpreter();
        SetL(it, "x", a); SetL(it, "y", b);
        Assert.Equal(RunStatus.Completed, it.Run(r).Status);
        Assert.Equal(expected, L(it, "d"));
        Assert.Equal(expected == 0, B(it, "S:Z")); Assert.Equal(expected < 0, B(it, "S:N"));
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(-1, 0)]
    [InlineData(5, -6)]
    public void Not_binaire(long a, long expected)
    {
        var it = new IrInterpreter();
        SetL(it, "x", a);
        Assert.Equal(RunStatus.Completed, it.Run(Routine(TestData.Tag("x", "DINT") + TestData.Tag("d", "DINT"), "NOT(x,d);")).Status);
        Assert.Equal(expected, L(it, "d"));
    }

    [Fact]
    public void Operations_binaires_types_melanges_ou_reels_non_etablis()
    {
        var it = new IrInterpreter();
        SetL(it, "x", 1); it.State.Set("y", new IntValue("INT", 1));
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "INT") + TestData.Tag("d", "DINT"), "AND(x,y,d);")).Status);
        SetL(it, "y", 1);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("d", "INT"), "OR(x,y,d);")).Status);
        it.State.Set("f", new RealValue(1f));
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("f", "REAL") + TestData.Tag("d", "REAL"), "NOT(f,d);")).Status);
    }

    [Fact]
    public void Operation_binaire_sur_sint_reste_dans_sa_plage()
    {
        var it = new IrInterpreter();
        it.State.Set("a", new IntValue("SINT", -128)); it.State.Set("b", new IntValue("SINT", 127));
        Assert.Equal(RunStatus.Completed, it.Run(Routine(TestData.Tag("a", "SINT") + TestData.Tag("b", "SINT") + TestData.Tag("d", "SINT"), "OR(a,b,d);")).Status);
        Assert.Equal(-1, ((IntValue)it.State.Get("d")!).V);
    }
}
