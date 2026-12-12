# État du développement

## Session 2026-12-12 — Codex, P2 — J3, rejeu d’une routine ST

Sur la base 34104b0, la commande rejouer-st lance une routine ST et relève les valeurs à la fin de chaque cycle d’un scénario explicite. La trace porte l’origine INTERPRETEUR_INTERNE et les empreintes du projet et du scénario. Une hypothèse, un échec ou une donnée hors périmètre bloque la production du rapport. EX-QUA-02, EX-TST-02, EX-DIA-01 et EX-VND-04 avancées.
Vérification sous Linux : 310 tests au départ, 321 sur b58475e. Relecture par un agent indépendant : 19 cas conformes, après correction de quatre écarts d’acceptation (tableau, routine vide, enfant XML inconnu, type de stockage inconnu). Le rejeu concorde avec l’oracle synthétique écrit à la main. Le comparateur détecte la modification volontaire au cycle 1. Journal : docs/journaux/2026-12-12-J3-rejeu-st.log.
Candidat ST BOOL : références officielles Rockwell 37.00 et Schneider 16.4 relevées dans docs/semantique/ST_NOT_BOOL.md. Prochaine tâche : produire des relevés indépendants dans les outils constructeurs. Le premier import/build M580 reste NON_EXÉCUTÉ (D-03/D-05/D-06).

## Session 2026-12-12 — Codex, P2 — J3, comparaison de traces

Sur la base 448dad0, la commande comparer-traces compare deux relevés déclarés du même scénario. Elle exige des cycles contigus, les mêmes entrées et les mêmes observables, puis localise le premier écart BOOL/DINT. Le rapport donne l’empreinte des deux fichiers. Portée limitée aux données fournies. EX-QUA-01, EX-TST-02, EX-DIA-01 et EX-VND-04 avancées.
Vérification sous Linux : 298 tests au départ, 310 sur d1c939b. Relecture par un agent indépendant : 12 cas conformes après correction des diagnostics sur Unicode invalide et chemin vide. Le corpus muté produit un écart sur Relais au cycle 1. Journal : docs/journaux/2026-12-12-J3-comparaison-traces.log.
Prochaine tâche : obtenir des références Schneider versionnées et un export XEF fictif, puis adapter le premier projet ST et collecter ses traces avec tools/qualif-locale/README.md. Les essais constructeur restent NON_EXÉCUTÉ (D-03/D-05/D-06).

## Session 2026-12-12 — Codex, P1 — J1b, plan cible structurel

Sur la base de Claude c10682d, la commande `migrate plan-cible` recense les déclarations, les diagnostics et les occurrences d’appels ST à examiner pour une cible M580 standard. Le plan conserve leur position et les références documentaires disponibles. ADR-0002 proposée. Exigences avancées : EX-CNV-02, EX-IR-03, R-08.
Vérification sous Linux : 292 tests réussis au départ ; 298 sur le lot 6b3bc36, zéro échec. La relecture indépendante a identifié une collision de sortie avec un lien symbolique source ; correction et test de régression inclus. Journal : `docs/journaux/2026-12-12-J1b-plan-cible.log`.
Prochaine tâche : établir sur pièces la première correspondance ST pour un profil cible versionné. J1b reste bloqué pour l’import/build constructeur (D-03/D-05/D-06).

## Session 2026-12-11 (24) — Claude (Sonnet 5.5, palier P1) — parité, références RM018B, faisabilité M580, amorce redondance
Réalisé : parité de la référence croisée de l'autre branche rejouée (7 tests ; écart COUNTER.CD rattaché à RM018B p. 91) ; comportements de conversion de l'interpréteur rattachés à RM018B (p. 782-784, mention du dépassement non modélisé et du littéral dépendant du contrôleur) ; `docs/FAISABILITE_CONTROL_EXPERT_M580.md` (standard + Hot Standby, blocages D-03/D-05/D-06/D-12) ; `IrRedundancy` + IR-RED-01/02/03 (redondance lue, jamais par défaut, signalée si activée).
Ladder : exécution XIC/XIO/OTE/OTL/OTU avec prescan/postscan (RM018B p. 83-89 relu), 12 tests, 6 mutations détectées (dont une survivante corrigée par un test de branche après entrée fausse).
Compteurs : CTU/CTD/RES d'après les organigrammes RM018B relus (pages rendues), 8 mutations dont une survivante corrigée (UN).
Tests : 292 réussis ; mutation sur le signalement de redondance détectée.
Non établi : modèle de synchronisation/basculement ; aucun export redondant réel ; FOR à pas négatif non référencé ; aucune génération Control Expert.
Prochaine tâche concrète : ADR/données pour le modèle cible neutre et la table d'équivalence d'instructions ; LD/FBD/SFC (exécution sur IR) ; tests indépendants.

## Session 2026-12-11 (23) — Claude (Sonnet 5.5, palier P1) — portage de l'interpréteur ST et de l'émetteur ST sur l'IR
Jalon courant : J3 (amorce) en parallèle de J1a/J2. EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié.
Réalisé : `Mgr.Core.Exec.IrInterpreter` (+ `Values`) et `Mgr.Core.Gen.IrStEmitter`, `Unsupported` par défaut, hypothèses tracées, limite d'étapes ; tests portés avec attendus identiques + ajouts IR ; test d'architecture de séparation moteur/vérification ; `docs/INTERPRETE_ST.md` (statut documentaire par comportement), `docs/RECONCILIATION_BRANCHES.md` mis à jour.
Tests : 263 réussis ; 8 mutations (arrondi, borne FOR, borne CASE, limite d'étapes, EXIT, regroupement et parenthèses de l'émetteur) toutes détectées.
Non établi : références documentaires précises des comportements « revendiqués » ; timers/compteurs/AOI non simulés ; parité lexeur/référence croisée de l'autre branche ; aucune conformité Control Expert.
Prochaine tâche concrète : rattacher les comportements à des références, tests indépendants, modèles d'instructions depuis le référentiel sémantique, LD/FBD/SFC, étude de faisabilité Control Expert (standard et redondant).

## Session 2026-12-11 (22) — Claude (Sonnet 5.5, palier P1) — D-11 structure seule, audit d'historique, D-12 chargeur de schémas externes
Jalon courant : J1a/J2 parallèle. EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié.
Réalisé : D-11 résolu (référentiel en structure seule, aucun extrait de manuel ; contrôles `tools/check_repo.py`), audit d'historique (`docs/NETTOYAGE_HISTORIQUE.md`, plan A/B, rien réécrit, aucun force-push) ; D-12 : étude `docs/LICENCES_IEC_61131_10.md` (PLCopen XML 2.01 ≠ IEC 61131-10 ; CCv1 non lisible, 403 non contourné ; aucune licence confirmée) ; `Mgr.Core.Schemas.ExternalSchemaStore` (chargement local de XSD fournis par l'utilisateur, attestation de droits, validation XSD seule, aucune conformité normative déclarée) ; XSD/PDF interdits dans le dépôt public (hors tests/corpus synthétique).
Tests : 229 réussis ; mutation sur l'attestation détectée.
Non établi : conformité PLCopen/IEC 61131-10 ; conditions CCv1.
Prochaine tâche concrète : portage de l'interpréteur ST et de l'émetteur ST de l'autre branche vers l'IR universelle (validé par l'utilisateur) ; audit préalable des parseurs.

## Session 2026-12-10 (21) — Claude (Sonnet 5.5, palier P1) — référentiel sémantique des instructions (RM018B, RM006Q, RM003Z)
Jalon courant : J1a (inchangé). EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié ; l'extraction n'est pas relue humainement.
Réseau : hôtes documentaires ouverts à la demande de l'utilisateur ; RM003Z lu via nhp.com.au (miroir nhpnz.co.nz de même hash) = copie tierce, authenticité non vérifiable auprès de l'éditeur (Rockwell et studylib : 403, non contourné). RM018B et RM006Q (novembre 2026) fournis par l'utilisateur.
Réalisé : `tools/extrait_semantique_rm.py` (tables d'opérandes/membres/exécution/défauts, continuation de tables sur sauts de page) ; `tools/construit_referentiel_semantique.py` ; `logix-semantique.json` (199 mnémoniques, 3 éditions, prescan/postscan, effets d'état structurés, défauts, écarts de génération, contrôle croisé RM014) ; API `SemanticCatalog` ; `docs/REFERENTIEL_SEMANTIQUE.md`.
Constats : RM018B/RM003Z confirment 15 des 16 renommages v36 ; pour LE les deux manuels disent « LES to LE » (contradiction avec LEQ, non résolue) ; les manuels utilisent les nouveaux noms.
Tests : 222 réussis ; valeurs attendues relues à la main dans les manuels (TON, OTE, ADD, COS, MOVE) ; mutations détectées (JSON, résolution des renommages).
Non établi (déclaré) : rôles lecture/écriture ladder (non déduits), limites, mouvement/E-S, disponibilité par CPU/firmware, relecture de l'extraction. Décision D-11 (extraits de manuels dans le dépôt public) posée, défaut : conservés.
Autres livrables de la session : `docs/RECONCILIATION_BRANCHES.md` (autre branche = interpréteur ST + émetteur ST à porter sur l'IR ; rien fusionné), `docs/ETAT_J2_PARALLELES.md` (IR, IEC, source maps, contrat, faisabilité Control Expert ; D-12 licence IEC 61131-10), fiches `docs/semantique/*` reprises.
Prochaine tâche concrète : relire l'extraction (second agent, R-12) ; tables RM006Q (paramètres) ; réconciliation des branches Git ; IR/source maps/contrat d'équivalence selon le prompt maître.

## Session 2026-12-10 (20) — Claude (Sonnet 5.5, palier P1) — confrontation à deux exports SFC/FBD publics (L5Sharp, MIT)
Jalon courant : J1a (inchangé). EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié ; authenticité des fichiers et compilation Studio 5000 NON démontrées. Provenance (dépôt, commit, SHA-256, licence) : `docs/REFERENCES_RM014.md`.
Corrigé : condition SFC `:=` conservée (instructions + accès) avec ERREUR, condition vide en AVERTISSEMENT ; FBD : `TextBox`/`Attachment` modélisés (plus opaques), broches JSR issues de `In`/`Ret`, `StorageArray` et fonctions `__F` en AVERTISSEMENT, opérande vide signalé ; routine RLL sans contenu = vide analysé ; stub `Use="Reference"` OPAQUE avec raison ; déclarations `Class="ProductDefined"` de types prédéfinis ne sont plus des doublons (IR-DUP-03).
Changement d'attendu délibéré : `Corpus_FBD_resultat_exact` (corpus synthétique) compte maintenant 5 nœuds dont 1 `ZONE_TEXTE` (TextBox auparavant OPAQUE) ; la logique (4 nœuds) est vérifiée inchangée.
Tests : 213 réussis / 0 échoué ; mutations détectées : routine vide, raison du stub, TextBox/Attachment, ZONE_TEXTE, ProductDefined. Non-régression : LogixLibraries (485 fichiers : 54 avec erreur), lot W-P-I et 43 autres fichiers L5Sharp (27 importés, 16 exports partiels refusés explicitement).
RM003/RM006 : NON lus (CDN Rockwell 403 non contourné ; nhp.com.au et studylib.net non autorisés dans l'environnement, aucune demande d'ouverture faite sans accord). Aucun enrichissement du catalogue (rôles, effets de bord, prescan/postscan) : rien d'inventé. Alternative : fournir le PDF RM003 (dépôt via téléversement, comme RM014).
Distinction : syntaxe reconnue sur les 2 fichiers ; sémantique et fonctionnel : non acquis.
Prochaine tâche concrète : obtenir RM003 (téléversement) ; exports SFC réels indépendants ; supporter les exports partiels si l'utilisateur le décide.

## Session 2026-12-10 (19) — Claude (Sonnet 5.5, palier P1) — 16 renommages de mnémoniques v36 (adaptateur Rockwell)
Jalon courant : J1a (inchangé). EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié.
Table des 16 paires fournie par l'utilisateur (pages Rockwell 37.00/39.00 non lisibles par la session : CDN, non contourné) ; provenance, plages de versions et limites dans `logix-types.json`, `docs/MATRICE_COMPATIBILITE_MNEMONIQUES.md`, `docs/REFERENCES_RM014.md`, `docs/LIMITATIONS.md`.
Implémenté dans l'adaptateur uniquement (noyau inchangé) : reconnaissance ancien/nouveau (ladder ; FBD par analogie, non vérifié), mnémonique d'origine conservé, identité interne commune `SemanticIdentity` (hypothèse, sans équivalence sémantique affirmée), contrôle mnémonique/version (IR-RLL-10, IR-FBD-12, avertissements).
Mesure réelle : un export v36.00 (local, sans licence) passe de nombreuses erreurs IR-RLL-02 à 0 erreur / 0 avertissement ; second lot : 35 fichiers sur 43 avec erreur (inchangé).
Tests : 202 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-RM014-4-dotnet-test.log`) ; mutations détectées : contrôle de version, alias FBD.
Non vérifié (déclaré) : équivalence sémantique, signatures/types/effets de bord/limites, disponibilité par CPU/firmware/langage, ST.
Rappel : le logiciel MGR final reste entièrement hors ligne ; l'accès réseau n'est qu'un outil de développement (aucune dépendance réseau dans le produit).
Prochaine tâche concrète : exports L5X réels avec SFC/FBD ; rôles des opérandes ; poursuivre le prompt maître (J1a → J1b/J2).

## Session 2026-12-10 (18) — Claude (Sonnet 5.5, palier P1) — FBD, RLL, ST et catalogue d'instructions d'après RM014
Jalon courant : J1a (inchangé). EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié sur Studio 5000. Références : `docs/REFERENCES_RM014.md`.
FBD (chap. 10) : lus `FeedbackWire`, `AddOnInstruction`, `JSR`/`SBR`/`RET`, `<Array>` des blocs, nom de feuille (`<Description>`) ; broches « In »/« Out » documentées acceptées ; tableaux requis (DEDT, FGEN, MAVE, RMPS), unicité des connecteurs de sortie, ordre des fils vérifiés (IR-FBD-08..11).
Catalogue : `tools/extrait_instructions_rm014.py` extrait les tables Neutral Text Format (199 ladder, 177 ST) dans `logix-types.json` (section `documentees_rm014`) ; les 31 arités fixes du catalogue curé sont confirmées.
Mesure sur données réelles : `MSO` (157) et `GSV` (128) ne sont plus « inconnues » ; second lot : 35 fichiers sur 43 avec erreur (38 avant). Écarts d'arité manuel/exports réels : MAJ, MAM, MAS, MCLM, MAVE → avertissements, pas erreurs (le manuel n'est pas un oracle).
Tests : 196 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-RM014-2-dotnet-test.log`) ; mutations détectées : FeedbackWire, ordre des fils, tableaux requis, arité documentée, forme ST « opérateur » (une mutation non compilable rejouée).
Non fait (déclaré) : paramètres/broches des blocs FBD (p. 248-255), rôles lecture/écriture des opérandes d'instructions, sémantique (RM003 manquant), `XRP`, types de rung ≠ N (éditions en ligne), contenus `OnlineEditType` multiples.
Complément : 84 blocs FBD documentés (p. 248-255, existence seulement) et renommages v36 cités par des extraits Rockwell (MOVE, GT, LT, EQ, NE, LIMIT, SQRT, TRUNC, EXPT ; source partielle, tableau officiel non lu : hôte bloqué, non contourné). Journal : `docs/journaux/2026-12-10-RM014-3-dotnet-test.log` (198 tests).
Prochaine tâche concrète : obtenir le tableau officiel « Updated instruction mnemonics » (autoriser l'hôte du constructeur ou fournir le texte) ; rechercher des exports L5X réels avec SFC.

## Session 2026-12-10 (17) — Claude (Sonnet 5.5, palier P1) — SFC d'après la documentation Rockwell 1756-RM014 (chap. 11)
Jalon courant : J1a (inchangé) ; travail préparatoire J6. EN ATTENTE DE RELECTURE INDÉPENDANTE. Rien n'est qualifié sur Studio 5000.
Source : manuel 1756-RM014 fourni par l'utilisateur (non copié dans le dépôt) ; références et pages dans `docs/REFERENCES_RM014.md`.
Défaut corrigé : `<Transition>` (documenté) n'était pas lu — le parseur attendait `<Tran>` reconstitué de mémoire. Corpus synthétique SFC corrigé (balise seulement).
Ajouts : préréglages/limites, actions (qualifiant normalisé seulement si documenté, corps ST en IR), conditions de transition (expression ST), SbrRet, TextBox/Attachment, ordre des blocs (IR-SFC-09), booléens true/false/Yes/No (IR-SFC-06), accès lus dans conditions et corps.
Tests : 188 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-RM014-1-dotnet-test.log`) ; 3 mutations (balise Transition, lecture des conditions, mappage NonStored) détectées, dont une après renforcement du test.
Tests précédents remplacés par décision documentée : l'ancien test « corps d'action/condition inventoriés INCONNU » encodait une limite, pas un oracle ; la lecture de ces éléments est désormais l'exigence.
Prochaine tâche concrète : exploiter la table « Neutral Text Format » des instructions ST (p. 291 s.) et les chapitres RLL/FBD pour un catalogue d'instructions sourcé.

## Session 2026-12-10 (16) — Claude (Sonnet 5.5, palier P1) — `#region` / `#endregion` (D-10) sur source documentaire
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi. EN ATTENTE DE RELECTURE INDÉPENDANTE.
Recherche web (demandée par l'utilisateur) : la doc Rockwell « About outlining in Structured Text routines » (37.00) confirme que `#region`/`#endregion` sont des marqueurs de repli de l'éditeur → reconnus comme commentaires en début de ligne uniquement (D-10 mis à jour).
Recherches sans résultat exploitable : dépôt GitHub sous licence ouverte avec SFC L5X (aucun trouvé) ; texte des pages d'instructions GRT/LES/MOV (seule l'existence du manuel 1756-RM003 et le renommage MOV→MOVE en v36 sont indiqués) : le catalogue reste « non vérifié ».
Tests : 180 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-REEL6-dotnet-test.log`) ; mutation (reconnaissance désactivée) détectée.
Mesure : second lot 91/95 routines ST sans instruction inconnue (46 avant), 0 écart de comptage ; restant : 4 routines (`%` lexical, etc.).

## Session 2026-12-10 (15) — Claude (Sonnet 5.5, palier P1) — arguments omis et préfixe `\`
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Défauts corrigés : arguments omis dans un appel (`IrOmitted`, IR-ST-04 vers un appelé connu) ; chemins préfixés par `\` lus sans interpréter la portée (IR-RES-05).
Tests : `dotnet test` → 178 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-REEL5-dotnet-test.log`) ; 5 mutations détectées (une, non compilable, rejouée).
Mesure : LogixLibraries 640/640 routines ST sans instruction inconnue, 0 écart de comptage ; second lot 46/95, 0 écart, restant = `#region` (D-10).
Manuels Rockwell : hôte ajouté à la liste autorisée de l'environnement, mais le CDN du constructeur répond « Access Denied » (403) : téléchargement impossible ; option restante : PDF fournis par l'utilisateur (voir réponse). Catalogue d'instructions inchangé (non vérifié).
Prochaine tâche concrète : D-10 (décision) ; catalogue à compléter dès qu'une source vérifiable est disponible.

## Session 2026-12-10 (14) — Claude (Sonnet 5.5, palier P1) — quatrième lot (3 fichiers) : accès dynamique à un bit, bruit sous appel inconnu
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Lot : MorseCode (MIT, export d'AOI et non projet complet), PID (sans licence, programme avec PIDE en FBD), PF527 (sans licence) ; usage local, rien copié.
Défauts corrigés : `tag.[indice]` non géré (cascade de 16 erreurs ; 9 routines supplémentaires de LogixLibraries maintenant sans instruction inconnue) ; fausses erreurs de référence sous un appel inconnu.
Tests : `dotnet test` → 171 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-REEL4-dotnet-test.log`) ; 5 mutations détectées (2 invalides au départ car non compilables, rejouées ; un test RLL manquait, ajouté).
Non-perte ST après correction : 592/592 et 42/42 routines sans instruction inconnue, 0 écart.
Prochaine tâche concrète : `\Programme.Tag` ; arguments omis ; D-10 attend une décision.

## Session 2026-12-10 (13) — Claude (Sonnet 5.5, palier P1) — troisième lot : projets contrôleur complets (local)
Jalon courant : J1a (inchangé). Aucun code modifié : constat seulement.
Lot : 2 projets contrôleur complets d'un wiki public (licence du wiki non établie → usage local, rien copié). Fichiers probablement générés par un outil tiers (Owner="logicly"), non exportés par un Studio 5000 réel.
Résultat : MotorBench importé sans diagnostic ; Conveyor : 4 erreurs et 1 avertissement tous attendus (opérandes `?`, tags de module opaques) ; contrats d'équivalence générés pour les deux (brouillons non approuvés).
Prochaine tâche concrète : `\Programme.Tag`, arguments omis ; D-10 attend une décision ; SFC réel toujours manquant.

## Session 2026-12-10 (12) — Claude (Sonnet 5.5, palier P1) — contrôle de non-perte des instructions ST sur données réelles
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Constat : sur 625 routines ST réelles sans instruction inconnue (deux lots), IR = source en nombre d'instructions, 0 écart ; aucune routine avec plus d'instructions dans l'IR que dans la source. Contrôle indépendant du parseur (script séparé), repris en test permanent.
Tests : `dotnet test` → 167 réussis / 0 échoué ; 1 mutation (perte de la dernière instruction) détectée par le nouveau test seul.
Limite : égalité en nombre, pas en sémantique.
Prochaine tâche concrète : `\Programme.Tag`, arguments omis ; D-10 attend une décision.

## Session 2026-12-10 (11) — Claude (Sonnet 5.5, palier P1) — second lot réel (FBD) et adresses à deux-points
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Second lot : 43 L5X d'un dépôt **sans licence** (usage local seulement, rien copié ni cité ; comptages dans `docs/RAPPORT_IMPORT_REEL.md`). Premier FBD réel : 7 routines, toutes PARTIELLES.
Défauts corrigés : élément FBD `<Function>` non lu (18 fausses erreurs de fil) ; adresses `Nom:I` / `Nom:4:O` / `S:FS` rejetées comme syntaxe (1 685 erreurs sur les deux lots).
Tests : `dotnet test` → 166 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-REEL2-dotnet-test.log`) ; 5 mutations sur code de production, toutes détectées.
Non traité (déclaré) : `\Programme.Tag`, `?` (défaut du source), `#region` (question D-10), MSO, GSV.
Prochaine tâche concrète : `\Programme.Tag` et arguments omis ; D-10 attend une décision.

## Session 2026-12-10 (10) — Claude (Sonnet 5.5, palier P1) — premier import sur fichiers L5X RÉELS
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Source : bibliothèque publique sous licence MIT (485 exports réels), clonée hors dépôt ; détail et limites dans `docs/RAPPORT_IMPORT_REEL.md`.
Résultat : 485/485 importés sans plantage ; 3 défauts réels de l'outil trouvés et corrigés (membre d'UDT tableau ignoré, paramètre AOI alias sans DataType, affectation tableau→scalaire trop permissive) ; 1 517 fausses erreurs supprimées.
Tests : `dotnet test` → 161 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-REEL-dotnet-test.log`) ; 4 mutations rejouées dont 1 non détectée au départ (test renforcé).
Reste non lu (déclaré, jamais deviné) : catalogue d'instructions incomplet, arguments omis, tags de modules `Nom:I`, XRP, métadonnées Dependencies/CustomProperties. Aucun FBD/SFC dans ce lot.
Prochaine tâche concrète : grammaire des arguments omis et des tags de modules ; ne pas ajouter d'instruction au catalogue sans source vérifiée.

## Session 2026-12-10 (9) — Claude (Sonnet 5.5, palier P1) — audit : parseur RLL, numérotation, robustesse de format
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Audit sans défaut trouvé : grammaire RLL relue (rejet strict, tests dégradés déjà présents) ; numérotation des lignes ST et des rungs tolérante (base 0 ou 1, seulement strictement croissante) — important car la base des exports réels n'est pas vérifiée ici.
Ajout : tests de robustesse de format sur les 4 corpus — fins de ligne CRLF, BOM UTF-8 : IR identique octet pour octet ; UTF-16 : lu à l'identique ou refusé explicitement.
Tests : `dotnet test` → 156 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-ROBUSTESSE-FORMAT-dotnet-test.log`). Aucune mutation cette fois : ces tests ne couvrent que l'absence de régression de format, pas une nouvelle fonctionnalité.
Limite : seuls des corpus synthétiques ont été utilisés ; un export réel (D-05) reste indispensable.
Prochaine tâche concrète : audit FBD/SFC/tâches, puis source maps.

## Session 2026-12-10 (8) — Claude (Sonnet 5.5, palier P1) — audit de fiabilité de l'analyse d'accès
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Défauts trouvés dans mon propre code de la session (6) et corrigés :
1. Les arguments d'une instruction à valeur de retour étaient comptés « lus » alors que ce rôle dépend du catalogue (« référencé, non vérifié ») : c'était une supposition. Désormais seules les CONVERSIONS X_TO_Y lisent certainement leurs arguments ; les instructions sont « non spécifiées ».
2. Les comptages lecture/écriture par variable étaient présentés comme exacts alors qu'ils sont sous-estimés si une routine est partielle : le contrat porte désormais `AccessCountsAreLowerBounds` (vrai dès qu'il y a usage non spécifié, référence non résolue, routine non analysée ou erreur de diagnostic).
Tests : `dotnet test` → 148 réussis / 0 échoué (journal : `docs/journaux/2026-12-10-FIABILITE-ACCES-dotnet-test.log`).
Mutations sur code de production : 2 détectées (réintroduction du défaut 1 ; masquage de l'indicateur du défaut 2).
Limite reconnue : la mutation de la session (7) portait sur du code de test, preuve faible ; ne pas la citer comme preuve du noyau.
Prochaine tâche concrète : poursuite de l'audit (RLL/FBD/SFC/tâches) avant source maps et sérialisation.

## Session 2026-12-10 (7) — Claude (Sonnet 5.5, palier P1) — adaptateur tiers fictif (EX-ARC-04)
Jalon courant : J1a (inchangé) ; travail préparatoire J2. Aucun jalon J3–J6 franchi.
Modifications : `tests/Mgr.Core.Tests/ThirdPartyAdapterTests.cs` — adaptateur fictif « TinyPLC/1 » (adressage absolu, types WORD/BIT, périodes en µs, aucun langage Logix) défini dans les tests ; le noyau et le contrat d'équivalence fonctionnent sans modification.
Tests exécutés : `dotnet test` → 145 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-10-ADAPTATEUR-TIERS-dotnet-test.log`).
Mutation : arrondi de période dans l'adaptateur fictif → détecté (elle porte sur le code de test : preuve limitée de la discipline « jamais d'arrondi », pas du noyau).
Limite : l'adaptateur fictif n'est pas un format industriel ; EX-ARC-04 est démontré pour l'import, le contrat et la sélection par capacités, pas encore pour la génération ni l'exécution.
Blocages : inchangés (D-05, D-09, D-03/D-06) ; travail poursuivi sur les valeurs par défaut (PROMPT_MAITRE §4).
Prochaine tâche concrète : source maps (EX-IR-xx) puis sérialisation IEC 61131-10 / PLCopen avec aller-retour.

## Session 2026-12-10 (6) — Claude (Sonnet 5.5, palier P2) — contrat d'équivalence (brouillon)
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Modifications : analyse d'accès certains (ST/RLL/FBD ; tout le reste compté « usage non spécifié »), `EquivalenceContractBuilder` (brouillon haché, indépendant de la cible, 13 éléments A_DECIDER/NON_DETERMINE sur le corpus ST, aucune valeur inventée), commande `migrate contract`.
Tests exécutés : `dotnet test` → 140 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-10-CONTRAT-dotnet-test.log`) ; `migrate contract` (journal : `docs/journaux/2026-12-10-CONTRAT-migrate-contract.log`).
Mutations manuelles : 2 détectées (verdict inconditionnel toujours autorisé ; OTU classé en lecture).
Statut : BROUILLON NON APPROUVÉ, EN ATTENTE DE RELECTURE INDEPENDANTE ; le figeage exige l'approbation de l'utilisateur (horizon, tolérances, entrées, état initial = A_DECIDER).
Limites : alias non rattachés à leur cible (déclaré EQV-ALI-01) ; instructions/AOI/blocs : accès non spécifiés ; noyau d'exécution et exécution différentielle absents.
Prochaine tâche concrète : réponses D-01…D-09 ; relecture indépendante ; modèle d'ordonnancement (couche c).

## Session 2026-12-10 (5) — Claude (Sonnet 5.5, palier P1) — tâches + questions utilisateur
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi.
Modifications : validation des paramètres de tâches (`IrTask` : RateMs, Priority, WatchdogMs, Inhibited ; IR-TSK-01…08), `docs/QUESTIONS_UTILISATEUR.md` (lot D-01…D-09 avec valeurs par défaut et décisions en attente).
Tests exécutés : `dotnet test` → 120 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-10-TACHES-dotnet-test.log`).
Mutations manuelles : 3 détectées (dont une qui inventait une période par défaut).
Correction d'un défaut de test : noms de tâches dérivés de `GetHashCode()` (aléatoire par processus en .NET) → compteur déterministe.
Blocages : inchangés ; D-05 (export L5X réel) et D-09 (second agent) sont les plus décisifs.
Prochaine tâche concrète : réponses aux questions ; relecture indépendante ; contrat d'équivalence (P2).

## Session 2026-12-10 (4) — Claude (Sonnet 5.5, palier P1) — lecture SFC (amorce J6)
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi. Les quatre langages ST, RLL, FBD, SFC sont désormais lus par l'importeur ; seul le ST est analysé en profondeur (instructions et expressions typées).
Modifications : lecture du graphe SFC (`SfcElementDef`), IR (`IrSfc`, `IrSfcElement`, `IrSfcLink`), contrôles IR-SFC-01…05, corpus `corpus/synthetique/j6-sfc/Projet_SFC_Fictif.L5X`.
Tests exécutés : `dotnet test` → 105 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-10-SFC-dotnet-test.log`) ; `migrate import` du corpus SFC (journal : `docs/journaux/2026-12-10-SFC-migrate-import.log`).
Mutations manuelles : 4 détectées du premier coup.
Test modifié : `Elements_non_reconnus_…` utilise un type de routine inconnu (`LANGAGE_INCONNU`) comme exemple d'« opaque » (le SFC est désormais lu).
Réserve majeure : structure SFC écrite de mémoire, la moins sûre ; actions et conditions non analysées (INCONNU).
Prochaine tâche concrète : relecture indépendante (J1a + RLL + FBD + SFC) ; puis modèle d'ordonnancement des tâches (couche c) et contrat d'équivalence (P2).

## Session 2026-12-10 (3) — Claude (Sonnet 5.5, palier P1) — lecture FBD (amorce J5)
Jalon courant : J1a (inchangé). Aucun jalon J3–J6 franchi (génération, réimport et exécution différentielle absents).
Modifications : lecture des feuilles FBD dans l'importeur (`FbdSheetDef`), IR (`IrFbdSheet`, `IrFbdNode`, `IrFbdWire`, `SrcRef.Sheet/ElementId`), catalogue `blocs_fbd` (référencé, non vérifié), contrôles IR-FBD-01…07, corpus `corpus/synthetique/j5-fbd/Projet_FBD_Fictif.L5X`.
Tests exécutés : `dotnet test` → 97 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-10-FBD-dotnet-test.log`) ; `migrate import` du corpus FBD (journal : `docs/journaux/2026-12-10-FBD-migrate-import.log`).
Mutations manuelles : 3 détectées. Une (suppression du diagnostic « fil vers ID absent ») ne l'était PAS au premier essai : le test acceptait un autre diagnostic de même code ; test renforcé puis mutation rejouée et détectée.
Test modifié : `Elements_non_reconnus_…` passe de FBD à SFC comme exemple de contenu opaque (le FBD est désormais lu).
Réserve majeure : la structure FBD du L5X est écrite de mémoire (voir LIMITATIONS.md) ; à confronter à un export réel.
Prochaine tâche concrète : relecture indépendante (J1a + RLL + FBD) ; puis SFC.

## Session 2026-12-10 — Claude (Sonnet 5.5 selon l'environnement, palier P1)
Jalon courant : J1a (inchangé, en attente de relecture indépendante)
Modifications : `tools/gen_tracabilite.py` + `docs/EXIGENCES_TRACABILITE.md` (généré ; 17/99 identifiants ont au moins un test, 82 aucun — « lié » ne veut pas dire « satisfait »), attributs `[Trait("Exigence", …)]` sur les tests, vérification ajoutée à la CI.
Tests exécutés : `dotnet test` → 62 réussis / 0 échoué / 0 non exécuté ; `python3 tools/gen_tracabilite.py --check` → voir CI.
Blocages : inchangés. Hôtes refusés par le réseau de la session : plcopen.org, literature.rockwellautomation.com (documentation de référence non consultable ici : EX-NOR-05).
Prochaine tâche concrète : relecture indépendante de J1a ; parseur RLL (texte de rung) pour J4.

## Session 2026-12-10 (2) — Claude (Sonnet 5.5, palier P1) — parseur RLL (amorce J4)
Jalon courant : J1a (inchangé) ; travail préparatoire J4 (RLL). Aucun jalon J3–J6 n'est franchi : ses critères exigent génération, réimport et exécution différentielle.
Modifications : `src/Mgr.Adapters.Logix/Rll/RllSyntax.cs` (analyseur de rung), lecture des rungs dans l'importeur, IR (`IrRung`, `IrRllInstr`, `IrRllBranch`, `SrcRef.Rung`), catalogue `instructions_rll` (référencé, non vérifié), inventaire des instructions RLL, corpus `corpus/synthetique/j4-rll/Projet_RLL_Fictif.L5X` (contient volontairement un opérande `?` qui doit être signalé), CLI : affichage du rung.
Tests exécutés : `dotnet test` → 88 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-10-RLL-dotnet-test.log`) ; `migrate import` du corpus RLL → code 0, 1 erreur de diagnostic attendue IR-RLL-09 (journal : `docs/journaux/2026-12-10-RLL-migrate-import.log`).
Mutations manuelles : 2 (« ; » final facultatif ; jambe de branche perdue) → détectées, code restauré.
Test modifié : `Elements_non_reconnus_…` utilisait une routine RLL comme exemple d'« opaque » ; remplacée par une routine FBD car le RLL est désormais analysé (changement de capacité, pas d'assouplissement).
Exigences avancées : EX-IR-04 (LD : branches, ordre), EX-SCO-03 (partiel).
Blocages : inchangés.
Prochaine tâche concrète : relecture indépendante de J1a + RLL ; ensuite FBD (J5).

## Session 2026-12-09 (3) — Claude (Opus, palier non déterminé) — durcissement « aucune approximation »
Jalon courant : **J1a — critère atteint sous Linux, EN ATTENTE DE RELECTURE INDÉPENDANTE** (R-12)
Consigne de l'utilisateur : « Il faut un outil fiable, pas d'approximation. » Consignée dans `docs/LIMITATIONS.md`.
Modifications :
- Importeur L5X exhaustif par construction (filet de sécurité : tout élément non traité → INCONNU, conservé brut) ; valeurs initiales, valeurs par défaut, commentaires d'opérandes, descriptions localisées et contenu RLL/FBD/SFC conservés bruts ; un seul Controller accepté.
- IR : doublons de noms détectés (IR-DUP-01/02), références ambiguës (IR-RES-03), alias résolus dans leur portée de déclaration et cycles détectés (IR-ALI-01/02), numéros de ligne ST vérifiés (IR-ST-02/03), typage strict des littéraux (plages exactes, pas de promotion entier → réel), contrôle des affectations (IR-AFF-01, IR-TYP-07), toute routine avec diagnostic → PARTIELLE ; tâches → PARTIELLES (ordonnancement non modélisé).
- Analyseur ST : identifiants ASCII seulement.
- Défauts trouvés dans le code J1a de la session précédente et corrigés : perte silencieuse des sous-éléments de tags (`Data`, `Comments`), résolution « au premier trouvé » des doublons, alias résolu dans la mauvaise portée, récursion infinie possible sur un cycle d'alias, littéral entier promu en REAL sans le dire, affectation entier → BOOL acceptée sans diagnostic.
Tests exécutés :
- `dotnet test` → 62 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-09-J1a-fiabilite-dotnet-test.log`)
- `migrate import` du corpus → code 0, 12 ANALYSE, 3 ANALYSE_PARTIELLE, 2 avertissements IR-TYP-07 (journal : `docs/journaux/2026-12-09-J1a-fiabilite-migrate-import.log`). Ce résultat est **plus défavorable** que celui de la session (2) et il est exact : la session (2) acceptait à tort `P101.Marche := 1;`.
- Mutations manuelles (3) : absorption de sous-éléments de `<Line>`, oubli des `Comments`, précédence AND/OR → chacune détectée par au moins un test, code restauré.
Exigences avancées : EX-IMP-02, EX-IR-02, EX-IR-03, EX-SEC-01, R-08, EX-VAL-06.
Blocages : inchangés (D-03, D-05, D-06).
Décisions (ADR) : aucune nouvelle.
Prochaine tâche concrète : relecture indépendante de J1a (R-12) ; puis J2.

## Session 2026-12-09 (2) — Claude (Opus, palier non déterminé ; tâches de type P1)
Jalon courant : **J1a — critère de sortie atteint sous Linux, EN ATTENTE DE RELECTURE INDÉPENDANTE** (R-12)
Modifications : `Mgr.slnx`, `global.json`, `Directory.Build.props`, `src/Mgr.Core` (IR, contrat d'adaptateur, inventaire, SHA-256, XML durci, service d'import, écriture JSON + manifeste), `src/Mgr.Adapters.Logix` (modèle source L5X, importeur, analyseur ST, catalogue de types en JSON, constructeur d'IR), `src/Mgr.Cli` (exécutable `migrate`), `tests/Mgr.Core.Tests`, `corpus/synthetique/j1a-st/Projet_ST_Fictif.L5X`, CI `dotnet-linux`, ADR-0001 (proposée).
Tests exécutés :
- `dotnet test` → 40 réussis / 0 échoué / 0 non exécuté (journal : `docs/journaux/2026-12-09-J1a-dotnet-test.log`)
- `migrate import corpus/synthetique/j1a-st/Projet_ST_Fictif.L5X` → code 0, 15 objets ANALYSE, 0 diagnostic (journal : `docs/journaux/2026-12-09-J1a-migrate-import.log`)
- `python3 tools/check_repo.py` → OK
- Mutation manuelle (précédence AND/OR inversée) → 1 test rouge, puis code restauré (vérification que les tests détectent une régression ; non journalisé en fichier).
Exigences avancées : EX-ARC-01 (cœur + CLI), EX-ARC-03 (capacités déclarées, sélection par capacités), EX-ARC-04 (amorce : adaptateurs fictifs de test, pas encore l'adaptateur tiers complet de J2), EX-IR-01 (couches a et b seulement), EX-IR-02 (partiel : noms, commentaires de description, positions ligne/colonne ; commentaires ST non conservés dans l'IR), EX-IR-03 (SHA-256 de l'original), EX-IMP-01 (L5X complet, contrôleur entier), EX-IMP-02 (inventaire exhaustif avec statuts), EX-SEC-01 (DTD/entités refusées, taille bornée), R-08 (INCONNU motivés), R-09 (test d'architecture).
Blocages : J1b bloqué (D-03 Control Expert, D-06 Windows). Corpus réel absent (D-05) : seul un L5X **écrit à la main** est testé ; l'importabilité d'exports réels Studio 5000 n'est pas démontrée.
Décisions (ADR) : ADR-0001 proposée (pile .NET 10, découpage en 3 projets + tests).
Prochaine tâche concrète : relecture indépendante de J1a par un autre agent/modèle, puis J2 (IR multilangage, sérialisation IEC 61131-10/PLCopen, source maps, contrat d'équivalence) — en parallèle, obtenir de l'utilisateur un export L5X fictif réel produit par Studio 5000.

## Session 2026-12-09 (Claude, palier non déterminé)
Jalon courant : **J0 — partiellement réalisé**
Modifications : création du squelette du dépôt, `PROMPT_MAITRE.md` v2.1, CLAUDE.md/AGENTS.md, ENVIRONNEMENT, RISQUES, SEUILS (brouillon), MODELES (vide), HANDOFF, CI de contrôle.
Tests exécutés : `python3 tools/check_repo.py` → voir journal dans le HANDOFF.
Exigences avancées : EX-ARC-01 (squelette), EX-VAL-05 (seuils proposés, non approuvés).
Blocages :
- Dépôt GitHub public `Mcodea/mgr` créé par l'utilisateur ; push J0 effectué depuis cette session.
- .NET SDK absent : J1a non démarrable ici.
- Control Expert / SDK Rockwell absents : J1b bloqué (D-03, D-06).
Décisions (ADR) : aucune encore ; ADR-0001 (pile .NET) à écrire quand D-01…D-09 sont répondues.
Prochaine tâche concrète : l'utilisateur crée/pousse le dépôt et répond à D-01…D-09 ; puis lancer un agent sur un poste avec .NET pour J1a.

## Jalons
| Jalon | Statut |
|---|---|
| J0 | partiel (questions D-xx en attente ; ADR-0001 proposée) |
| J1a | critère atteint sous Linux (journaux joints) ; en attente de relecture indépendante |
| J1b | bloqué (D-03, D-06) |
| J2 → J12 | non démarrés |
