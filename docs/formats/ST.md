# Structured Text — sous-ensemble analysé (J3, brouillon)

**Statut : implémenté et testé en CI sur des cas synthétiques ; non confronté à du code ST réel de Logix ni à la documentation Rockwell du langage.**

## Pris en charge
- Commentaires `(* *)`, `/* */`, `//`. Mots-clés insensibles à la casse.
- Littéraux : entiers (avec `_`), base `16#FF`, réels avec exposant, chaînes `'...'` avec échappement `$`, `TRUE`, `FALSE`.
- Désignateurs : nom, membre `a.b`, bit `a.5`, indices `a[i, j]`, appels `F(x, y)` (arguments positionnels uniquement).
- Instructions : affectation `:=`, appel, `IF/ELSIF/ELSE`, `CASE` (étiquettes entières, listes, intervalles `a..b`, `ELSE`), `FOR ... TO ... BY ...`, `WHILE`, `REPEAT/UNTIL`, `EXIT`, `RETURN`.
- Chaque nœud porte sa position source (numéro de ligne de la routine, colonne) : base de la table de correspondance (EX-IR-05).

## Précédence des opérateurs
Implémentée : `**` > négation > `NOT` > `* / MOD` > `+ -` > `< <= > >=` > `= <>` > `& AND` > `XOR` > `OR` ; opérateurs de même rang évalués de gauche à droite.
**Vérifiée le 2026-12-09** contre la documentation Rockwell « Determine the order of execution » (Studio 5000 Logix Designer v37.00 et v38.01) et la publication 1756-PM007 : même ordre (parenthèses, fonction, `**`, négation, `NOT`, `* / MOD`, `+ -`, comparaisons, `= <>`, `& AND`, `XOR`, `OR`).
Réserve : la précédence est identique à celle de l'IEC pour ces opérateurs, mais la **sémantique** de `AND`/`OR`/`NOT` (bit à bit sur entiers, logique sur BOOL) reste à modéliser dans les fiches d'instructions. Les expressions des instructions CMP et FSC suivent une autre liste d'opérateurs (non couvertes).

## Non pris en charge (devient « instruction non analysée »)
Arguments nommés, littéraux typés ou de durée (`T#2s`), appels sur un membre (`a.b(x)`), opérateurs composés, ainsi que toute construction propre à Logix non listée ci-dessus. L'instruction fautive est conservée telle qu'écrite (nœud `UnparsedStmt`) avec un diagnostic ; l'analyse reprend à l'instruction suivante. Aucune valeur par défaut n'est substituée (R-08).

## Limites connues
- Aucune analyse de types ni de portée : les noms ne sont pas résolus.
- Les instructions Logix propres au ST (par exemple `TONR`) sont reconnues comme de simples appels ; leur sémantique n'est pas modélisée (voir `docs/semantique/`).
- Références croisées (`src/Mgr.Core/Ir`) : seule la structure prédéfinie `TIMER` est connue (membres EN, TT, DN, PRE, ACC). `COUNTER`, `CONTROL` et les autres structures restent « type non analysé » tant que leur documentation n'a pas été relevée. Les arguments d'appels en instruction sont marqués « sens non déduit ».
