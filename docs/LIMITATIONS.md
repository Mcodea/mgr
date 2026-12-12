# Limitations et garanties — état au 2026-12-09 (J1a)

Principe fixé par l'utilisateur (2026-12-09) : **« un outil fiable, pas d'approximation »**. Il précise R-01, R-02 et R-08 :
l'outil ne devine jamais. Ce qu'il ne sait pas établir avec certitude est marqué INCONNU, PARTIEL ou OPAQUE, avec un diagnostic.

## Ce qui est garanti et vérifié par des tests (`dotnet test`, 178 tests)
| Garantie | Comment c'est vérifié |
|---|---|
| Aucun élément XML du fichier source n'est perdu silencieusement : chaque élément est lu, ou conservé brut, ou inventorié INCONNU | filet de sécurité dans l'importeur + test d'injection d'un élément inconnu sous **chacun** des éléments du corpus |
| Valeurs initiales, valeurs par défaut et commentaires d'opérandes des tags conservés bruts (non interprétés) | test dédié |
| Contenu RLL/FBD/SFC et éléments opaques conservés bruts | test d'injection |
| Aucun nom n'est résolu « au premier trouvé » : doublons → erreur IR-DUP-01/02, référence ambiguë → IR-RES-03 | test dédié |
| Aucune conversion implicite n'est supposée : types différents → INCONNU + diagnostic (IR-TYP-05/07) ; un littéral entier n'est jamais promu en réel ; un littéral hors de la plage exacte du type est refusé | 15 cas de test sur les plages SINT…LREAL |
| Alias résolu dans sa portée de déclaration ; cycle d'alias détecté (pas de boucle infinie) | test dédié |
| Numéros de ligne ST absents, illisibles ou non croissants → erreur (positions non fiables signalées) | test dédié |
| L'analyseur ST ne lève jamais d'exception et est déterministe | 2 000 textes dégradés aléatoirement (graine fixe) |
| Identifiants non ASCII refusés (pas de tolérance au-delà de la syntaxe Logix) | test dédié |
| Toute routine portant un diagnostic est PARTIELLE, jamais ANALYSEE | tests IR |
| XML durci : DTD, entités, taille excessive refusées | tests dédiés |
| Empreinte SHA-256 de l'original avant toute interprétation ; sorties déterministes | vecteur FIPS 180 + double exécution comparée octet à octet |
| RLL : grammaire de rung stricte (séquences, branches imbriquées, jambes vides, opérandes avec virgules dans `[]` et `()`) ; tout texte hors grammaire est rejeté **en entier** et conservé brut avec sa raison | tests de syntaxe valides/invalides + 3 000 textes dégradés (graine fixe) |
| RLL : instruction inconnue, arité fausse, type du premier opérande incorrect (TON/TOF/RTO → TIMER, CTU/CTD → COUNTER), opérande illisible (ex. `?`), JSR vers routine absente, numéros et types de rung incohérents sont signalés | tests dédiés + corpus `corpus/synthetique/j4-rll/` (résultat exact vérifié) |
| FBD : graphe lu (blocs, entrées, sorties, connecteurs, fils) ; ID dupliqué, fil pendant, bloc inconnu, broche non précisée, opérande absent/illisible/non résolu signalés ; broche inexistante signalée seulement quand elle est démontrable (structure du catalogue ou AOI du projet) ; annotations graphiques conservées brutes (OPAQUE) | 9 tests dédiés + corpus `corpus/synthetique/j5-fbd/` + injection exhaustive |
| Une routine FBD n'est **jamais** déclarée « ANALYSEE » : l'ordre d'évaluation n'est pas modélisé | test sur le corpus + mutation détectée |
| SFC : structure lue d'après Rockwell 1756-RM014 chap. 11 (voir `docs/REFERENCES_RM014.md`) : étapes (préréglages, limites), actions (qualifiant, corps ST), transitions (condition ST), branches/jambes, liens, arrêts, retours de sous-routine, zones de texte, rattachements ; ID absent/dupliqué, lien pendant, étape initiale ≠ 1, booléen/qualifiant/condition illisible signalés ; conditions et corps alimentent l'analyse des accès | tests `SfcTests` (dont structure documentée) + corpus `corpus/synthetique/j6-sfc/` + injection exhaustive |
| Une routine SFC n'est **jamais** déclarée « ANALYSEE » | test sur le corpus + mutation détectée |
| Tâches : type, période, priorité (1..15), watchdog, inhibition lus et validés ; un paramètre absent reste `null` (aucune valeur par défaut inventée) ; période absente d'une tâche périodique, valeurs illisibles ou hors plage, type inconnu, plus d'une tâche continue, programme planifié deux fois ou inexistant signalés ; déclencheur d'une tâche événementielle conservé brut et signalé | 15 cas de test + corpus ST |
| Les tests détectent effectivement une régression | 19 mutations manuelles introduites puis retirées : toutes détectées (une d'entre elles ne l'était pas au départ : le test a été renforcé, puis la mutation rejouée) |

## Ce qui n'est PAS encore garanti (et ne doit pas être présenté comme tel)
| Limite | Conséquence | Ce qui lèverait la limite |
|---|---|---|
| Le seul L5X testé a été **écrit à la main** d'après la documentation publique | rien ne prouve que l'outil lit correctement un export réel de Studio 5000 | exports L5X fictifs produits par un vrai Studio 5000 (D-05), ou corpus public sous licence compatible |
| Le catalogue des types prédéfinis (TIMER, FBD_TIMER, COUNTER, STRING) et des instructions est **référencé, non vérifié** contre la documentation Rockwell versionnée | un membre manquant ou erroné fausse le typage | relecture contre le manuel de référence de la version visée (D-01) |
| Le catalogue curé des instructions RLL est désormais **cohérent avec Rockwell 1756-RM014** (arités fixes identiques, test dédié) et complété par les 199 mnémoniques ladder / 177 entrées ST de ses tables (existence, forme, nombre d'opérandes, page) ; **les rôles lecture/écriture, les types de retour et la sémantique restent non spécifiés**. Le manuel n'est pas un oracle d'arité (MAJ, MAM, MAS, MCLM, MAVE : écarts avec des exports réels, signalés en AVERTISSEMENT) ; `XRP` et les blocs FBD hors liste restent inconnus ; l'arité des appels d'AOI en RLL n'est pas vérifiée (avertissement IR-RLL-05) | un écart d'arité est signalé sans pouvoir dire si l'export ou le manuel a raison | export réel de chaque instruction visée, version du manuel correspondant à la version Studio 5000 |
| Les types des opérandes RLL autres que le premier ne sont pas contrôlés (aucune règle de typage des instructions n'est spécifiée) | une erreur de type sur MOV/ADD… n'est pas détectée | fiches EX-CNV-01 (P2) |
| **La structure FBD de L5X (éléments IRef/ORef/Block/Wire/ICon/OCon, attributs ID/Operand/FromParam/ToParam…) est reconstituée de mémoire** d'après la documentation publique, sans export réel pour la comparer | un export réel peut contenir d'autres éléments ou attributs (ils seraient signalés INCONNU, jamais ignorés) ou nommer différemment ce que l'outil attend | export L5X FBD réel et fictif (D-05) |
| Le catalogue des blocs FBD est référencé, non exhaustif et non vérifié ; les broches ne sont vérifiées que pour les structures du catalogue et les AOI | un bloc valide absent du catalogue est signalé à tort ; une broche fausse sur ADD, MOV… n'est pas détectée | manuel Rockwell (D-01) |
| Ordre d'évaluation FBD, rétroactions, ICon/OCon inter-feuilles : non modélisés | — | couche (c), J5 |
| **Le SFC est lu d'après la documentation 1756-RM014 mais n'a jamais été confronté à un export réel Studio 5000** (aucun SFC réel disponible) ; la sémantique d'exécution (qualifiants, minuteries, ordre d'évaluation) n'est pas modélisée | un export réel pourrait différer du manuel (le manuel est lui-même incohérent : Yes/No vs true/false, N vs NonStored) | export L5X SFC réel (D-05), puis modélisation de l'exécution |
| Règles d'alternance étape/transition, de cohérence des branches (divergence/convergence appariées), d'accessibilité des étapes : non vérifiées | un SFC structurellement invalide mais aux liens existants n'est pas détecté | J6 |
| Les opérandes d'étape ont un type INCONNU : `SFC_STEP` n'est pas dans le catalogue (membres non vérifiés) | — | manuel Rockwell (D-01) |
| La sémantique des instructions (TONR, AOI, conversions) n'est **pas** modélisée | l'IR décrit la structure et les types, pas le comportement | fiches EX-CNV-01 (P2) + relecture indépendante |
| Les commentaires ST ne sont pas portés dans l'IR (ils restent dans le texte source conservé) | non bloquant pour l'import ; requis pour la génération | J2 (source maps) |
| Le **modèle d'exécution** des tâches n'est pas construit (préemption, ordre d'exécution, cycle, watchdog en fonctionnement) : les tâches restent PARTIELLES. Les bornes vérifiées (priorité 1..15, une seule tâche continue, un programme dans une seule tâche) viennent de la documentation publique, non vérifiées contre le manuel de la version visée | une règle fausse produirait un faux diagnostic | couche (c), J7 ; manuel Rockwell (D-01) |
| Pas de relecture indépendante (R-12) : un seul agent a écrit le code et les tests | le travail reste « EN ATTENTE DE RELECTURE INDÉPENDANTE » | relecture par un autre agent ou modèle, avec ses propres tests |
| Aucune génération, compilation ni exécution côté cible | aucune migration n'est qualifiée | J1b (Control Expert, D-03/D-06) |

## Contrat d'équivalence (brouillon, EX-EQV-01)

- Le contrat est un **brouillon non approuvé** : horizon, tolérances, entrées observables, état initial et relation de temps restent `A_DECIDER` ou `NON_DETERMINE`. Aucun chiffre n'est proposé ; `UnconditionalVerdictAllowed` reste faux tant qu'un élément n'est pas `DERIVE`.
- L'analyse d'accès ne déclare que des lectures/écritures certaines (affectation ST, XIC/XIO/OTE/OTL/OTU, IRef/ORef FBD). Appels d'instructions, d'AOI et blocs : comptés « non spécifiés », jamais devinés. Les accès via alias ne sont pas rattachés à la cible (EQV-ALI-01).
- Le rôle (entrée/sortie/interne) des variables est `INCONNU` : seule l'utilisateur ou un E/S réel peut le fixer.
- Les comptages de lectures/écritures par variable sont des **bornes inférieures** dès que `AccessCountsAreLowerBounds` est vrai (usages non spécifiés, routines partielles, erreurs). Ils ne sont exacts que si cet indicateur est faux.
- Les instructions à valeur de retour ne sont PAS tenues pour pures (catalogue non vérifié) ; seules les conversions X_TO_Y le sont.

## Confrontation à des fichiers réels (voir `docs/RAPPORT_IMPORT_REEL.md`)

- 485 exports réels importés sans plantage, mais seules 160 routines ST sur 640 et 2 routines RLL sur 42 sont entièrement analysées ; le reste porte des diagnostics (catalogue incomplet, arguments omis, tags de modules).
- FBD : confronté à 7 routines réelles seulement (toutes PARTIELLES, fonctions non spécifiées) ; SFC : **jamais** confronté à du réel.
- Non-perte des instructions ST vérifiée en nombre sur des routines réelles (0 écart sur 625 routines sans instruction inconnue) ; cela ne vaut pas preuve de compréhension sémantique.
- Le catalogue d'instructions est complété d'après RM014 (voir `docs/REFERENCES_RM014.md`) ; rôles des opérandes, types de retour et sémantique restent non spécifiés. Le manuel 1756-RM003 (sémantique des instructions) n'est toujours pas disponible. Aucune instruction n'est ajoutée de mémoire.

| Renommages de mnémoniques v36 (16 paires) : table fournie par l'utilisateur, pages Rockwell non lues par la session ; équivalence sémantique, signatures, effets de bord, comportements aux limites, disponibilité par CPU/firmware/langage **non vérifiés** ; application aux blocs FBD par analogie | un nouveau nom pourrait avoir une signature ou une sémantique différente de l'ancien ; une disponibilité limitée serait ignorée | RM003 de la version visée ; exports réels FBD/ST v36+ |
- **SFC/FBD publics (L5Sharp, MIT, Studio 5000 v32.02 déclaré)** : deux exports routine seulement, source unique, authenticité et compilation **non démontrées**. Reconnaissance syntaxique acquise sur ces fichiers ; sémantique d'exécution SFC (ordre de tir, qualificateurs, conditions) et fonction des blocs/`__F` FBD **non spécifiées** ; aucune qualification fonctionnelle. Une condition de transition contenant `:=` reste une ERREUR (forme non documentée comme expression). `Dependencies` et `SignatureHistory` restent INCONNU (conservés bruts).
- **Exports partiels (type de données, module, rung, instruction, tendance)** : refusés explicitement (« élément Controller absent ») ; 16 des 43 autres fichiers du dépôt L5Sharp sont dans ce cas. Pas de perte silencieuse, mais non pris en charge.
- **RM003 / RM006 / RM018** : lus (session 21) — RM018B et RM006Q fournis par l'utilisateur, RM003Z copie tierce ; hôtes officiels Rockwell toujours en 403 (non contourné). Le référentiel sémantique (`docs/REFERENTIEL_SEMANTIQUE.md`) est une extraction automatique **non relue** : rôles ladder non déduits, limites non exhaustives, mouvement/E-S non couverts, RM003Z non vérifiable auprès de l'éditeur.
