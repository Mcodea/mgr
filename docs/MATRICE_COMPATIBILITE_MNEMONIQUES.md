# Matrice de compatibilité des mnémoniques Logix (renommages v36)

Généré à partir de `src/Mgr.Adapters.Logix/Catalog/logix-types.json` (section `renommages_v36`). Particularité **de l'adaptateur Rockwell** : le noyau universel n'en sait rien (R-09).

**Provenance :** Tableau des 16 correspondances fourni par l'utilisateur, qui l'indique issu des pages Rockwell « Updated instruction mnemonics » (Studio 5000 Logix Designer 37.00 et 39.00). Ces pages n'ont PAS pu être lues directement par la session (CDN du constructeur : accès refusé aux clients automatisés) ; recoupement partiel avec des extraits de recherche Rockwell (EQ, GT, LT, MOVE, LIMIT, NE, SQRT, TRUNC, EXPT) et avec un export réel utilisant MOVE. Motif cité : alignement sur IEC 61131-3 et PLCopen. Un renommage ne démontre PAS l'équivalence sémantique.

| Ancien (≤ v35) | Nouveau (≥ v36) | Opérandes ladder (source) | FBD (type de bloc) | Confirmation par manuel officiel (RM018B, p. PDF) |
|---|---|---|---|---|
| `ACS` | `ACOS` | 2 (RM014 p. 212) | bloc connu | confirmé p. 673 |
| `ASN` | `ASIN` | 2 (RM014 p. 212) | bloc connu | confirmé p. 678 |
| `ATN` | `ATAN` | 2 (RM014 p. 212) | bloc connu | confirmé p. 683 |
| `TOD` | `TO_BCD` | 2 (RM014 p. 221) | bloc connu | confirmé p. 722 |
| `FRD` | `BCD_TO` | 2 (RM014 p. 215) | bloc connu | confirmé p. 727 |
| `EQU` | `EQ` | 2 (catalogue curé, confirmé RM014) | bloc connu | confirmé p. 309 |
| `GRT` | `GT` | 2 (catalogue curé, confirmé RM014) | bloc connu | confirmé p. 320 |
| `GEQ` | `GE` | 2 (catalogue curé, confirmé RM014) | bloc connu | confirmé p. 328 |
| `LEQ` | `LE` | 2 (catalogue curé, confirmé RM014) | bloc connu | **contradiction** : le manuel dit « LES to LE » (p. 345), non résolue |
| `LES` | `LT` | 2 (catalogue curé, confirmé RM014) | bloc connu | confirmé p. 338 |
| `LIM` | `LIMIT` | 3 (RM014 p. 216) | bloc connu | confirmé p. 353 |
| `MOV` | `MOVE` | 2 (catalogue curé, confirmé RM014) | bloc connu | confirmé p. 468 |
| `NEQ` | `NE` | 2 (catalogue curé, confirmé RM014) | bloc connu | confirmé p. 368 |
| `SQR` | `SQRT` | 2 (RM014 p. 220) | bloc connu | confirmé p. 416 |
| `TRN` | `TRUNC` | 2 (RM014 p. 221) | bloc connu | confirmé p. 739 |
| `XPY` | `EXPT` | 3 (RM014 p. 222) | bloc connu | confirmé p. 716 |

## Règles appliquées
- Le mnémonique **tel qu'écrit dans la source** est conservé (IR, inventaire, traçabilité) ; l'adaptateur expose seulement une **identité interne commune** (`TypeCatalog.SemanticIdentity`, = ancien nom) comme *hypothèse de travail*.
- **Aucune équivalence sémantique n'est affirmée** : signatures, types, effets de bord, conditions d'exécution et comportements aux limites ne sont pas vérifiés (RM003 absent). Le nouveau nom reçoit l'arité de l'ancien : non vérifié.
- Version : un nouveau nom dans un export < v36, ou un ancien nom dans un export ≥ v36, donne un AVERTISSEMENT (IR-RLL-10 ladder, IR-FBD-12 FBD), jamais un rejet. Version illisible : rien n'est supposé.
- Langages : ladder appliqué (corroboré par un export réel v36.00 utilisant MOVE, GT, LT, LE) ; FBD appliqué aux types de bloc **par analogie, non vérifié** ; ST non appliqué (la table ST de RM014 utilise déjà ACOS, ASIN, ATAN).
- **Disponibilité par CPU, firmware, langage : non vérifiée** (aucune source lue ne la précise).

## Tests
`RenommagesV36Tests`, `RenommagesV36FbdTests` (reconnaissance ancien/nouveau, arité, version, non-régression, identité).

## Confirmation par les manuels Rockwell lus (session 21)
- RM018B (novembre 2026, fourni par l'utilisateur) et RM003Z (septembre 2024, copie tierce) contiennent, sur la page de chaque instruction, la phrase « In Logix Designer version 36, the mnemonic for this instruction changed from X to Y ». Elle confirme **15 des 16 paires** (le tableau fourni par l'utilisateur est donc recoupé par le constructeur lui-même).
- **Contradiction non résolue pour LE** : les deux manuels écrivent « changed from LES to LE » (la même ancienne valeur que pour LT) alors que RM014 et le tableau fourni donnent `LEQ`. Probable coquille éditoriale du constructeur ; **non tranché** (l'ancien mnémonique `LEQ` reste retenu, source : RM014 + tableau utilisateur).
- Les manuels utilisent déjà les **nouveaux** noms ; RM014 (forme « neutral text ») utilise encore les anciens.
