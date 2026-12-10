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

## Second lot : 43 exports L5X contenant du FBD — **sans licence**, usage local uniquement

- Dépôt public `W-P-I/_WPI-FunctionBlocks` (commit `1d657f8`, 2023-03-13). **Aucune licence trouvée** (ni fichier, ni mention) : droits réservés par défaut. Conformément à R-04, **rien n'en est copié ni cité** ; fichiers clonés hors dépôt, analyse locale à la demande de l'utilisateur, **comptages seulement** dans ce rapport. Un fichier `.ACD` binaire du dépôt n'a pas été utilisé.
- 43 fichiers importés / 43 sans plantage ; 39 avec au moins une ERREUR de diagnostic. Routines : ST 95 (8 analysées), RLL 172 (15 analysées), **FBD 7 (toutes PARTIELLES)**. Aucun SFC.

| # | Défaut | Effet avant correction | Correction |
|---|---|---|---|
| 4 | Élément FBD `<Function Type="…"/>` non lu | 18 fausses erreurs « fil → destination absente de la feuille » (IR-FBD-05) | lu comme nœud `FONCTION` ; type non spécifié → erreur explicite IR-FBD-02 (7), jamais ANALYSEE |
| 5 | Adresses à deux-points documentées (`Nom:I`, `Nom:4:O`, `S:FS`) rejetées comme erreur de syntaxe | 1 685 erreurs de syntaxe/alias sur les deux lots | lues comme références ; non déclarées → IR-RES-04 (83) ; reconnaissance par motif fermé (suffixes I, O, C et bits `S:`) |

Non traités, constatés dans ce lot (signalés, jamais devinés) :
- chemin `\Programme.Tag` vers un tag de programme : 1 239 erreurs d'alias ;
- `?` (opérande non renseigné dans le source RLL) : 372 — défaut du **source**, signalé à juste titre ;
- `#region` / `#endregion` dans le ST : 53 — non ignorés, car on ne peut pas prouver sans documentation vérifiée que ce sont de purs marqueurs d'éditeur (question D-10) ;
- instruction RLL `MSO` (157), arguments de GSV (265), type de tâche absent (1), 103 appels d'AOI en RLL non vérifiés.

## Contrôle de non-perte des instructions ST (indépendant du parseur)

Pour chaque routine ST **sans instruction inconnue**, le nombre d'instructions de l'IR (imbriquées comprises) est comparé au nombre de « ; » du texte source (hors commentaires et chaînes), compté par un script séparé (`tools/verif_comptage_st.py`).

| Lot | Routines ST | Sans instruction inconnue | Égalité exacte IR = source | Écarts |
|---|---|---|---|---|
| LogixLibraries (MIT) | 640 | 640 | 640 | **0** |
| Second lot (local) | 95 | 46 | 46 | **0** |

Dans les routines avec instruction inconnue (57 et 53), l'IR ne contient jamais **plus** d'instructions que la source. Ce contrôle prouve l'absence de perte ou d'invention d'instructions **en nombre** ; il ne prouve pas que chaque instruction est bien comprise. Il est repris en test permanent sur le corpus synthétique (`StatementCountInvariantTests`) ; la mutation « perdre la dernière instruction » est détectée par ce test.

## Troisième lot : 2 projets contrôleur complets (exemples du wiki « Logicly ») — usage local uniquement

- Source : wiki public du dépôt `zanotra/logicly-releases` (dépôt principal sous Apache-2.0 ; le **wiki est un dépôt séparé sans licence propre** : usage local seulement, rien copié ni cité). Fichiers `MotorBench.L5X` (7 Ko) et `Conveyor.L5X` (13 Ko), présentés par l'auteur comme « projets génériques pour apprendre ».
- **Réserve d'origine :** l'attribut `Owner="logicly"` et la date de création 2026 indiquent des fichiers **générés par l'outil de l'auteur**, pas exportés par un Studio 5000 réel. Ils ne prouvent donc pas la fidélité aux vrais exports.
- Intérêt : ce sont les premiers **projets contrôleur complets** (`TargetType="Controller"`) du corpus de constats : tâche périodique lue (50 ms, priorité 10), UDT, AOI, programmes RLL et ST, cartographie d'E/S.

| Fichier | Diagnostics | Routines | Remarques |
|---|---|---|---|
| MotorBench | 0 erreur, 0 avertissement | 1 RLL analysée | import propre ; contrat d'équivalence généré (10 éléments, tous à décider) |
| Conveyor | 4 erreurs, 1 avertissement | RLL 2 analysées / 1 partielle, ST 1 partielle, AOI RLL 1 partielle | 2 × `?` (opérandes non renseignés d'un TON d'AOI), 2 × tag de module `Local:1:I` / `Local:2:O` non déclarés (IR-RES-04, modules opaques) ; contrat généré (15 éléments) |

- Les modules d'E/S restent OPAQUES (hors périmètre déclaré) ; l'élément de contrôleur `OpcUaInfo` est signalé INCONNU par le filet de sécurité.
- `TON(Timer,?,?)` : le `?` est signalé « illisible ». Le libellé est perfectible (il s'agit d'un opérande non renseigné) ; le comportement n'est pas modifié pour ne pas changer un résultat attendu du corpus synthétique (R-03).

## Quatrième lot : 3 fichiers désignés par l'utilisateur — constats et deux défauts supplémentaires

| Fichier | Nature réelle (en-tête) | Licence | Usage |
|---|---|---|---|
| `MorseCode.L5X` (dépôt `danomagnum/PLC`) | **export d'AOI** (v20.05, 2019), *pas* un projet contrôleur complet comme annoncé ; l'attribut `Owner` contient un nom d'entreprise | MIT | local (origine industrielle probable : non archivé) |
| `PID_TEMP_LOOP.L5X` (dépôt `dsanders0114-web/…PID-Temperature-Control`) | export de **programme** (v36.00, 2026) avec un bloc **PIDE en FBD** | aucune | local seulement |
| `PF527_V4_AOI.L5X` (dépôt `W-P-I/_WPI-FunctionBlocks`) | export d'AOI (v33.00, 2022) | aucune | local seulement |

Résultats après corrections : import sans plantage (3/3) ; non-perte d'instructions ST : 0 écart (Morse 2 routines, PID 1, PF527 3).

| # | Défaut | Effet avant correction | Correction |
|---|---|---|---|
| 6 | Accès à un bit par expression `tag.[indice]` non géré | 16 erreurs en cascade dans Morse (le recouvrement d'erreur se décalait dans un `CASE` imbriqué) ; 9 routines de LogixLibraries concernées | nœud `IrBitVar` (cible entière, indice entier, l'indice est une lecture) |
| 7 | Arguments d'un appel **inconnu** (ex. `GSV(Classe,Instance,Attribut,…)`) résolus comme des variables | fausses erreurs « référence non résolue » (393 + 265 + 5 sur les lots) | pas d'erreur de référence sous un appel inconnu ; l'appel garde son propre diagnostic (IR-RES-02 / IR-RLL-02), la routine reste PARTIELLE |

Constats non corrigés :
- PID : instructions RLL `MOVE`, `ABS`, `NEG`, `GT`, `LT`, `LE` (18) **absentes de mon catalogue** ; je ne peux pas confirmer sans documentation vérifiée qu'elles sont valides (le fichier date de 2026 et peut avoir été produit par un outil) ; bloc FBD `PIDE` inconnu du catalogue (1) ; élément `Description` INCONNU (1).
- PF527 : `GSV` inconnue (2), `?` (2), `#` lexical (1).
- Morse : une fonction inconnue (1) ; 16 avertissements de conversion entière → BOOL.

## Cinquième étape : arguments omis et chemins `\` (défauts 8 et 9)

| # | Défaut | Effet avant correction | Correction |
|---|---|---|---|
| 8 | Argument omis dans un appel (`F(a, , b)`, `F(, a)`, `F(a, )`) | 136 erreurs de syntaxe : l'instruction entière était perdue en brut | nœud `IrOmitted` (position et nombre conservés, type INCONNU) ; vers un appelé **connu** : erreur explicite IR-ST-04 (valeur par défaut des paramètres optionnels non spécifiée) ; vers un appelé inconnu : pas de double signalement |
| 9 | Préfixe `\` devant un nom (`\Programme.Tag`) | 1 239 erreurs d'alias illisibles | lu comme nom, **sans interpréter sa portée** ; non déclaré → IR-RES-05 (ERREUR) |

Effet mesuré (versions avant/après) :
- LogixLibraries : routines ST **sans aucune instruction inconnue : 640 sur 640** (592 avant), égalité IR = source en nombre d'instructions pour les 640, **0 écart** ; IR-ST-01 : 0.
- Second lot : 46 sur 95 sans instruction inconnue (42 avant), 0 écart ; il ne reste d'erreurs de syntaxe ST que les `#region` / `#endregion` (49, question D-10) ; IR-RES-05 : 1 309 occurrences, toutes signalées.

« Sans instruction inconnue » ne veut **pas** dire « analysée » : ces routines portent encore des diagnostics de catalogue ou de typage, donc restent PARTIELLES.

## Limites de ce constat

- Aucune sémantique n'a été vérifiée contre un oracle : cette campagne mesure la **lecture** (syntaxe, résolution, typage), pas l'équivalence.
- Les routines classées ANALYSEE n'ont pas été relues contre le texte source une par une.
- FBD : seulement 7 routines d'un seul dépôt ; la lecture FBD (ordre d'évaluation, broches, boucles) n'est pas vérifiée contre une sémantique de référence.
- Un seul auteur par lot, un seul style de programmation : ne prouve pas la couverture d'autres bibliothèques (FBD, SFC, projets contrôleur complets, E/S).

## 6ème étape — `#region` reconnu (source : documentation Rockwell, voir D-10)
- Second lot : 91 routines ST sur 95 sans instruction inconnue (46 avant) ; comptage des instructions == comptage des `;` sur les 91, 0 écart.
- Les 4 restantes contiennent des erreurs lexicales (`%`) ou syntaxiques, laissées en erreur.
