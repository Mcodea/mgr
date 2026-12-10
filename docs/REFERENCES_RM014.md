# Références constructeur : Rockwell 1756-RM014 (Logix 5000 Controllers Import/Export)

Document fourni par l'utilisateur (PDF, édition « November 2026 », 383 pages). Il n'est **pas** copié dans le dépôt (R-04) ; seules des références de pages et des structures paraphrasées figurent ici. Les numéros de page sont ceux imprimés dans le manuel.
**Statut :** implémenté d'après la documentation. **Aucune fonctionnalité n'est qualifiée sur Studio 5000** (aucun export réel de SFC n'a été confronté ; l'exemple p. 276 est un exemple documenté, pas un export validé).

## SFC (chapitre 11)

| Sujet | Pages | Lu / implémenté |
|---|---|---|
| Structure générale `Routine/SFCContent` (+ attributs SheetSize, SheetOrientation, StepName, TransitionName, ActionName, StopName, OnlineEditType) | 256-259 | `SFCContent` lu ; attributs conservés bruts |
| `Step` (+ `Preset`, `LimitHigh`, `LimitLow`, `Action`) ; attributs ID, X, Y, Operand, HideDesc, DescX/Y/Width, InitialStep, PresetUsesExpr, LimitHighUsesExpr, LimitLowUsesExpr, ShowActions | 261-264 | Lu ; opérande résolu ; `Preset/Limit*` lus comme expression ST seulement si l'attribut `…UsesExpr` est vrai, sinon texte conservé |
| `Action` (+ `Preset`, `Body`) ; attributs ID, Operand, Qualifier, IsBoolean, PresetUsesExpr, IndicatorTag | 266-267 | Lu ; corps ST converti en IR ; qualifiant normalisé seulement s'il est documenté |
| `Transition` (+ `Condition` ST) ; attributs ID, X, Y, Operand, HideDesc, Force… | 267-269 | Lu ; condition lue comme expression ST (`;` final toléré), type BOOL attendu (avertissement sinon) |
| `SbrRet` (In, Ret), `Stop` | 269-271 | Lu (attributs conservés ; listes In/Ret **non interprétées**) |
| `Branch` (BranchType, BranchFlow, Priority) + `Leg` (ID, Force) | 271-273 | Lu ; valeurs vérifiées |
| `DirectedLink` (FromID, ToID, Show) ; règle « un lien relie un seul élément à un autre » | 273-274 | Lu ; extrémités vérifiées |
| `TextBox` (+ `Text`), `Attachment` (FromID, ToID) | 274-275 | Lu ; rattachements = liens de type ATTACHEMENT |
| Ordre des blocs : liens après étapes/transitions/arrêts/branches ; zones de texte après liens ; rattachements en dernier | 274-275 | Avertissement IR-SFC-09 si non respecté |
| Exemple XML officiel `SimpleMotion` | 276 | Structure reproduite par une fixture écrite à la main (noms fictifs) dans `SfcTests` |

### Défaut corrigé grâce au manuel
Le parseur lisait `<Tran>` (reconstitué de mémoire) alors que le manuel documente `<Transition>` (p. 256, 267, 276) ; « Tran » n'est que la valeur par défaut de l'attribut `TransitionName`. Avant correction, toutes les transitions d'un export réel auraient été classées INCONNU. `<Tran>` est désormais INCONNU (filet R-08). Le corpus synthétique `corpus/synthetique/j6-sfc` a été corrigé en conséquence (balise seulement ; mêmes ID, opérandes, liens).

### Particularités dépendantes des versions / incohérences internes du manuel
- Booléens : tableaux p. 263-267 → `Yes`/`No` ; exemple p. 276 → `true`/`false`. Les deux sont acceptés, toute autre valeur = IR-SFC-06.
- Qualifiants : tableau p. 267 → codes `N R S L D P P1 P0 SL SD DS` ; exemple p. 276 → `NonStored`, `Pulse`. Seuls ces deux mots sont normalisés (N, P) ; tout autre mot est conservé tel quel avec avertissement IR-SFC-07 (jamais deviné).
- Zone de texte : texte direct (p. 274) ou enfant `<Text>` (exemple p. 276) : les deux sont lus.
- Plusieurs étapes initiales : le manuel (p. 263) dit que l'import Studio 5000 retient la dernière ; l'outil ne choisit pas et signale IR-SFC-03.
- Exports en ligne : des `SFCContent` supplémentaires (OnlineEditType Original/PendingEdits/TestEdits, p. 259-260) peuvent exister ; seul le premier est lu, les autres sont inventoriés INCONNU par le filet.
- `DescWidth`, `Width` : « non utilisés » selon le manuel, conservés bruts.
- Le manuel (exemple L5K, p. 283) contient une coquille (`TToElementID`) dans l'exemple L5K : sans incidence (L5K hors périmètre).

### Non couvert (déclaré)
Sémantique d'exécution du SFC (qualifiants, minuteries de pas, limites, ordre d'évaluation, branches simultanées/sélectives), cohérence topologique (alternance étape/transition, appariement des branches), `SbrRet`, `IndicatorTag`, `Force`, `Priority`, `EncryptionInfo/EncryptedContent` (inventoriés INCONNU).

## FBD (chapitre 10, p. 223-247)

| Sujet | Pages | Lu / implémenté |
|---|---|---|
| `FBDContent` / `Sheet` (Number ; nom de feuille = `<Description>`) | 223-228 | Lu ; nom de feuille conservé (IrFbdSheet.Name) |
| Garde-fous d'import : fils après tous les autres composants ; ID unique par feuille | 228 | Avertissement IR-FBD-10 ; erreur IR-FBD-03 |
| `IRef`/`ORef` (ID, X, Y, Operand, HideDesc) ; `ICon`/`OCon` (+ Name) | 230-232 | Lus ; noms de connecteurs de sortie uniques dans la routine (p. 232) → IR-FBD-11 |
| `Block` (Type, ID, X, Y, Operand, VisiblePins, AutotuneTag) + `<Array Name Operand/>` ; tableaux requis DEDT, FGEN, MAVE, RMPS | 233-234 | Lus ; tableaux requis/non prévus vérifiés pour ces 4 blocs (IR-FBD-09) |
| `Function` (Type = mnémonique) | 234-235 | Lu (déjà fait d'après des exports réels) |
| `AddOnInstruction` (+ `InOutParameter Name Argument`) | 235-236 | Lu ; nom résolu contre les AOI du projet ; arguments InOut résolus, rôle lecture/écriture non spécifié |
| `JSR`, `SBR`, `RET` (Routine, In, Ret) | 237-239 | Lus ; routine cible vérifiée parmi les routines du conteneur (IR-FBD-08) ; listes In/Ret non interprétées |
| `Wire` et `FeedbackWire` (FromID, FromParam, ToID, ToParam) ; broche « In » pour IRef/ICon, « Out » pour ORef/OCon | 241 | Lus ; `FeedbackWire` était ignoré (INCONNU) et est désormais un fil marqué Feedback ; broches In/Out acceptées |
| `TextBox`, `Attachment` | 241-242 | Conservés bruts (OPAQUE), non analysés |

Défaut corrigé : `FeedbackWire`, `AddOnInstruction`, `JSR`, `SBR`, `RET` et `<Array>` n'étaient pas lus (INCONNU), et la broche « In »/« Out » documentée sur IRef/ORef aurait été rejetée.
Non couvert : paramètres des blocs (p. 248-255, liste des broches par bloc : étape suivante), ordre d'évaluation.

## RLL (chapitre 9, p. 206-222)
- Structure `RLLContent/Rung{Comment, Text}` (p. 206-209) : déjà lue conformément.
- Types de rung documentés (p. 208) : N, I, D, IR, rR, R, rI, rN, e, er, d (états d'édition en ligne). Seul `N` est pris en charge ; les autres restent une erreur IR-RLL-08 (sémantique des éditions en attente non modélisée).
- Table « Neutral Text Format » ladder (p. 211-222) : 199 mnémoniques extraits dans le catalogue (`documentees_rm014`), avec leur nombre d'opérandes. Voir plus bas.

## ST (chapitre 12, p. 285-300)
- Structure `STContent/Line` (p. 285-286) : conforme. `OnlineEditType` : `STContent` supplémentaires inventoriés INCONNU.
- Éléments du langage (p. 287-288) : affectation `:=`, expressions, instructions (statements autonomes, hors expressions), constructions IF/CASE/FOR/WHILE/REPEAT/EXIT, commentaires `//`, `(* *)`, `/* */`.
- Table « Neutral Text Format » ST (p. 291-300) : 177 entrées (appels, fonctions, opérateurs, constructions) extraites dans le catalogue.

## Catalogue d'instructions sourcé (`documentees_rm014` dans `logix-types.json`)
Généré par `tools/extrait_instructions_rm014.py` (le manuel n'est pas dans le dépôt). Contient : mnémonique, forme (ST : appel/fonction/opérateur/construction), nombre d'opérandes, page. **Ne contient ni rôle lecture/écriture ni type de retour ni sémantique.**
- Les 31 instructions ladder à arité fixe du catalogue curé précédent ont la même arité que le manuel (test `Le_catalogue_cure_est_coherent_avec_le_manuel…`). JSR/SBR/RET : liste variable, non contrôlée.
- Effet mesuré sur données réelles : `MSO` (157 occurrences) et `GSV` (128) ne sont plus « inconnues » ; `COP`, `CONCAT`, `DTOS`, `SSV`, `MID`, `SIZE` sont désormais connues.
- **Écarts constatés entre le manuel et des exports réels** (version-dépendants, donc le manuel n'est PAS un oracle d'arité) : `MAJ` 17 opérandes réels contre 12 documentés, `MAM` 20 contre 13, `MAS` 9 contre 6, `MCLM` 22 contre 14 (instructions de mouvement, versions récentes) ; `MAVE` en ST : 2 arguments contre 3 (tableau `weight` facultatif, p. 234). Les écarts sont donc des AVERTISSEMENTS (IR-RLL-03, IR-ST-05), pas des erreurs.
- `XRP` (RLL) et `PIDE` (FBD/RLL) restent absents ou non vérifiés : `XRP` n'est dans aucune table RM014 (33 occurrences réelles) ; `PIDE` n'est que dans la table ST (appel à 1 argument).
- `MOVE` (renommage de MOV en v36 d'après la documentation en ligne) n'apparaît pas dans RM014 : la forme neutre est `MOV`.

## Blocs FBD (p. 248-255) et renommages v36
- 84 blocs FBD documentés (table « Default Operand and VisiblePins formats ») extraits dans `documentees_rm014.fbd` : ils établissent l'existence du bloc (PIDE, SNEG, RTOR…) ; les broches listées sont les broches **visibles par défaut**, pas la liste complète : aucune vérification de broche n'en est tirée. Le manuel comporte des coquilles (guillemet manquant pour RTOR, texte parasite pour SIN, ABS/COS coupés par un saut de page) : le nom est retenu, les broches illisibles valent null.
- Blocs du catalogue curé absents de la table : `MOV`, `JSR` (JSR est un élément de feuille à part, p. 237) : conservés mais NON vérifiés.
- **Renommages v36 :** 16 correspondances (voir `docs/MATRICE_COMPATIBILITE_MNEMONIQUES.md`). Tableau fourni par l'utilisateur, qui l'indique issu des pages Rockwell « Updated instruction mnemonics » (37.00 et 39.00) ; ces pages n'ont **pas** pu être lues par la session (refus du CDN, non contourné). Recoupé avec des extraits de recherche Rockwell (9 paires) et un export réel v36.00 (MOVE, GT, LT, LE). RM014 (édition fournie) donne encore les anciens noms en forme neutre.

## Corpus public L5Sharp (SFC et FBD réels) — provenance et résultats
- **Source** : dépôt public `https://github.com/tnunnink/L5Sharp`, licence MIT (en-tête « MIT License », copyright 2021, auteur du dépôt). Commit examiné : `c960ba1d471be44dae414928da17038e06661fcf` (2026-10-09), clone superficiel hors dépôt MGR ; **aucun fichier tiers n'est copié dans MGR**, seuls des comptages agrégés et des noms génériques sont consignés ici. Les attributs d'identité (propriétaire, noms) des fichiers ne sont pas reproduits.
- **Fichiers de développement** (chemins dans le dépôt source : `tests/L5Sharp.Tests.Samples/Routines/`) :

| Fichier | Octets | SHA-256 |
|---|---|---|
| `SFC.L5X` | 10850 | `dff0cd1e2d77f4ba2713359c49de8c842252ba578187bced0b48462732c9df6d` |
| `FBD.L5X` | 31575 | `8fff0ecb3ee76847df33aee9ec1d57e3eaed617ba95645f603648f0c268fab16` |

  Métadonnées d'en-tête déclarées : `SoftwareRevision="32.02"`, `TargetType="Routine"`, `ExportOptions="References NoRawData L5KData DecoratedData Context Dependencies …"`.
- **Ce que cela prouve et ne prouve pas** : les structures XML observées sont celles de fichiers *déclarés* exportés par Studio 5000 v32.02. **L'authenticité n'est pas démontrée** (source unique, un seul auteur, aucune provenance indépendante) et **aucune compilation dans Studio 5000 n'a été vérifiée**. Ces deux fichiers servent d'exemples de *développement* : ils ne constituent pas un corpus de validation indépendant.
- **Jeu tenu à l'écart** (non utilisé pour écrire les corrections de SFC/FBD) : les 43 autres L5X du même dépôt (types de données, instructions, modules, programmes, projets, rungs, tendances). Résultat agrégé après corrections : 43 fichiers, 27 importés (dont 2 avec au moins une ERREUR de diagnostic), **16 refusés explicitement** (15 exports partiels sans élément `Controller` — types de données, modules, rungs, instructions, tendances — et 1 export de type de données dont l'élément `Controller` est sans `Name`) : le refus est annoncé, rien n'est ignoré en silence, mais les exports partiels ne sont **pas pris en charge** (voir `docs/LIMITATIONS.md`). Ce jeu a révélé hors SFC/FBD une déclaration `Class="ProductDefined"` de types prédéfinis (223 occurrences dans un seul export de projet) traitée à tort comme doublon (IR-DUP-02) : corrigée (IR-DUP-03, avertissement) ; le jeu n'est donc plus « vierge » pour ce point.
- **Différences structure réelle / modèle, constatées et traitées** (reconnaissance syntaxique uniquement) :
  - SFC : condition de transition contenant une affectation `:=` (instruction, pas une expression) → conservée (instructions ST + accès) avec ERREUR IR-SFC-08 ; condition vide → AVERTISSEMENT.
  - FBD : tableau de `DEDT` nommé `StorageArray` (manuel : `Storage`) ; fonctions `BNOT__F`/`BAND__F` (suffixe `__F` non documenté) ; broches de `JSR` = noms des listes `In`/`Ret` ; opérande vide d'une `IRef` ; `TextBox` (avec `<Text>`) et `Attachment` désormais modélisés (nœud `ZONE_TEXTE`, lien `ATTACHEMENT`) au lieu d'être opaques ; fils placés avant les `TextBox` (le libellé de RM014 p. 228 sur l'ordre n'est pas confirmé par l'export réel).
  - Routine RLL exportée sans élément de contenu (routine `Prescan` d'AOI) → analysée comme vide ; routine sans `Type` (`Use="Reference"`) → OPAQUE avec raison explicite.
  - Éléments `Dependencies` et `SignatureHistory` : toujours INCONNU (conservés bruts, rien n'est perdu).
- **Niveaux** : reconnaissance syntaxique = acquise sur ces deux fichiers (plus aucune erreur de forme hormis la condition `:=`) ; compréhension sémantique = **non acquise** (sémantique d'exécution SFC, fonctions FBD, rôle des broches) ; qualification fonctionnelle = **aucune**.

