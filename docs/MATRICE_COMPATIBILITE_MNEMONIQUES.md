# Matrice de compatibilité des mnémoniques Logix (renommages v36)

Généré à partir de `src/Mgr.Adapters.Logix/Catalog/logix-types.json` (section `renommages_v36`). Particularité **de l'adaptateur Rockwell** : le noyau universel n'en sait rien (R-09).

**Provenance :** Tableau des 16 correspondances fourni par l'utilisateur, qui l'indique issu des pages Rockwell « Updated instruction mnemonics » (Studio 5000 Logix Designer 37.00 et 39.00). Ces pages n'ont PAS pu être lues directement par la session (CDN du constructeur : accès refusé aux clients automatisés) ; recoupement partiel avec des extraits de recherche Rockwell (EQ, GT, LT, MOVE, LIMIT, NE, SQRT, TRUNC, EXPT) et avec un export réel utilisant MOVE. Motif cité : alignement sur IEC 61131-3 et PLCopen. Un renommage ne démontre PAS l'équivalence sémantique.

| Ancien (≤ v35) | Nouveau (≥ v36) | Opérandes ladder (source) | FBD (type de bloc) |
|---|---|---|---|
| `ACS` | `ACOS` | 2 (RM014 p. 212) | bloc connu |
| `ASN` | `ASIN` | 2 (RM014 p. 212) | bloc connu |
| `ATN` | `ATAN` | 2 (RM014 p. 212) | bloc connu |
| `TOD` | `TO_BCD` | 2 (RM014 p. 221) | bloc connu |
| `FRD` | `BCD_TO` | 2 (RM014 p. 215) | bloc connu |
| `EQU` | `EQ` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `GRT` | `GT` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `GEQ` | `GE` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `LEQ` | `LE` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `LES` | `LT` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `LIM` | `LIMIT` | 3 (RM014 p. 216) | bloc connu |
| `MOV` | `MOVE` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `NEQ` | `NE` | 2 (catalogue curé, confirmé RM014) | bloc connu |
| `SQR` | `SQRT` | 2 (RM014 p. 220) | bloc connu |
| `TRN` | `TRUNC` | 2 (RM014 p. 221) | bloc connu |
| `XPY` | `EXPT` | 3 (RM014 p. 222) | bloc connu |

## Règles appliquées
- Le mnémonique **tel qu'écrit dans la source** est conservé (IR, inventaire, traçabilité) ; l'adaptateur expose seulement une **identité interne commune** (`TypeCatalog.SemanticIdentity`, = ancien nom) comme *hypothèse de travail*.
- **Aucune équivalence sémantique n'est affirmée** : signatures, types, effets de bord, conditions d'exécution et comportements aux limites ne sont pas vérifiés (RM003 absent). Le nouveau nom reçoit l'arité de l'ancien : non vérifié.
- Version : un nouveau nom dans un export < v36, ou un ancien nom dans un export ≥ v36, donne un AVERTISSEMENT (IR-RLL-10 ladder, IR-FBD-12 FBD), jamais un rejet. Version illisible : rien n'est supposé.
- Langages : ladder appliqué (corroboré par un export réel v36.00 utilisant MOVE, GT, LT, LE) ; FBD appliqué aux types de bloc **par analogie, non vérifié** ; ST non appliqué (la table ST de RM014 utilise déjà ACOS, ASIN, ATAN).
- **Disponibilité par CPU, firmware, langage : non vérifiée** (aucune source lue ne la précise).

## Tests
`RenommagesV36Tests`, `RenommagesV36FbdTests` (reconnaissance ancien/nouveau, arité, version, non-régression, identité).
