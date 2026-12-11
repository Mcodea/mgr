# Référentiel sémantique des instructions Logix (v0.1.0)

Fichier : `src/Mgr.Adapters.Logix/Catalog/logix-semantique.json` (ressource embarquée) ; API : `SemanticCatalog` (adaptateur Rockwell uniquement, R-09). Niveau : **documenté par le constructeur, extraction automatique non relue humainement, aucune qualification fonctionnelle** (R-12). Les trois niveaux restent distincts : reconnaissance syntaxique (catalogue RM014), compréhension sémantique documentée (ce référentiel), qualification fonctionnelle (aucune).

## Sources et provenance
| Id | Document | Origine | Empreinte SHA-256 du PDF |
|---|---|---|---|
| RM018B | 1756-RM018B-EN-P, novembre 2026 (« Logix 5000 Controllers General Instructions ») | téléversé par l'utilisateur | `4142ae29…4534f` |
| RM006Q | 1756-RM006Q-EN-P, novembre 2026 (« Advanced Process Control and Drives Instructions ») | téléversé par l'utilisateur | `09009d1c…4f62` |
| RM003Z | 1756-RM003Z-EN-P, septembre 2024 | **copie tierce** (distributeur nhp.com.au ; le miroir nhpnz.co.nz a le même hash `f7016d7c…c409`) | `f7016d7c2d9cdbf8c7910935db3b16b61d6f5ce82181ea9462ec74dd9bc7c409` |

- La copie RM003Z porte la référence de publication et la date dans son pied de page et ses métadonnées (créée en septembre 2024) ; **l'authenticité ne peut pas être comparée à l'hôte du constructeur** (accès refusé, non contourné). Elle n'est donc utilisée qu'en second rang (écarts entre générations, confirmation des renommages) ; en cas de désaccord, RM018B (fourni par l'utilisateur) prévaut.
- RM018B porte la même désignation de titre que RM003 (« Logix 5000 Controllers General Instructions ») sous la référence 1756-RM018 : il s'agit de l'édition courante ; RM003Z est la dernière édition 1756-RM003 lue. Le résumé des modifications de RM018B indique le retrait des références aux contrôleurs 5370/5570 et ajoute CompactLogix 5390.
- Les PDF ne sont **pas** dans le dépôt. Régénération : `tools/extrait_semantique_rm.py <pdf> <json> --edition "<réf>"` puis `tools/construit_referentiel_semantique.py <sortie> "id=extraction.json=0=origine" …`.
- **Structure seule (D-11, validé par l'utilisateur)** : aucune phrase des manuels n'est dans le dépôt. Les actions d'exécution sont reformulées en codes et paramètres techniques (`effets`, `copie`, `formule` symbolique, `renvoi`, `aucune_action`…) ; ce qui ne se ramène pas à un patron reçoit `non_reformule` + une **référence de page** (information non recopiée : à traiter comme non spécifiée). Les descriptions d'opérandes ne sont pas conservées ; le rôle en est déduit prudemment (nom `Dest*`/`Source*` ou formulation de la description, champ `role_base`) ou reste `null`. Les conditions de défaut non symboliques ne sont pas recopiées (type et code conservés + référence).

## Contenu par instruction et par édition
Page, langages listés/non disponibles, drapeaux d'état arithmétique (valeur du manuel, ex. « Conditional »), tables d'opérandes par langage et par variante (nom, types, format, rôle + base du rôle), membres de structure avec rôle `table_manuel` (entrée/sortie/entrée-sortie) lorsque la table du manuel le porte, conditions d'exécution par langage (Prescan, Postscan, rung-condition-in vrai/faux, Normal Scan, first scan/run…) avec actions reformulées (voir ci-dessus), défauts majeurs/mineurs (type, code), contrôle croisé de l'arité ladder avec RM014, écarts entre éditions.

## Chiffres (extraction automatique)
- 199 mnémoniques ; RM018B 132, RM003Z 141, RM006Q 56 (dont PIDE, ALM, DEDT, FGEN, MAVE… en FBD/ST).
- Conditions d'exécution extraites : 116 instructions (RM018B), prescan/postscan documentés pour 116 ; défauts (type, code) pour 34.
- Contrôle croisé RM014 (arité ladder) sur RM018B : 80 concordantes, 6 divergentes « à relire », 25 non comparables. Les divergences (ALMA, ALMD, JSR/RET, PID, SQL, TAN/TRN…) sont soit des écarts réels entre manuels, soit des défauts d'extraction : **aucune n'est tranchée automatiquement**.
- Écarts entre générations (RM003Z → RM018B) : 105 mnémoniques avec au moins un écart (exécution 63, opérandes 69, drapeaux 40, défauts 21) — statut « écart d'édition OU d'extraction : à relire ». Familles absentes de RM018B mais présentes en RM003Z : instructions ASCII (ABL, ACB, ACL, AHL, ARD, ARL, AWA, AWT), BPT, TPT, JXR ; nouvelles en RM018B : DTOS, LOWER. « Absente d'une édition » signifie « non documentée dans ce manuel » et **non** « retirée des produits ».
- Prescan/postscan : de nombreuses instructions documentent « N/A » (aucune action) ; d'autres décrivent des actions (ex. TON : `.EN`, `.TT`, `.DN` à faux, `.ACC` à zéro au prescan et au postscan ; OTE : bit de donnée à faux).

## Ce qui n'est PAS établi (ne pas combler)
- **Rôles lecture/écriture des opérandes ladder** : le manuel n'a pas de colonne de rôle. Le rôle est déduit prudemment (nom ou description reformulée, base tracée) ; il reste `null` quand la description ne le dit pas (ex. pseudo-opérandes Preset/Accum). Heuristique non relue : à confirmer par relecture humaine avant usage normatif.
- Types de retour, comportement aux limites (débordement, NaN, division par zéro hors tables de défauts), états internes non listés dans les tables d'exécution, ordre d'évaluation, effets des instructions de mouvement/E-S (non couvertes : manuels de mouvement et d'E/S non chargés ; MAJ, MAM… absentes).
- Disponibilité par CPU/firmware/langage : seule la mention « not available in … » et la liste des langages des manuels sont reprises ; la matrice par version de Logix Designer n'est pas établie (tableaux d'appendice non extraits).
- Les 8 sous-sections de PID et les tables de paramètres de RM006Q (valeurs valides/par défaut) ne sont pas extraites (en-têtes multi-lignes).
- Exactitude de l'extraction : contrôlée à la main sur TON, OTE, COS, MOVE, ADD (voir `SemanticCatalogTests`) ; le reste n'est pas relu.
