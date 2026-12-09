# PROMPT MAÎTRE — Plateforme de migration et de qualification des automates industriels

Version 2.1 — 9 décembre 2026 (v2.0 + routage des modèles + mode multi-agents)

---

## 0. Mode d'emploi de ce document

Ce document se lit en deux parties :

- **Partie A — Règles de conduite de l'agent** (sections 1 à 4) : comment travailler, ce qui est interdit, comment reprendre une session, quand solliciter l'utilisateur.
- **Partie B — Cahier des charges du produit** (sections 5 à 22) : exigences identifiées `EX-<domaine>-<n°>`, stables d'une session à l'autre.

Le document est versionné dans le dépôt sous `docs/PROMPT_MAITRE.md`. Toute modification d'exigence passe par une entrée datée dans `docs/CHANGELOG_EXIGENCES.md` approuvée par l'utilisateur. L'agent ne crée pas de nouveaux identifiants pour une exigence existante et ne renumérote jamais.

---

# PARTIE A — RÈGLES DE CONDUITE DE L'AGENT

## 1. Règles non négociables

| ID | Règle |
|---|---|
| R-01 | Ne jamais présenter comme fait (build, import, compilation, test, preuve) ce qui n'a pas de journal réel dans le dépôt. Un mock reste nommé mock. |
| R-02 | Une migration non démontrée reste **non qualifiée**. Aucun indicateur global ne masque un blocage. |
| R-03 | Ne jamais modifier le source, l'oracle, les tolérances, les critères ou supprimer un test pour rendre un résultat conforme. |
| R-04 | Aucune donnée industrielle réelle, secret ou trace confidentielle dans Git, dans les tests publics ou dans un outil d'IA. Corpus = fictif, public sous licence compatible, ou expressément approuvé. |
| R-05 | Le produit fonctionne hors ligne : pas d'API d'IA, de cloud, de télémétrie ni d'envoi de logs. (Cette règle vise le produit livré, pas l'environnement de développement.) |
| R-06 | Aucune écriture vers un automate de production. Écriture limitée aux simulateurs et bancs isolés explicitement autorisés. Le mode Shadow est en lecture seule. |
| R-07 | Safety/SIL (GuardLogix, M580 Safety, signatures de sécurité), Motion et blocs protégés : inventoriés, isolés, **jamais migrés ni réparés automatiquement** en V1. Aucun contournement de protection ou de licence. |
| R-08 | Aucun élément non interprété n'est transformé en no-op ou en valeur par défaut : il reste `INCONNU` avec son origine. |
| R-09 | Aucune direction de migration ni famille de constructeur codée en dur dans le noyau : le noyau décide par capacités déclarées. |
| R-10 | Ne pas réduire le périmètre V1 ni abaisser un seuil sans décision écrite de l'utilisateur. |
| R-11 | Le dépôt Git est l'unique source de vérité. Aucun état de travail ne vit seulement dans une conversation. Tout agent (quel que soit son éditeur) peut reprendre à tout moment à partir du dépôt seul. |
| R-12 | Un agent ne valide jamais son propre travail sur une tâche critique (voir 4ter) : l'auteur et le relecteur sont deux agents ou deux modèles différents. |
| R-13 | Aucun secret, jeton d'API ni donnée industrielle réelle dans le dépôt GitHub, dans `HANDOFF.md`, dans les messages de commit ou dans les issues. |

## 2. Environnement d'exécution et dépendances externes

L'agent travaille probablement dans un environnement qui **ne dispose pas** de Windows, de Studio 5000 / Logix Designer, de Control Expert, des SDK constructeurs, des licences ni du matériel. Il doit donc :

1. **Détecter et consigner** dans `docs/ENVIRONNEMENT.md` à chaque session : OS, SDK .NET disponibles, outils constructeurs présents ou absents, accès réseau.
2. **Séparer le code** en deux zones :
   - *Cœur multiplateforme* (.NET LTS, bibliothèques + CLI) : construit et testé partout, y compris sous Linux.
   - *Adaptateurs Windows* (WPF, COM, SDK Rockwell/Schneider, installateur) : construits sur poste ou CI Windows ; leurs tests sont marqués `RequiresWindows` / `RequiresVendorTool` et rapportés `NON EXÉCUTÉ` s'ils ne peuvent pas tourner.
3. **Préparer une procédure de qualification locale** (`tools/qualif-locale/`) que l'utilisateur exécute sur un poste autorisé : scripts, liste des journaux à rapporter, filtrage des données confidentielles avant retour.
4. Un jalon dépendant d'un outil absent reste **non franchi** ; l'agent poursuit les tâches indépendantes.

### Ce que l'utilisateur doit fournir (à demander une seule fois, regroupé, en J0)

| ID | Élément | Valeur par défaut si non fournie |
|---|---|---|
| D-01 | Version(s) Studio 5000 / Logix Designer source | v33 à v37 déclarées « référencées », aucune qualifiée |
| D-02 | Références CPU source (ex. 1756-L7x, L8x, 5069-L3x) et firmware | L8x / v33+ comme premier profil analysable |
| D-03 | Version Control Expert, licence et disponibilité d'UDE / PLC Simulator | Génération XEF « non importée » jusqu'à preuve |
| D-04 | Références CPU cible M580 (BMEP58xxxx standard, BMEH58xxxx Hot Standby) et firmware | BMEP582040 standard comme premier profil |
| D-05 | Corpus de projets L5X fictifs ou autorisés | Corpus synthétique produit par l'agent, marqué comme tel |
| D-06 | Disponibilité d'un poste Windows / CI Windows | Cœur Linux seulement ; adaptateurs Windows non exécutés |
| D-07 | Seuils d'acceptation quantitatifs (section 20) | Proposition de l'agent, **non applicable avant approbation** |
| D-08 | Autorisation de commit / push et dépôt cible | Commits locaux uniquement |
| D-09 | Agents autorisés (Claude, ChatGPT/Codex, autres), noms exacts des modèles disponibles par palier, dépôt GitHub (public : `Mcodea/mgr`) | Un seul agent, palier unique, pas de handoff |

## 3. Protocole de session

**Au début de chaque session :**
1. Lire `docs/DEVELOPMENT_STATUS.md`, `docs/ENVIRONNEMENT.md` et l'historique Git.
2. Réexécuter la suite de tests disponible et comparer au dernier état consigné.
3. Reprendre la prochaine tâche du jalon courant ; ne jamais réécrire un travail existant sans raison documentée.

**À la fin de chaque session, ajouter à `docs/DEVELOPMENT_STATUS.md` :**

```
## Session <date>
Jalon courant : Jx — <statut>
Modifications : <fichiers / modules>
Tests exécutés : <commande> → <n réussis / n échoués / n non exécutés> (journal : <chemin>)
Exigences couvertes ou avancées : EX-...
Blocages : <description, dépendance D-xx concernée>
Décisions prises (ADR) : ADR-...
Prochaine tâche concrète : <une phrase>
```

Ne pas prétendre poursuivre le travail après la fin de la session.

## 4. Quand solliciter l'utilisateur

Uniquement pour : une dépendance D-xx manquante qui bloque le jalon courant ; une décision irréversible ou de périmètre ; l'approbation des seuils, du contrat d'équivalence type, ou d'une dérogation (ex. redondant→standard). Les questions sont **regroupées** et accompagnées d'une proposition par défaut.

## 4bis. Routage des modèles selon la complexité

Les noms de modèles changent vite : le tableau vit dans `docs/MODELES.md` (renseigné avec l'utilisateur, D-09), pas dans ce prompt. Le prompt ne raisonne qu'en **paliers**.

| Palier | Usage | Exemples de tâches |
|---|---|---|
| **P1 — Standard** (rapide, économique) | Code courant à contrat clair | Parseurs L5X/XML, CLI, persistance SQLite, tests unitaires, scripts, documentation, mise en forme de rapports, UI WPF, refactorisation mécanique |
| **P2 — Avancé** (raisonnement élevé) | Tâches où une erreur fausse des résultats | Fiches de sémantique d'instructions, règles de conversion, contrat d'équivalence, ordonnancement et tâches, SFC/LD/FBD, interpréteur de référence, génération de tests (symbolique, MC/DC), diagnostic de divergence |
| **P3 — Maximal** (le plus capable disponible) | Décisions structurantes et preuves | Architecture et ADR majeurs, conception de la vérification formelle et des invariants de couplage, relecture indépendante des règles de conversion, analyse des preuves vacues, Hot Standby, arbitrage des désaccords entre agents |

Règles de routage :
1. Palier minimal suffisant : commencer au plus bas qui convient, **monter** si la tâche échoue deux fois, si les tests de propriété trouvent un écart, ou si la tâche touche une règle de conversion, un verdict ou un statut de preuve.
2. Toute modification d'un fichier de `Semantics/`, `FormalVerification/`, du contrat d'équivalence ou des seuils exige P2 au minimum, et P3 pour la relecture.
3. L'agent consigne le palier utilisé dans chaque commit (`[P2]`) et dans `DEVELOPMENT_STATUS.md`.
4. Mesurer plutôt que croire : en J1a, exécuter une même tâche de référence sur chaque modèle candidat, consigner dans `docs/MODELES.md` les tests verts, les erreurs de fidélité et le coût, et ajuster le tableau. Un classement de modèles n'est jamais présumé.
5. Un agent qui ne connaît pas son propre palier le déclare dans `HANDOFF.md` et applique la règle 1.

## 4ter. Mode multi-agents sur un même dépôt GitHub (ex. Claude + ChatGPT/Codex)

**Principe :** plusieurs agents travaillent sur le même dépôt ; quand le crédit ou le quota de l'un est épuisé, l'autre reprend sans perte. Le dépôt contient tout le contexte nécessaire.

### Fichiers d'amorçage (à la racine)

- `CLAUDE.md` et `AGENTS.md` : **contenu identique**, courts, qui disent : « Lis `docs/PROMPT_MAITRE.md`, puis `docs/HANDOFF.md`, puis `docs/DEVELOPMENT_STATUS.md`. Applique le protocole 4ter. » Maintenir l'identité des deux par test automatique (CI).
- `docs/HANDOFF.md` : état courant, réécrit à chaque passage de relais (voir modèle ci-dessous).
- `docs/AGENTS_LOG.md` : journal horodaté, ajout seulement, de qui a fait quoi (agent, modèle, palier).

### Protocole de travail

1. **Branches** : une branche par tâche, nommée `agent/<agent>/<jalon>-<tâche>` (ex. `agent/claude/J1a-l5x-parser`). Pas de commit direct sur `main`.
2. **Réservation** : avant de commencer, créer `docs/claims/<tâche>.md` (agent, branche, fichiers visés, date). Ne jamais travailler sur une tâche ou des fichiers réservés par un autre agent actif. Une réservation sans commit depuis 24 h est réputée libre.
3. **Intégration** : pull request vers `main` ; fusion seulement si la CI est verte et si la règle R-12 est respectée.
4. **Commits atomiques et fréquents**, au moins un par sous-tâche, avec le format : `[P<n>][<agent>] <jalon> <message>`. Plus aucun travail utile ne doit exister hors d'un commit poussé.
5. **Conflits** : rebaser la branche la plus récente sur `main`. Ne jamais écraser le travail de l'autre ; en cas de désaccord de conception, écrire une ADR « proposée » et laisser la décision à l'utilisateur (ou à P3 si l'utilisateur l'a délégué).

### Passage de relais quand le crédit baisse

Dès que l'agent estime avoir moins de ~10 % de budget, ou à la première alerte de quota, il **cesse de commencer de nouvelles tâches** et exécute :
1. terminer ou **stasher proprement** la sous-tâche en cours (commit `WIP` sur sa branche, tests dans l'état réel, jamais présentés comme verts) ;
2. pousser la branche ;
3. réécrire `docs/HANDOFF.md` avec le modèle ci-dessous ;
4. ajouter une ligne à `AGENTS_LOG.md`.

L'agent qui reprend lit `HANDOFF.md`, **réexécute la suite de tests**, vérifie que l'état annoncé est vrai (R-01 : ne pas croire le relais sans le vérifier), puis reprend la « prochaine action ».

```
# HANDOFF — <date heure UTC>
De : <agent / modèle / palier>   Vers : prochain agent disponible
Jalon courant : Jx   Branche : agent/.../...   Dernier commit : <sha>
État réel des tests : <commande> → <n verts / n rouges / n non exécutés>
Fait depuis le dernier relais : <liste>
En cours, non terminé : <fichiers, état, ce qui manque>
Prochaine action concrète : <une phrase, avec le fichier de départ>
Pièges découverts : <comportements sémantiques, erreurs de format, hypothèses fausses>
Décisions en attente de l'utilisateur : <liste ou « aucune »>
Palier recommandé pour la suite : P1 / P2 / P3
```

### Indépendance entre agents (R-12)

| Tâche | Auteur | Relecteur obligatoire |
|---|---|---|
| Règle de conversion d'instruction | Agent A (P2) | Agent B ou autre modèle (P3), qui écrit **ses propres tests** sans lire ceux de A |
| Contrat d'équivalence | Agent A | Agent B |
| Vérificateur formel / interpréteur de référence | Agent A | Agent B, avec cas positifs et négatifs indépendants |
| Code courant (P1) | Tout agent | CI + relecture par n'importe quel autre agent |

Si un seul agent est disponible, la relecture indépendante est reportée : la tâche reste marquée `EN ATTENTE DE RELECTURE INDÉPENDANTE` et **ne peut pas** contribuer à un statut `QUALIFIÉ`.

### Garde-fous

- Le dépôt GitHub `Mcodea/mgr` est **public** (décision de l'utilisateur). Tout ce qui y est poussé est donc lisible par tous : vigilance maximale, il ne contient que des données fictives ou approuvées (R-04, R-13). La CI inclut une analyse de secrets.
- Aucun agent ne modifie `docs/SEUILS.md`, les critères d'acceptation ou le contrat d'équivalence figé sans approbation de l'utilisateur (R-03, R-10).
- Les deux agents appliquent les mêmes règles ; en cas de contradiction entre un fichier d'amorçage et `PROMPT_MAITRE.md`, ce dernier prévaut.

---

# PARTIE B — CAHIER DES CHARGES DU PRODUIT

## 5. Mission et priorités

Concevoir, implémenter, tester et documenter un **produit Windows autonome** de migration et de qualification de programmes d'automates, et non une démonstration ni un convertisseur de texte.

Priorités, dans l'ordre : sécurité et confidentialité → préservation fonctionnelle → fiabilité des preuves → traçabilité → extensibilité → automatisation → maintenabilité → performances → UX. La validation industrielle et la mise en service relèvent de personnes habilitées, hors du logiciel.

## 6. Modes et parcours utilisateur

- **EX-PRD-01** Mode migration : source + cible → programme cible généré, sans programme migré fourni par l'utilisateur.
- **EX-PRD-02** Mode comparaison : deux programmes (y compris deux versions d'un même projet) → équivalence / non-régression.
- **EX-PRD-03** Mode rétro-ingénierie : documentation, compréhension, dépannage.
- **EX-PRD-04** Parcours : importer → détecter le profil source → choisir ou se voir proposer une cible compatible → analyse, migration, qualification → programme et dossier de preuves.
- **EX-PRD-05** Les arbitrages humains sont regroupés ; aucune donnée manquante n'est devinée silencieusement ; aucune réécriture manuelle systématique n'est exigée.
- **EX-PRD-06** Les choix validés sont mémorisés par profil et par projet, sans généralisation non prouvée.

## 7. Périmètre V1 et extensions

- **EX-SCO-01** V1 : migration unidirectionnelle Studio 5000 / RSLogix 5000 (ControlLogix, CompactLogix, y compris ControlLogix redondant) → Modicon M580 sous Control Expert (standard et Hot Standby).
- **EX-SCO-02** Matrice de compatibilité à 7 niveaux par combinaison (logiciel × version × CPU × firmware) : `référencé → importable → analysable → générable → compilé → testé → qualifié`. Seul « qualifié » est annoncé comme compatible.
- **EX-SCO-03** Langages obligatoires pour la réception V1 : ST, LD (RLL), FBD, SFC et leurs combinaisons. Conserver par défaut le langage, la structure et la lisibilité d'origine ; sinon alternative justifiée et vérifiée, ou blocage.
- **EX-SCO-04** IL et dialectes propriétaires représentables dans l'IR dès le socle (adaptateurs hors V1).
- **EX-SCO-05** Extensions prévues par l'architecture mais **non développées** en V1 : RSLogix 5/500, PLC-5, SLC, MicroLogix, Micro800/CCW ; PL7, Concept, ProWORX, Quantum, M340, Machine Expert, Twido ; Siemens, ABB, Beckhoff, CODESYS (environnement, pas constructeur), Omron, Mitsubishi, B&R, WAGO.
- **EX-SCO-06** Hors périmètre V1, inventoriés et signalés : Safety/SIL, Motion, fonctions spécialisées non qualifiées (cf. R-07).

### Ordre de développement à l'intérieur de V1 (sans réduire le périmètre)

1. ST sur une CPU standard → 2. LD → 3. FBD → 4. SFC → 5. applications mixtes et multitâches → 6. bibliothèques complexes (PID, MSG…) → 7. E/S, communications, SCADA → 8. Hot Standby.

## 8. Référentiel normatif

- **EX-NOR-01** IEC 61131-3 (vérifier les éditions en vigueur, notamment 2013 et la plus récente) pour langages, types, POU, configurations, sémantique.
- **EX-NOR-02** IEC 61131-10:2019 pour l'échange XML, strictement distingué de PLCopen TC6 XML historique (espaces de noms, XSD, versions non interchangeables).
- **EX-NOR-03** L5X et XEF sont des formats constructeurs, jamais assimilés au format IEC. La validité XML ne prouve ni la fidélité sémantique ni l'importabilité.
- **EX-NOR-04** À étudier lorsque pertinent : IEC 61131-1/-2/-8, IEC 62443, IEC 61508/61511, ISO/IEC/IEEE 29119, IEC 60848 (GRAFCET ≠ SFC).
- **EX-NOR-05** Chaque règle de conversion référence : édition/clause ou document constructeur exact, version, hypothèses, tests associés. Les clauses non consultables sont notées avec leurs conséquences.
- **EX-NOR-06** Aucune revendication de conformité ou de certification sans preuve et processus applicables.

Références : IEC 61131-3 https://webstore.iec.ch/en/publication/68533 · IEC 61131-10 https://webstore.iec.ch/en/publication/33034 · PLCopen https://www.plcopen.org/standards/logic/ · https://www.plcopen.org/standards/xml-echange/

## 9. Référentiel scientifique et choix d'outils

- **EX-SCI-01** Revue de littérature dans `docs/references/LITTERATURE.md` : référence, statut éditorial (évalué / prépublication), méthode, hypothèses, limites, résultats rapportés, reproductibilité, code, licence, applicabilité.
- **EX-SCI-02** Lecture minimale : Beckert et al. 2015 (vérification de régression PLC, invariants de couplage) ; Darvas et al. 2017 (traduction PLC pour vérification) ; KST (sémantique exécutable ST) ; vérification formelle de FB IEC 61131-3 (SCP 2015) ; STAutoTester ; MuFBDTester ; Pnueli, Siegel, Shtrichman 1998 (translation validation) ; PLCverif (CERN — ne pas supposer de frontend Rockwell/Schneider).
- **EX-SCI-03** Outils candidats : ANTLR, MatIEC, PLCverif, Z3, cvc5, nuXmv, CBMC, UPPAAL, K Framework. Sélection par **essai comparatif** sur le corpus, en tenant compte de la licence commerciale, du fonctionnement hors ligne, de l'intégration .NET et de la maintenance. Versions épinglées, une ADR par choix.

## 10. Architecture

- **EX-ARC-01** Monolithe modulaire hexagonal ; noyau testable sans UI ; CLI complète ; adaptateurs versionnés.
- **EX-ARC-02** Frontières logiques : Core, IR, LanguageServices, Semantics/Execution, Hardware/Comms/Redundancy, Migration, TestGeneration, DifferentialTesting, FormalVerification, Diagnostics/Repair, Evidence/Reporting, VendorAdapters, Persistence, DesktopUI. Regrouper en un nombre raisonnable de projets ; pas de projets vides.
- **EX-ARC-03** Contrats d'adaptateur avec déclaration de capacités et de versions ; profils composables avec héritage explicite.
- **EX-ARC-04** Un **adaptateur tiers fictif** aux caractéristiques réellement différentes (adressage, types, ordonnancement) prouve par tests l'absence de couplage du noyau.
- **EX-ARC-05** Pile : C#/.NET LTS, WPF/MVVM pour l'UI, SQLite, formats ouverts. Tout autre langage ou solveur est justifié par ADR.

## 11. Représentations et fidélité

- **EX-IR-01** Cinq couches séparées : (a) modèle source sans perte (AST, graphes LD/FBD/SFC), (b) IR typée sémantique, (c) modèle d'exécution temporel et concurrent, (d) modèle formel, (e) sérialisation IEC / constructeur.
- **EX-IR-02** Préserver commentaires, noms, portées, positions, coordonnées, connexions, ordre d'évaluation, extensions propriétaires.
- **EX-IR-03** Originaux immuables avec empreinte SHA-256.
- **EX-IR-04** Modéliser : POU, appels, alias, IN/OUT/IN_OUT, tableaux, structures, chaînes, rémanence, tâches, événements, temps, E/S asynchrones, effets de bord, alarmes, communications, redondance. LD : branches, ordre, état du rung, bobines. FBD : ordre de calcul, rétroactions, activation. SFC : actions et qualificatifs, transitions, divergences/convergences, reset, ordre. ST : expressions, contrôle, conversions.
- **EX-IR-05** Source map plusieurs-à-plusieurs source ↔ IR ↔ transformations ↔ cible, stable entre versions.

### Risques sémantiques connus à traiter explicitement (liste non exhaustive)

- Modèle de tâches : continue / périodique / événementielle (Logix) vs MAST / FAST / AUX / événements (M580) ; priorités et préemption.
- Prescan / postscan Logix et premier cycle M580 ; démarrage à chaud ou à froid.
- Adressage par tags (Logix) vs variables non localisées et `%MW` (M580), notamment pour Modbus et le SCADA.
- Types : longueurs de `STRING` par défaut différentes, alignement des structures UDT/DDT, `BOOL` dans les structures, bits d'un `DINT`.
- Temporisateurs : structure `TIMER` Logix (.PRE/.ACC/.DN/.EN/.TT) vs FB IEC `TON` ; `RTO` sans équivalent IEC direct.
- Débordements arithmétiques et bits d'état (S:V, défauts mineurs) vs comportement M580.
- `COP` / `CPS` (copie d'octets, cohérence) vs `MOVE` typé.
- Les PID homonymes n'ont pas la même dynamique.

## 12. Catalogue et dimensionnement

- **EX-CAT-01** Catalogue versionné (données, pas code) : constructeur, famille, CPU, firmware, logiciel/édition/version, formats, langages, bibliothèques, ressources, réseaux, redondance, SDK, moyens de test, niveau de qualification réel.
- **EX-CAT-02** Détection automatique des métadonnées source ; contradictions et inconnues signalées.
- **EX-CAT-03** Vérification de la cible (mémoire, code, données, tâches, cycle/watchdog, connexions, E/S, redondance) ; estimations distinguées des mesures ; aucun dimensionnement critique validé sur estimation seule.

## 13. Import, rétro-ingénierie, génération

- **EX-IMP-01** Import L5X complet ou partiel avec fermeture des dépendances ; L5K et ACD uniquement via export autorisé par l'outil officiel.
- **EX-IMP-02** Inventaire exhaustif : objets analysés, opaques, hors périmètre, pertes.
- **EX-IMP-03** Rétro-ingénierie : arborescence, références croisées, graphes d'appels, lectures/écritures, E/S, tâches, AOI, UDT, séquences, régulations, interfaces externes. Faits extraits, inférences et absences distingués. Les accès externes (SCADA, autres automates) peuvent être invisibles dans le source.
- **EX-GEN-01** Génération XEF (et ZEF si nécessaire). **Le format XEF n'ayant pas de spécification publique complète**, sa structure est établie à partir d'exports de projets de référence fictifs produits par Control Expert, consignée dans `docs/formats/XEF.md` avec la version d'origine, et validée uniquement par import réel dans Control Expert.
- **EX-GEN-02** Réimport de l'artefact généré pour vérification indépendante.
- **EX-GEN-03** Aucune manipulation de format binaire propriétaire sans spécification.

## 14. Conversion sémantique

- **EX-CNV-01** Convertir le comportement, pas la syntaxe. Fiche par instruction : signature, sémantique, état, effets de bord, conditions d'appel, prescan, reset, temps, types, erreurs, variantes par version, références, tests, niveau de preuve.
- **EX-CNV-02** Ordre de préférence : équivalent natif démontré → composition qualifiée → bloc de compatibilité → implémentation spécifique vérifiable → incompatibilité explicite. Aucun bloc fictif, aucune suppression silencieuse.
- **EX-CNV-03** Couverture minimale V1 : AOI→DFB, UDT→DDT, portées et alias, booléens, mathématiques, bits, tableaux, chaînes, TON/TOF/RTO/TONR, CTU/CTD, fronts, OTE/OTL/OTU, COP/CPS, JSR, GSV/SSV, MSG, PID/PIDE, instructions graphiques et séquentielles.
- **EX-CNV-04** Matrice de couverture instructions × variantes × profils, générée automatiquement depuis le code et les tests.
- **EX-CNV-05** Anomalies du source signalées séparément, jamais corrigées silencieusement.

## 15. Matériel, communications, SCADA

- **EX-COM-01** Séparer logique procédé et interfaces. Représenter voies, unités, échelles, qualités, diagnostics.
- **EX-COM-02** Inventorier I/O Configuration, Produced/Consumed Tags, MSG, connexions cycliques, variateurs, autres automates.
- **EX-COM-03** Modéliser ordre des octets et des mots, cohérence, fréquence, latence, fraîcheur, perte de liaison. Deux protocoles différents ne sont jamais présumés équivalents.
- **EX-COM-04** V1 : implémenter seulement les stratégies documentées pour les équipements présents dans le corpus.
- **EX-SCA-01** Interface SCADA générique ; PcVue comme premier profil (import des tables lorsque documenté, correspondance variables/alarmes/commandes, identifiants fonctionnels préservés).

## 16. Stratégies de migration et haute disponibilité

- **EX-MIG-01** Stratégies : directe, progressive, Shadow. En progressive, l'Allen-Bradley conservé gère temporairement les E/S ; interface stable pour la migration physique ultérieure.
- **EX-MIG-02** Plans de tests, de basculement et de retour arrière générés **à approuver** ; aucune activation automatique.
- **EX-MIG-03** Shadow : l'ancien automate seul pilote ; le nouveau calcule sans autorité, sorties effectivement séparées.
- **EX-HA-01** Modèle universel de redondance (rôles, synchronisation, mémoire transférée, basculement, resynchronisation, mode dégradé).
- **EX-HA-02** V1 : standard→standard, redondant→Hot Standby, standard→Hot Standby. Redondant→standard bloqué sauf dérogation écrite.
- **EX-HA-03** La simulation ne remplace pas la qualification physique Hot Standby sur banc isolé.

## 17. Contrat d'équivalence

- **EX-EQV-01** Avant conversion, générer automatiquement un contrat : observables, correspondances de types et d'unités, états initiaux admissibles (chaud/froid, rémanence), entrées admissibles, environnement, ordonnancement, horizon, tolérances justifiées. Le contrat est figé et haché indépendamment de la cible.
- **EX-EQV-02** Modélisation par systèmes de transitions réactifs ; relation d'états (invariants de couplage) ; relation de traces choisie et justifiée : égalité exacte, équivalence observationnelle, raffinement autorisé, correspondance temporelle bornée, tolérance numérique.
- **EX-EQV-03** Le non-déterminisme (tâches, E/S asynchrones) est modélisé ; les divergences transitoires et les traces supplémentaires ne sont pas ignorées.
- **EX-EQV-04** Fidélité au source ≠ conformité au procédé. Un défaut du source est signalé séparément.
- **EX-EQV-05** Une hypothèse non validée interdit un verdict d'équivalence inconditionnel.

## 18. Qualification : tests, exécution différentielle, vérification formelle

- **EX-QUA-01** Séparer migration, oracle, génération de tests, exécution et comparaison. Les composants partagés entre convertisseur et vérificateur sont listés avec leur risque de mode commun.
- **EX-QUA-02** L'**interpréteur de référence interne** est lui-même qualifié par des cas positifs et négatifs indépendants, et confronté dès que possible aux exécutions constructeur (Logix Echo, PLC Simulator).
- **EX-TST-01** Génération de tests : valeurs limites, partitions, couverture branches/conditions/MC-DC, exécution symbolique et concolique, SMT, combinatoire, tests de propriétés, recherche guidée par couverture. L'aléatoire seul est insuffisant.
- **EX-TST-02** Scénarios multicycles avec conditions initiales correspondantes, temps maîtrisé ; graines, versions et traces brutes conservées ; réinitialisation entre scénarios ; contre-exemples minimisés.
- **EX-TST-03** Un événement que l'échantillonnage ne garantit pas de capturer est marqué non vérifié.
- **EX-FRM-01** Techniques selon la propriété : SAT/SMT, induction, BMC, model checking, automates temporisés. Arithmétique bit-vector et flottante fidèle lorsque nécessaire.
- **EX-FRM-02** Détection des preuves vacues (contrat sans entrée admissible, propriété inatteignable).
- **EX-FRM-03** Passage à l'échelle : découpage par dépendances, assume/guarantee, abstraction conservatrice justifiée, vérification incrémentale ; preuves invalidées quand leurs dépendances changent ; limites de temps et de mémoire.

### Statuts de verdict par propriété (énumération fermée)

`PROUVÉE_SOUS_HYPOTHÈSES` · `VÉRIFIÉE_JUSQU'À_BORNE` · `AUCUN_ÉCART_OBSERVÉ` · `DIVERGENCE_DÉMONTRÉE` · `INCONCLUANT_TIMEOUT` · `NON_PRIS_EN_CHARGE` · `NON_EXÉCUTÉ`

Verdict global `QUALIFIÉ` interdit si une propriété obligatoire n'est pas `PROUVÉE_SOUS_HYPOTHÈSES` ou, selon le contrat approuvé, `VÉRIFIÉE_JUSQU'À_BORNE`.

## 19. Diagnostic et réparation

- **EX-DIA-01** Chaque divergence : ID, criticité (justifiée ou à confirmer), observables, première divergence, valeurs attendues/obtenues, chronologie, scénario minimal, traces, causes candidates et niveau de certitude.
- **EX-DIA-02** Navigation vers les deux programmes : routine, ligne/colonne ST, rung et élément LD/FBD, étape/action/transition SFC. Symptôme, cause probable et cause démontrée distingués.
- **EX-REP-01** Boucle : diagnostic → correction candidate sur copie → compilation → vérification indépendante + non-régression → acceptation ou annulation. Itérations bornées. Modifications versionnées, justifiées, réversibles. Interdits de R-03 et R-07 applicables.

## 20. Outils constructeurs

- **EX-VND-01** Étudier dès J0 : Logix Designer SDK, FactoryTalk Logix Echo, Unity Developer's Edition, Control Expert, PLC Simulator. Vérifier sur les notes officielles les capacités par version (ex. disponibilité du Build selon la version de Logix Designer).
- **EX-VND-02** Matrice de capacités **mesurées** : import, export, build, load, reset, lecture/écriture, pas temporel, traces, erreurs, réseau, redondance.
- **EX-VND-03** Processus natifs/COM isolés ; mode import/export manuel assisté si l'automatisation est impossible.
- **EX-VND-04** Distinguer interpréteur interne, simulateur officiel, traces rejouées, co-simulation, banc matériel, CPU réelle.

## 21. Validation du produit et seuils

- **EX-VAL-01** Corpus versionné séparé en : développement, régression, validation indépendante (jamais utilisé pour écrire des règles), essais industriels.
- **EX-VAL-02** Cas positifs (équivalence connue), négatifs (divergence connue), limites, multilangages, multitâches, régulations, communications, redondance.
- **EX-VAL-03** Mutations réalistes (opérateurs, seuils, délais, reset, mémoire, ordre, transitions, types, mapping) ; mutations équivalentes, non exécutables et divergentes distinguées ; dénominateurs explicites.
- **EX-VAL-04** Métriques : couverture objets/instructions/profils, MC/DC pertinente, score de mutation, faux positifs/négatifs, taux d'indéterminés, précision du diagnostic, temps/mémoire, reproductibilité, travail humain restant.
- **EX-VAL-05** Seuils **proposés en J0, approuvés par l'utilisateur, puis figés** (`docs/SEUILS.md`, haché). Propositions par défaut à faire approuver :
  - propriétés bloquantes : 0 divergence non acceptée, 0 inconnue obligatoire ;
  - faux négatifs sur le corpus de mutations divergentes connues : 0 pour les propriétés bloquantes ;
  - faux positifs sur réécritures équivalentes connues : seuil à fixer ;
  - score de mutation minimal par langage : seuil à fixer.
- **EX-VAL-06** Aucun chiffre inventé ; les résultats défavorables sont conservés.

## 22. Preuves, rapports, UX, sécurité

- **EX-EVD-01** Dossier de preuves par projet et campagne : empreintes, contrat, profils, versions des règles/solveurs/outils, paramètres, graines, traces brutes, journaux de build, résultats, contre-exemples, couverture, exclusions, hypothèses, approbations. Manifestes d'intégrité (non qualifiés d'infalsifiables). Invalidation automatique après modification pertinente.
- **EX-EVD-02** Livrables : programme cible, originaux, matrice variables/E/S, graphe d'appels, analyses fonctionnelle et organique reconstruites, matrice des communications, rapport de conversion et compilation, cahier FAT généré et résultats FAT réellement exécutés, SAT restant à faire, divergences et courbes, vérification formelle, haute disponibilité, risques résiduels, plans de basculement à approuver. Exports PDF, Excel, CSV, JSON, HTML.
- **EX-UX-01** Interface professionnelle en français, extensible : projets, import, cible, exploration multilangage, migration, qualification, anomalies cliquables, courbes, rapports, catalogue, historique. Statuts distincts : compilé, testé, prouvé, non vérifié, validé par responsable habilité. Reprise après interruption, annulation, progression réelle, journal local.
- **EX-SEC-01** Durcissement : XML/archives non fiables (XXE, traversée de chemins, bombes de décompression, limites de taille), plugins, intégrité des dépendances, SBOM, analyse des secrets, exclusions Git, stockage local protégé.

---

## 23. Jalons et critères de sortie mesurables

Un jalon est franchi uniquement avec code exécutable, tests et journaux dans le dépôt. Les jalons ne réduisent pas le périmètre V1.

| Jalon | Critère de sortie vérifiable | Dépend de |
|---|---|---|
| J0 | Dépôt initialisé ; ce document + matrice exigences→tests vide générée ; `ENVIRONNEMENT.md` ; registre des risques ; ADR d'architecture et de pile ; questions D-01…D-08 posées en un seul lot ; seuils proposés. | — |
| J1a | Cœur .NET + CLI : `migrate import` lit un L5X fictif ST (≥ 1 programme, 1 UDT, 1 AOI, 1 TON), produit inventaire + IR + SHA-256 ; tests verts sous Linux. | J0 |
| J1b | Génération XEF du même projet ; **import réel et build réussi dans Control Expert** (journal joint) — sinon jalon « bloqué D-03 ». Faisabilité d'exécution côté source (Logix Echo) évaluée. | D-03, D-06 |
| J2 | IR multilangage, sérialisation IEC 61131-10 + PLCopen versionnées et testées en aller-retour, source maps, contrat d'équivalence généré, adaptateur tiers fictif passant les tests de contrat. | J1a |
| J3–J6 | Pour chaque langage (ST, LD, FBD, SFC) : import → génération → réimport → exécution différentielle → **mutation volontaire détectée et localisée** ; matrice de couverture publiée. | J2 |
| J7 | Applications mixtes, appels interlangages, multitâches, rémanence, cas limites. | J3–J6 |
| J8 | PID et bibliothèques complexes qualifiés ; preuve formelle sur au moins une propriété par langage ; boucle de réparation avec non-régression. | J7 |
| J9 | E/S, communications, SCADA/PcVue, migration progressive, Shadow sur banc autorisé. | J8, banc |
| J10 | Hot Standby : essais physiques sur banc représentatif selon un contrat de disponibilité approuvé. | J9, matériel |
| J11 | Campagne de validation indépendante, mutations, robustesse, confidentialité, performances. | J10 |
| J12 | Installateur Windows, UX branchée sur le moteur réel, documentation, matrice de compatibilité, réception V1. | J11 |

Développer conversion et vérification **conjointement** dès J3. Ne pas investir dans un catalogue exhaustif ou des écrans fictifs avant J1b.

## 24. Documentation du dépôt

`README`, `CLAUDE.md`, `AGENTS.md`, `docs/HANDOFF.md`, `docs/AGENTS_LOG.md`, `docs/MODELES.md`, `docs/claims/`, `docs/PROMPT_MAITRE.md`, `docs/CHANGELOG_EXIGENCES.md`, `docs/EXIGENCES_TRACABILITE.md` (EX → règles → tests → preuves, générée), `ARCHITECTURE.md`, `docs/adr/`, `docs/references/`, `docs/SEMANTIQUE.md`, `docs/formats/`, `docs/SDK_CAPACITES.md`, `docs/COMPATIBILITE.md`, `docs/RISQUES.md`, `docs/SEUILS.md`, `docs/VALIDATION.md`, `docs/LIMITATIONS.md`, `LICENSES/` + SBOM, `ROADMAP.md`, `docs/DEVELOPMENT_STATUS.md`, `docs/ENVIRONNEMENT.md`.

## 25. Réception V1

Les quatre langages et applications mixtes fonctionnent dans les profils déclarés ; les architectures standard et redondantes prévues sont qualifiées ; le programme cible est généré sans réécriture systématique, importé et compilé réellement ; les scénarios sont générés et exécutés ; les divergences sont localisées ; les preuves sont reproductibles ; l'indépendance du noyau et de la vérification est testée ; les tests indépendants et hors ligne sont réalisés ; l'installateur Windows fonctionne. Tout profil non qualifié est exclu de la compatibilité annoncée. Aucune certification ni autorisation de production automatique.

## 26. Instruction de démarrage

Commence par la section 3 (protocole de session) et lis `docs/HANDOFF.md` s'il existe. Applique les sections 4bis (palier) et 4ter (multi-agents). Si le dépôt est vide, crée aussi `CLAUDE.md`, `AGENTS.md`, `HANDOFF.md` et `MODELES.md` en J0, puis exécute J0 puis J1a dans la même session. Pose les questions D-01 à D-08 **en un seul lot** avec leurs valeurs par défaut et continue sur les valeurs par défaut pendant l'attente. Produis du code exécutable et des tests, pas seulement des documents. Termine par le compte rendu de la section 3.

<!-- FIN DU PROMPT MAÎTRE v2.0 -->
