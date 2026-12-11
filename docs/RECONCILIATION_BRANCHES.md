# Réconciliation des branches Git — inventaire et plan (session 21)

Branches distantes de `Mcodea/mgr` au 2026-12-10 : `main` (77b83bd, J0), `claude/mgr-github-u5ejck` (branche de travail courante), `agent/claude/J1a-l5x-inventory` (be7c5b7, 18 commits au-dessus de J0, **non fusionnée, non modifiée par cette session**). Merge-base commune : 77b83bd.

## Constat
La branche `agent/claude/J1a-l5x-inventory` est une ligne parallèle ancienne (J1a/J3 ST) ; la branche courante a pris une autre architecture (adaptateur Rockwell séparé du noyau, IR multi-langage). Une fusion naïve donne 9 conflits (CI, `Directory.Build.props`, `.csproj`, `Program.cs`, statuts) **plus** des collisions de types (`Hashing`, `Inventory`) : essayée dans un worktree jetable, **non appliquée**.

## Fonctionnalités de l'autre branche et correspondance
| Fonction (autre branche) | Équivalent dans la branche courante | Perte si on ignore la branche |
|---|---|---|
| Importeur L5X dans le noyau (`Mgr.Core/L5xImporter`, inventaire) | `Mgr.Adapters.Logix` (R-09 : le noyau reste agnostique) + `Inventory` + `ImportService` | Aucune (sur-ensemble ; l'autre viole R-09) |
| Lexer/parseur ST (`Mgr.Core/St/*`) | `Mgr.Adapters.Logix/St/*` (Logix-spécifique, `#region`, précédences vérifiées) | Aucune connue ; **à vérifier** : ses 189 tests de parseur n'ont pas été rejoués contre le parseur courant |
| Références croisées lectures/écritures (`CrossReferencer`, `SymbolScope`) | `LogixAccessAnalyzer` + `AccessFacts` | **Parité non démontrée** : ses 182 tests (`CrossReferenceTests`) n'ont pas été rejoués ; le typage des structures prédéfinies COUNTER/FBD_TIMER y est documenté à part |
| **Interpréteur de référence ST** (`Exec/StInterpreter`, 654 lignes, 57 tests, hypothèses tracées, `Unsupported` plutôt que deviner) | **Aucun** | **Perte réelle** si abandonné (jalon J3 : exécution différentielle) |
| **Émetteur ST neutre** (`Gen/StPrinter`, idempotence, non-pris-en-charge explicite) | **Aucun** | **Perte réelle** (génération, J3) |
| Fiches sémantiques `docs/semantique/{TON,CTU,TONR_RTOR}.md`, `docs/formats/{L5X,ST}.md` | **Reprises** dans cette branche (ajoutées sans modification de fond ; recoupement avec RM018B ajouté pour TON/TONR) | Aucune après reprise |
| CI : job Windows + garde-fou « ≥ 64 tests » + résumé téléphone | CI courante : Linux seulement | **Job Windows à reprendre** (D-06) |

## Plan (ordre, aucune action destructive)
1. (fait) Inventaire ci-dessus ; fiches et formats repris ; commit be7c5b7 consigné ; aucune branche supprimée ni réécrite.
2. Porter l'interpréteur ST **sur l'IR courant** (`IrStmt`/`IrExpr` déjà typés et résolus) dans `Mgr.Core/Exec`, en conservant : `Unsupported` par défaut, liste d'hypothèses tracées, limite d'étapes. Rejouer ses 57 tests adaptés ; **ne pas** modifier un attendu sans justification (R-03).
3. Porter l'émetteur ST depuis l'IR, mêmes tests d'idempotence.
4. Rejouer les cas des tests `CrossReferenceTests` et du parseur contre l'implémentation courante ; tout écart = défaut à corriger côté courant ou décision documentée.
5. Reprendre le job CI Windows (adaptateurs), garde-fou de comptage de tests.
6. Quand 2 à 5 sont verts : fusion de l'autre branche par commit de fusion (historique conservé), puis archivage par tag — sur autorisation, car cela touche des branches hors `claude/mgr-github-u5ejck`.

## Non fait (déclaré)
Étapes 2 à 6. Aucune parité fonctionnelle n'est affirmée tant que les tests de l'autre branche n'ont pas été rejoués sur le code courant.


## Mise à jour 2026-12-11 — portage réalisé (J3 amorce)
L'interpréteur ST et l'émetteur ST de l'autre branche sont portés sur l'IR : `Mgr.Core.Exec.IrInterpreter`, `Mgr.Core.Gen.IrStEmitter` (détails, écarts et statut documentaire : `docs/INTERPRETE_ST.md`). Lexeur, analyseur, AST, référence croisée, importeur, inventaire de l'autre branche **non repris** (doublons du noyau courant ; pas de moteur sémantique redondant). La branche elle-même n'est ni fusionnée ni supprimée (autorisation requise). Reste : rejouer lexeur/référence croisée en parité, reprise du job CI Windows (D-06).
