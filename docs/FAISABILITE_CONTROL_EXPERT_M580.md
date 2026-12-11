# Faisabilité de la génération d'un projet Control Expert M580 (standard et Hot Standby)

**Statut : étude de cadrage, EN ATTENTE DE RELECTURE INDÉPENDANTE. Aucun format cible n'est spécifié ni testé ; aucune génération n'est implémentée ; aucune importabilité n'est établie.** Rien ci-dessous ne doit être lu comme une capacité acquise. Exigences : EX-GEN-01..03, EX-HA-01..03, EX-CAT-01..03, EX-VND-02, EX-NOR-03 ; décisions D-03 (Control Expert/UDE/simulateur), D-04 (références CPU/firmware), D-06 (poste/CI Windows), D-05 (exports réels).

## 1. Ce qui est établi / non établi
| Sujet | Statut |
|---|---|
| Format XEF (projet Control Expert exporté) | **Pas de spécification publique complète** (prompt maître EX-GEN-01). Structure à établir *uniquement* à partir d'exports fictifs produits par Control Expert (aucun disponible dans le dépôt) |
| Format ZEF (archive) | Non étudié ; ne sera abordé que si le XEF seul ne suffit pas |
| Échange PLCopen XML avec Control Expert | **Non vérifié** : la prise en charge exacte (versions, éléments, limites) par la version de Control Expert visée doit être relevée dans la documentation Schneider ou par essai réel ; ne pas la supposer. PLCopen XML 2.01 ≠ IEC 61131-10 ; schémas via `ExternalSchemaStore` (D-12) |
| Importation/compilation réelles | **Impossible ici** : Control Expert est un logiciel Windows sous licence (D-03, D-06) ⇒ tout artefact généré reste « non importé » (R-04/R-06) |
| Profils CPU | BMEP58xxxx standard, BMEH58xxxx Hot Standby ; premier profil prévu BMEP582040 (D-04, à confirmer). Capacités mémoire/tâches/E-S à relever dans les documents constructeur, jamais estimées pour dimensionner (EX-CAT-03) |

## 2. Architecture visée (déjà conforme au noyau)
`IR universelle → moteur de migration (règles versionnées, diagnostics, preuves) → modèle cible neutre (POU, DDT, tâches MAST/FAST/AUX, variables) → sérialiseur de l'adaptateur Schneider (XEF/PLCopen)`. Le noyau ne connaît aucun nom constructeur (R-09) : tout le spécifique M580 vit dans un futur `Mgr.Adapters.ControlExpert`, déclarant ses capacités (ISourceAdapter/EX-ARC-03) avec niveau de qualification « non importé » par défaut. L'émetteur ST neutre (`IrStEmitter`) n'est qu'une brique de lecture : il n'est pas un générateur Control Expert.

## 3. Axes de conversion à spécifier avant toute génération (liste du prompt maître §IR, sans résolution inventée)
1. **Tâches** : continue/périodique/événementielle (Logix) → MAST/FAST/AUX/événements (M580), priorités, préemption, watchdog. L'IR porte déjà `IrTask` (RateMs, Priority, Watchdog lus, jamais par défaut).
2. **Adressage** : tags symboliques (Logix) → variables non localisées et `%MW`/`%M`/`%I`/`%Q` (M580), surtout pour Modbus/SCADA.
3. **Prescan/postscan** (Logix) vs premier cycle et démarrage à chaud/froid (M580) ; données du référentiel sémantique (prescan/postscan par instruction) à exploiter, extraction non relue.
4. **Types et conversions** : REAL 32 bits, promotions, troncatures (cf. `docs/INTERPRETE_ST.md`), ordre d'évaluation, chaînes, temps.
5. **Débordements/bits d'état** : S:V et défauts mineurs Logix vs comportement M580 : à relever, pas à deviner.
6. **Instructions** : correspondance instruction par instruction à partir du référentiel sémantique ; toute instruction sans équivalent *prouvé* ⇒ diagnostic « non migrable automatiquement » (jamais d'approximation). Safety/Motion/blocs protégés : inventoriés, jamais migrés (R-07).
7. **E/S, communications, SCADA** : hors première génération (ordre du prompt maître : ST → LD → FBD → SFC → mixtes → bibliothèques → E/S/comm → Hot Standby).

## 4. Redondance (EX-HA-01..03) — traitement natif, pas ajouté après coup
- **Modèle universel** (à créer dans l'IR/profil, EX-HA-01) : rôles (primaire/secondaire), synchronisation, mémoire transférée, basculement, resynchronisation, mode dégradé.
- **Source** : ControlLogix redondant ; **cibles V1** : standard→standard, redondant→Hot Standby, standard→Hot Standby ; redondant→standard bloqué sauf dérogation écrite (EX-HA-02).
- **À relever (non établi)** : ce que Logix transfère (tags/zone de données, tâches, E/S) vs la zone d'échange Hot Standby de M580 (variables échangées, taille, temps de cycle), temps de basculement garantis, limites de langages/instructions en HSBY. Les caractéristiques doivent venir de documents constructeur, jamais d'estimations.
- **Vérification** : la simulation ne remplace pas la qualification physique sur banc isolé (EX-HA-03, J10) ; essais physiques = dépendance matérielle D-xx.

## 5. Chantiers réalisables sans Control Expert (indépendants, à poursuivre)
1. Modèle cible neutre + règles de conversion versionnées, sous forme de données, avec diagnostics « non migrable » (testables sans logiciel Schneider).
2. Table d'équivalence d'instructions à partir du référentiel sémantique (la partie M580 nécessite les manuels Schneider : à fournir/autoriser, comme pour Rockwell).
3. Profil de redondance dans l'IR : **amorce faite** (`IrRedundancy` : `Enabled`/`KeepTestEditsOnSwitchOver` et attributs bruts lus de `RedundancyInfo`, diagnostics IR-RED-01/02/03 ; les corpus disponibles ne contiennent que `Enabled="false"`, aucun export redondant réel : D-05). Reste : rôles, éléments synchronisés, mémoire transférée.
4. Contrat d'équivalence (cycles, prescan, états internes) — voir `EquivalenceContract`.
5. Sérialisation PLCopen XML (D-12 : schémas fournis par l'utilisateur détenteur des droits ; validation XSD seule).

## 6. Blocages documentés (ne bloquent pas les chantiers du §5)
| Blocage | Dépendance | Effet |
|---|---|---|
| Aucun export XEF/ZEF de référence | D-05/D-03 | structure XEF non relevable ; génération XEF **non démarrée** |
| Pas de Control Expert / UDE / simulateur | D-03, D-06 | import et build réels impossibles ⇒ « non importé » |
| Manuels Schneider (instructions, M580, Hot Standby) non chargés | autorisation d'hôtes + fourniture | table d'équivalence et modèle HSBY incomplets |
| Licence IEC 61131-10 non confirmée | D-12 | schémas non intégrés ; chargeur local prêt |

## 7. Critères d'achèvement (J1b)
Un projet fictif généré, **importé et compilé réellement** dans Control Expert avec journal joint ; à défaut le jalon reste « bloqué D-03 ». Jusqu'à cette preuve, toute sortie porte la mention « non importée ».
