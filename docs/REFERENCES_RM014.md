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
