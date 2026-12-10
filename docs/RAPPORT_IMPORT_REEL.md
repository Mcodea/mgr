# Rapport d'import sur fichiers L5X réels (agrégé)

> **EN ATTENTE DE RELECTURE INDEPENDANTE.** Document de constat, pas de qualification.

## Source et conditions (R-04)

- Bibliothèque publique **LogixLibraries** (auteur : Jeremy Medders, licence **MIT**), dépôt `JeremyMedders/LogixLibraries`, commit `b27a0e7` (2025-06-11), **485 fichiers `.L5X`**, exports réels de Studio 5000 (version 35).
- Les fichiers ont été clonés **hors de ce dépôt** et n'y sont **pas copiés**. Ce rapport ne contient que des comptages et des noms d'instructions Logix. Les cas de test ajoutés sont des **reproductions minimales fictives** de constructions observées.
- Reproductibilité : `tools/import_lot.sh <dossier> <sortie>` puis `python3 tools/agrege_imports.py <sortie>`.
- Nature du lot : exports de **composants** (AOI, programmes, types) avec `Use="Context"`, pas des projets contrôleur complets ; 682 routines, uniquement **ST (640) et RLL (42)**. **Aucun FBD ni SFC** : ces deux lectures ne sont toujours pas confrontées à du réel.

## Résultat d'ensemble (après corrections)

| Mesure | Valeur |
|---|---|
| Fichiers importés sans plantage ni refus | 485 / 485 |
| Fichiers avec au moins une ERREUR de diagnostic | 142 |
| Routines ST : ANALYSEE / PARTIELLE | 160 / 480 |
| Routines RLL : ANALYSEE / PARTIELLE / OPAQUE | 2 / 39 / 1 |

« Importé » ne veut pas dire « bien lu » : une routine portant le moindre diagnostic (même un avertissement) est PARTIELLE. 75 % des routines ST le sont encore.

## Défauts de l'outil trouvés grâce au réel (absents des corpus synthétiques)

| # | Défaut | Effet avant correction | Correction |
|---|---|---|---|
| 1 | Un membre d'UDT avec `Dimension="N"` était typé comme son élément | 666 fausses erreurs « indexation d'un non-tableau » (IR-TYP-06) | le membre est un tableau (comme pour les tags) |
| 2 | Un paramètre d'AOI de type alias (`TagType="Alias"`, sans `DataType`) était « absent » | 851 fausses erreurs « membre absent » (IR-TYP-01) | type dérivé de la cible de l'alias, résolue dans la portée de l'AOI |
| 3 | Affectation tableau → scalaire seulement signalée comme conversion non spécifiée | faux négatif (avertissement au lieu d'erreur) | IR-TYP-09, ERREUR |

Après correction : IR-TYP-01 = 0, IR-TYP-06 = 0 sur ce lot. Les tests de régression correspondants détectent le retour de chaque défaut (mutations rejouées ; l'une d'elles n'était pas détectée au départ car le test ne vérifiait pas la gravité : renforcé).

## Ce qui reste non lu (signalé, jamais deviné)

| Cause | Occurrences | Nature |
|---|---|---|
| Fonctions/instructions absentes du catalogue (COP 610, CONCAT 210, SIZE 171, GSV 136, MSG 64, DTOS 40, SWPB 38, DELETE 33, SSV 30, COS 22, SIN 20…) | 1 429 (IR-RES-02) | **lacune de catalogue** ; le catalogue ne peut être complété qu'à partir d'une source vérifiée (documentation constructeur bloquée) |
| Arguments des instructions inconnues (mots-clés de classe/attribut de GSV/SSV) vus comme variables | 393 (IR-RES-01) | conséquence des lacunes ci-dessus ; bruit à réduire |
| Arguments omis dans un appel (`GSV(a, , b, c)`) | 136 (IR-ST-01) | **grammaire ST incomplète** : l'instruction est conservée en brut (INCONNU) |
| Instruction RLL `XRP` (propre au contexte d'exports) | 36 (IR-RLL-02) | inconnue du catalogue |
| Tags de modules d'E/S `Nom:I`, `Nom:O` | 7 (IR-RLL-09) | **grammaire d'opérande incomplète** |
| Éléments `Dependencies` (405) et `CustomProperties` (248) | 653 INCONNU | métadonnées d'export non interprétées, conservées en brut |
| Modules / EncodedData | 21 OPAQUE | hors périmètre déclaré |
| Avertissements de typage (affectation entière → BOOL : 1 910 ; comparaisons LINT/DINT : 659) | — | règles de conversion implicite volontairement non spécifiées (pas de supposition) |

## Limites de ce constat

- Aucune sémantique n'a été vérifiée contre un oracle : cette campagne mesure la **lecture** (syntaxe, résolution, typage), pas l'équivalence.
- Les routines classées ANALYSEE n'ont pas été relues contre le texte source une par une.
- Un seul auteur, un seul style de programmation : ne prouve pas la couverture d'autres bibliothèques (FBD, SFC, projets contrôleur complets, E/S).
