# Interpréteur de référence (ST + sous-ensemble ladder) et émetteur ST neutre (sur l'IR universelle)

**État : EN ATTENTE DE RELECTURE INDÉPENDANTE. Aucun comportement n'est qualifié.** Ces deux composants sont des *moyens de vérification* (exécution différentielle, relecture), séparés du moteur de migration (test d'architecture `Le_moteur_de_migration_ne_depend_pas_des_moyens_de_verification`).

## Origine et portage
Portés depuis la branche `agent/claude/J1a-l5x-inventory` (`Exec/StInterpreter` 654 lignes, `Gen/StPrinter` 118 lignes ; 14 tests d'exécution et 4 d'émission dans les fichiers lus) vers l'IR : `Mgr.Core.Exec.IrInterpreter`, `Mgr.Core.Exec.Values`, `Mgr.Core.Gen.IrStEmitter`. Un seul moteur sémantique : l'AST, le lexeur, l'analyseur et le `SymbolScope` de l'autre branche **ne sont pas repris** (la résolution des symboles et des types vient de l'adaptateur, `IrBuilder`). Aucune dépendance constructeur dans le noyau (R-09).

Les 14 tests d'exécution de l'original sont portés avec **les mêmes valeurs attendues** (R-03) ; le test sur l'échantillon `demo_st.L5X` (absent ici) est remplacé par un équivalent à membres UDT ; 9 tests ajoutés propres à l'IR : symbole non résolu, type non modélisé, bit à indice variable, étiquette CASE non littérale, tableau à 2 dimensions, routine OPAQUE/non ST, affectation non rétentive, float32/promotion. Émetteur : forme canonique, idempotence, **identité de l'arbre après relecture**, regroupement des opérateurs (l'IR n'a plus de nœud de parenthèses : elles sont reconstituées au minimum d'après les précédences de l'analyseur).

## Écarts de conception par rapport à l'original (tous voulus)
| Sujet | Original | Ici |
|---|---|---|
| Résolution | `SymbolScope` propre | types résolus par l'IR ; type INCONNU ⇒ `Unsupported` |
| Alias | `UnanalyzedType` | `Unsupported` explicite (alias non modélisé) |
| `tag.[i]` | non géré | `Unsupported` (non établi) |
| Étiquettes CASE | expressions | entiers littéraux, signés, en base, intervalles ; sinon `Unsupported` |
| `[:=]` | n/a | exécuté comme `:=` avec l'hypothèse `AFFECTATION_NON_RETENTIVE_TRAITEE_COMME_AFFECTATION_SIMPLE` (effet sur prescan/transition de mode non modélisé) |
| Clés d'état | nom | nom (insensible à la casse) ; une portée d'exécution = un `MachineState` (collision Programme/Contrôleur non gérée entre routines) |
| Émetteur | conserve les parenthèses du source | parenthèses minimales reconstituées ; `+` unaire non conservé par l'analyseur |

## Comportements : statut documentaire
Légende : **DOCUMENTÉ** = rattaché à une référence précise (manuel, section, page imprimée ; PDF de travail jamais versé) ; **REVENDIQUÉ** = annoncé « documenté » par l'autre branche, référence non retrouvée (FOR à pas négatif : manuel de programmation ST non chargé) ; **HYPOTHÈSE** = tracée dans `ExecutionResult.Assumptions` (EX-EQV-05 : un verdict d'équivalence qui en dépend n'est pas inconditionnel) ; **NON ÉTABLI** = arrêt `Unsupported`.

| Comportement | Statut |
|---|---|
| REAL→entier : arrondi au plus proche, moitiés vers le pair (exemples du manuel −2,5→−2, 3,5→4) | **DOCUMENTÉ** : 1756-RM018B, « Data conversions / Convert REAL to SINT, INT, or DINT » (p. imprimée 784, PDF de travail non versé). Le manuel précise aussi qu'une valeur trop grande « génère un dépassement » : l'effet exact (drapeau, valeur stockée) n'est pas décrit ici ⇒ hors plage = `Unsupported` |
| REAL→entier hors limites | NON ÉTABLI (le manuel parle de dépassement sans en décrire l'effet) |
| Affectation entière hors plage : troncature des bits de poids fort (exemple 65 665 → INT 129, SINT −127) | **DOCUMENTÉ** : RM018B « Convert DINT to SINT or INT » (p. 784) ; mais le manuel ajoute que « si la valeur est trop grande, la conversion génère un dépassement » : l'effet de ce dépassement (drapeau mathématique S:V, défaut) n'est **pas modélisé** ⇒ l'hypothèse `TRONCATURE_ENTIER_A_L_AFFECTATION` reste exercée et conditionne tout verdict |
| Entier mélangé à REAL : conversion de l'entier en REAL avant l'instruction ; DINT à plus de 24 bits significatifs : arrondi au pair | **DOCUMENTÉ** : RM018B « Convert Integer to REAL » (p. 783-784). L'hypothèse `ENTIER_VERS_REEL_ARRONDI_IEEE_NON_VERIFIE` reste tracée (arrondi appliqué par le runtime .NET, non confronté au contrôleur) |
| FOR à pas négatif ; fin quand l'indice dépasse la valeur terminale | REVENDIQUÉ ; valeur finale du compteur : hypothèse |
| Bornes/pas évalués une fois ; corps ne modifiant pas le compteur | hypothèses `FOR_*` |
| CASE (liste, intervalle, ELSE) | hypothèse `CASE_SEMANTIQUE_STANDARD_NON_VERIFIEE` |
| AND/OR/XOR : évaluation des deux opérandes | hypothèse `EVALUATION_DES_DEUX_OPERANDES_SANS_COURT_CIRCUIT` |
| Division entière tronquée ; signe de MOD | hypothèses `DIVISION_ENTIERE_TRONQUEE_NON_VERIFIEE`, `MOD_SIGNE_DU_DIVIDENDE_NON_VERIFIE` |
| Promotion des entiers courts en DINT | **DOCUMENTÉ** pour la promotion par extension de signe (SINT/INT→DINT) ; les instructions logiques utilisent un remplissage par zéros : RM018B p. 782-783. Le classement de rang des types y est donné ; l'applicabilité aux opérateurs ST (et non aux instructions ladder) n'est pas établie ⇒ hypothèse `PROMOTION_ENTIERS_VERS_DINT` conservée |
| Type d'un littéral entier (DINT/LINT) | hypothèse `LITTERAL_ENTIER_TYPE_DINT_OU_LINT_NON_VERIFIE` ; RM018B (p. 783) : le littéral `2` est un DINT sur contrôleurs 5x80 et un REAL sur 5x70 ⇒ **dépend du contrôleur**, non pris en compte par l'interpréteur |
| Lecture avant écriture | hypothèse `LECTURE_NON_INITIALISEE:<clé>` (zéro par défaut ; valeur initiale du projet non lue) |
| Index de tableau hors limites | `Fault` simulé (faute majeure côté contrôleur : comportement exact non qualifié) |
| Dépassement arithmétique, division par zéro, REAL non fini, NaN, NOT/AND/OR/XOR bit à bit, chaînes, appels (instructions, fonctions, AOI), EXIT hors boucle, bit après bit, BOOL↔entier implicite | NON ÉTABLI ⇒ `Unsupported` |

## Ladder (RLL) : sous-ensemble sur bit
`IrInterpreter.RunRungs` / `Run(routine, ScanMode)` : **XIC, XIO, OTE, OTL, OTU, CTU, CTD, TON, TOF, RTO, RES (COUNTER, TIMER) comparaisons, MOV/MOVE, ADD/SUB/MUL/DIV, NEG, ABS, CLR, MOD, AND, OR, XOR, NOT uniquement**. Actions d'exécution relues dans 1756-RM018B p. 83-89 (tableaux « Condition/State — Action Taken ») :
| Instruction | Prescan | Rung-in faux | Rung-in vrai | Postscan |
|---|---|---|---|---|
| XIC | N/A | out = in | out = bit | N/A |
| XIO | N/A | out = in | out = non bit | N/A |
| OTE | bit effacé | out = in, bit effacé | out = in, bit mis à 1 | bit effacé |
| OTL | N/A | out = in | out = in, bit mis à 1 | N/A |
| OTU | N/A | out = in | out = in, bit effacé | N/A |
**Compteurs et RES** (organigrammes lus sur les pages rendues, car le texte extrait ne les contient pas) : CTU (RM018B p. 99-100), CTD (p. 94-95), RES COUNTER/TIMER (p. 105-106). Rung faux : bit CU/CD effacé, puis si ni OV ni UN : DN = non (ACC < PRE). Rung vrai : si CU/CD était faux, il passe à vrai et ACC est incrémenté/décrémenté, puis même mise à jour de DN. Prescan : CU/CD mis à vrai. RES (rung vrai) : ACC = 0 et bits d'état effacés. Non établis ⇒ `Unsupported` : dépassement/soupassement de ACC (valeur résultante non décrite), RES sur TIMER_T/CONTROL. Hypothèses tracées : `PRESET_ET_ACCUM_OPERANDES_IGNORES_VALEURS_DU_TAG_UTILISEES`, `RES_EFFACE_ACC_ET_TOUS_LES_BITS_D_ETAT_DE_LA_STRUCTURE` (le manuel dit « control status bits »). Le chemin OV/UN du manuel n'est atteint que depuis un état initial fourni.
**TON** (structure TIMER, base 1 ms) : tableau d'exécution et organigramme RM018B p. 130-131 relus sur la page rendue. Rung faux, prescan, postscan : EN, TT, DN effacés, ACC = 0. Rung vrai : faute majeure (type 4, code 34) si PRE ou ACC < 0 ; TT mis à vrai ; si DN vrai : TT effacé (accumulation suspendue) ; sinon si EN faux : mémorisation de l'instant courant (ACC inchangé) ; sinon ACC += (instant courant − dernier instant) avec saturation à 2 147 483 647 (DN vrai, TT faux) ou DN vrai/TT faux dès ACC ≥ PRE ; EN mis à vrai. **Le temps est fourni par l'appelant** (`CurrentTimeMs`, absent ⇒ `Unsupported`) ; hypothèse `HORLOGE_FOURNIE_PAR_L_APPELANT_REPLI_69_MINUTES_NON_MODELISE` (le manuel indique un repli si le timer n'est pas balayé sous 69 minutes). **TOF** (RM018B p. 121-122) : rung vrai ⇒ EN, DN vrais, TT faux, ACC = 0 ; rung faux ⇒ organigramme symétrique (accumulation tant que DN vrai ; à ACC ≥ PRE : TT et DN effacés ; EN effacé en fin) ; prescan/postscan : tout effacé et ACC = PRE. **RTO** (p. 110-111) : rung vrai = organigramme de TON ; rung faux : EN, TT effacés seulement (ACC et DN conservés) ; prescan : EN, TT effacés ; postscan : N/A. TIMER_T : non modélisé. **TONR** (FBD_TIMER, ST/FBD uniquement, RM018B p. 132-136) : **non modélisé, lacune du manuel** — le texte donne la description et les paramètres (TimerEnable, Reset, EN/TT/DN, ACC, Status.PresetInv) mais aucun organigramme ni règle pour TimerEnable effacé (ACC conservé ou remis à zéro ?) ni pour DN ; l'inventer serait deviner. Le manuel dit en outre `ACC` de type BOOL (coquille probable, déjà signalée).
**Comparaisons** EQ, NE, GT, GE, LT, LE et anciens noms EQU, NEQ, GRT, GEQ, LEQ (RM018B p. 309 et suivantes ; texte relu) : rung faux ⇒ sortie = entrée ; rung vrai ⇒ comparaison numérique, entier/REAL mélangés convertis en REAL ; si l'un des opérandes est NaN : faux pour =, >, >=, <, <=, **vrai pour <>** (documenté). Comparaison de chaînes, TIME/DT, types non signés : `Unsupported`. **`LES` n'est pas exécuté** : ancien nom ambigu (LT d'après RM014 et votre tableau de renommages, LE d'après RM018B/RM003Z — contradiction non résolue).
**MOV / MOVE** (RM018B p. 468-469, math status flags p. 780-781 ; mnémonique MOV jusqu'à la v35, MOVE depuis la v36) : rung vrai ⇒ copie de la source (conversions de types du chapitre « Data conversions », cf. plus haut) ; destination trop petite ⇒ bits de poids faible conservés et **S:V positionné** (clé d'état `S:V`) ; rung faux, prescan, postscan ⇒ aucune action. Non modélisés (hypothèse `INDICATEURS_S_N_S_Z_S_C_ET_FAUTE_MINEURE_DE_DEPASSEMENT_NON_MODELISES`) : S:N, S:Z, S:C, la faute mineure (type 4 code 4) selon « Report Overflow Faults » du contrôleur (configuration non lue), les chaînes et les types non signés/temps. S:V n'est pas lisible par une instruction ladder (XIC S:V ⇒ symbole système non résolu, `Unsupported`).
**ADD / SUB / MUL** (RM018B p. 385, 406, 421 ; indicateurs p. 780-781) : rung vrai ⇒ Dest = A op B selon les règles de conversion ci-dessus (promotion en DINT, mélange avec REAL en REAL) ; le résultat est rangé dans le type de la destination (troncature ⇒ S:V positionné, ex. SINT 127 + 1 → −128, exemple du manuel) ; **S:Z et S:N sont fixés d'après la valeur stockée**. Dépassement du type promu (DINT+DINT hors plage, etc.) : comportement non décrit ⇒ `Unsupported`. Non modélisés (hypothèse `INDICATEURS_S_C_EFFACEMENT_DE_S_V_ET_FAUTE_MINEURE_NON_MODELISES`) : S:C (définition du report non précisée pour les entiers signés), effacement de S:V par une opération sans dépassement, faute mineure. **DIV** (p. 395-399, notes de bas de tableau) : quotient entier tronqué ; **B = 0 : résultat = A pour les entiers et +infini (« 1.$ ») pour les réels**, y compris 0/0 (lecture littérale du manuel, hypothèses tracées) ; faute mineure type 4 code 4 non modélisée ; sources entières + destination REAL ⇒ `Unsupported` (mode de division non établi). **NEG / ABS / CLR / MOD** (RM018B : NEG Dest = 0 − Source, ABS valeur absolue, CLR Dest = 0, MOD Dest = A − (tronqué(A/B) × B)) : S:Z/S:N d'après la valeur stockée, S:V sur troncature ; dépassement (négation du minimum du type promu), MOD par zéro (résultat non décrit, faute mineure type 4 code 4) et MOD sur REAL ⇒ `Unsupported`. **AND / OR / XOR / NOT** (RM018B p. 438-454) : périmètre limité aux entiers signés de même type pour sources et destination ; types mélangés (le manuel indique une promotion par « extension par zéro », contradictoire avec l'extension de signe appliquée ailleurs), non signés et REAL ⇒ `Unsupported`. S:Z/S:N d'après la valeur stockée (indicateurs « conditionnels » dans le manuel, sens non précisé : hypothèse `INDICATEURS_S_Z_S_N_CONDITIONNELS_SENS_NON_PRECISE_POUR_OPERATIONS_BINAIRES`). CPT et fonctions mathématiques : non modélisés.
Rung = condition vraie au départ ; branche = OU des jambes ; « N/A » est interprété comme « aucune action ». Hypothèse tracée : `ORDRE_D_EXECUTION_DES_JAMBES_DE_BRANCHE_NON_VERIFIE`. Toute autre instruction (timers, compteurs, MOV, JSR, AOI…), rung non analysé ou opérande non BOOL ⇒ `Unsupported`. Le prescan/postscan de **programme entier** (ordre des routines, tâches) n'est pas modélisé. LD n'est donc **pas** couvert au-delà de ces cinq instructions ; FBD et SFC ne sont pas exécutés.

## FBD et SFC : exécution NON entreprise (blocage documenté)
- **FBD** : l'IR ne porte pas l'ordre d'exécution des blocs (`IrFbdNode` : « l'ordre d'évaluation n'est PAS modélisé »). Les règles qui le déterminent (dépendances de fils, fils de rétroaction, ordre explicite des feuilles, blocs non reliés) relèvent du manuel de programmation FBD (1756-PM009), **non chargé**. RM018B ne donne que les tableaux par instruction (EnableIn/EnableOut, prescan, premier balayage). Exécuter un diagramme avec un ordre supposé reviendrait à deviner : écarté. À faire : charger PM009, modéliser l'ordre dans l'IR, puis exécuter les blocs déjà documentés (TON, CTU… en version FBD).
- **SFC** : les actions, qualifiants, conditions de transition et le modèle d'exécution (étapes actives, front de transition, action « last scan ») relèvent du manuel SFC (1756-PM006), **non chargé** ; l'IR ne modélise pas actions ni qualifiants (« PARTIELLE »). Écarté pour la même raison.
- Ces deux blocages ne bloquent pas les autres chantiers ; la demande de documents ou d'hôtes autorisés est consignée dans `docs/QUESTIONS_UTILISATEUR.md` (à compléter).

## Cycles, états internes, numérique (vérification demandée)
- **Cycle** : un `Run` = un balayage ; aucune tâche, aucun prescan/postscan, aucune sortie différée n'est modélisée (le contrat d'équivalence devra les fournir).
- **États internes** : timers/compteurs/AOI (TIMER vs FBD_TIMER, `.ACC`, `.DN`, …) **non simulés** : l'appel arrête l'exécution. Aucun état caché n'est inventé.
- **Numérique** : REAL = float32 ; entiers SINT/INT/DINT/LINT ; flottants non finis refusés.
- L'écart entre ces comportements et ceux d'un Control Expert (dialecte, promotions, troncatures) n'est **pas** étudié : D-03/D-06.

## Émetteur ≠ générateur Control Expert
`IrStEmitter` produit du ST neutre relu par l'analyseur du même dialecte. Il n'établit pas qu'un compilateur constructeur l'accepte, ni que le comportement est préservé. Aucune conformité EX-GEN n'est revendiquée.

## Audit des branches (parité de l'analyse)
Rejoués (`ParityAutreBrancheTests`) : cas de référence croisée de l'autre branche (lectures/écritures ordonnées, racine et membre inconnus, tableaux `Arr[*]`, bits, instruction non analysée suivie du reste, insensibilité à la casse, membres COUNTER/FBD_TIMER) contre l'IR et `LogixAccessAnalyzer` : **tous passent**. Cas de l'analyseur : couverts par `StParserTests`.
Écarts constatés (voulus ou à trancher) :
- Argument d'instruction : l'autre branche le classait « CallArgument » ; ici le sens des opérandes est déclaré **non spécifié** (jamais deviné) — plus prudent.
- **COUNTER.CD** : non relevé là-bas (type « non analysé »), déclaré BOOL dans `logix-types.json` ici. Provenance établie par le référentiel sémantique : RM018B p. 91 (Count Down, CTD) liste le membre `.CD` BOOL ; l'autre branche était donc plus conservatrice, le catalogue courant est cohérent avec le manuel (extraction non relue humainement, R-12).
- Portée AOI isolée du contrôleur : comportement de l'IR (résolution de portée par l'adaptateur), non rejoué en test dédié.
Lexeur de l'autre branche non rejoué séparément (le lexeur courant est couvert par `StParserTests`). Reprise du job CI Windows et du garde-fou « ≥ 64 tests » : D-06, en attente.

## Prochaines étapes
1. Rattacher les comportements restés REVENDIQUÉS (FOR) à une référence précise ou les rétrograder en hypothèse ; charger le manuel de programmation ST.
2. Tests indépendants (R-12) : scénarios écrits à partir des manuels sans lire le code.
3. Modèles d'instructions (timers, compteurs) à partir du référentiel sémantique `logix-semantique.json`, jamais en devinant.
4. Exécution différentielle contre une référence constructeur (D-05/D-06).
