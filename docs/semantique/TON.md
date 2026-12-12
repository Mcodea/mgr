# Fiche d'instruction — TON (temporisation à l'enclenchement)

Exigence : EX-CNV-01. **Statut : BROUILLON, non qualifié.** Aucun test de conversion n'existe encore pour cette fiche.

## Source Logix (faits relevés dans la documentation Rockwell en ligne, versions 37.00 à 38.02)
Pages : « Timer On Delay (TON) », Studio 5000 Logix Designer, jeu d'instructions (timers et compteurs).

| Point | Constat documentaire |
|---|---|
| Langages | Disponible en LD. Les pages consultées indiquent **non disponible en ST** et **non disponible en FBD** (formulation à reconfirmer sur la version exacte du projet). |
| Type de temporisateur | Temporisateur **non rémanent** (« non-retentive ») qui accumule le temps lorsqu'il est validé. |
| Structure (CPU anciennes : 5570 et antérieures) | `TIMER` avec `.EN`, `.TT`, `.DN`, `.PRE` (DINT, unité 1 ms), `.ACC` (DINT, millisecondes écoulées). |
| Structure (5380, 5580, 5590, pages v38.x) | `TIMER_T`, avec `Preset` et `Accum` de type **TIME**. **Le type change selon la génération de CPU** : règle de conversion dépendante du profil. |
| `.EN` | Contient la condition d'entrée de la rung à la dernière exécution. |
| `.TT` | Vrai pendant que le chronométrage est en cours. |
| `.DN` | Vrai quand le chronométrage est terminé **ou en pause**. La doc précise qu'on peut mettre en pause en forçant `.DN` à vrai et reprendre en le remettant à faux. |
| Condition d'entrée fausse | Sortie de rung = entrée de rung ; `.EN`, `.TT`, `.DN` mis à faux ; `.ACC` remis à zéro. |
| Condition d'entrée vraie | Sortie de rung = entrée de rung ; suite décrite par l'organigramme « TON Flow Chart (True) » (**non relevé ici**). |
| Prescan | `.EN`, `.TT`, `.DN` à faux ; `.ACC` à zéro. |
| Postscan | `.EN`, `.TT`, `.DN` à faux ; `.ACC` à zéro. |
| Mécanisme | Le chronomètre fonctionne par différence entre l'heure courante et celle du dernier balayage (« How a Timer Runs »). Le détail exact (résolution, effet de la durée de scan) **reste à lire**. |

## Recoupement avec les manuels officiels (session 21, ajouté lors de la réconciliation de branches)
Les faits ci-dessus (prescan, postscan, rung faux, `.EN/.TT/.DN`, `.ACC`, défauts `.PRE < 0` et `.ACC < 0` = type 4 code 34, TIMER en DINT ms, TIMER_T en TIME) sont **recoupés** par l'extraction de RM018B p. 127-130 (voir `docs/REFERENTIEL_SEMANTIQUE.md`, tests `SemanticCatalogTests`). Condition vraie : « See TON Flow Chart (True) » reste un organigramme non extrait.

## Cible IEC (informations générales, à confirmer pour Control Expert)
Pour un `TON` IEC 61131-3 documenté par Schneider pour **Machine Expert** (produit différent de Control Expert) : entrées `IN` (BOOL) et `PT` (TIME), sorties `Q` (BOOL) et `ET` (TIME) ; un front montant de `IN` démarre le chronométrage ; `Q` est vrai si `IN` est vrai et `ET >= PT`.
**Non vérifié pour Control Expert / M580** : le manuel « Program Languages and Structure » de Control Expert doit être consulté (version exacte du logiciel, D-03). Aucune hypothèse n'est retenue tant que ce point n'est pas lu.

## Écarts sémantiques identifiés (à traiter, pas à supposer)
1. **Structure vs bloc fonctionnel** : `.PRE`/`.ACC`/`.EN`/`.TT`/`.DN` (accès direct par d'autres instructions ou par le SCADA) n'ont pas d'équivalent nominal dans `TON` IEC (`PT`, `ET`, `Q`). Les lectures et écritures de ces membres dans le reste du programme doivent être inventoriées et converties explicitement.
2. **Écriture de `.DN` pour mettre en pause** : comportement propre à Logix, sans équivalent IEC évident ; si le source l'utilise, la conversion est une incompatibilité à signaler ou un bloc de compatibilité à qualifier.
3. **Unités et types** : DINT en ms (anciennes CPU) contre TIME (nouvelles CPU et IEC).
4. **Prescan / postscan** : remise à zéro documentée côté Logix ; comportement équivalent côté cible à établir (premier cycle, démarrage à chaud/froid).
5. **Dépendance au temps de scan** : à documenter côté Logix et côté cible avant toute équivalence temporelle ; les tolérances doivent figurer dans le contrat d'équivalence.
6. **Appel conditionnel** (TON dans une routine non exécutée ou sauté par JMP/JSR) : l'état du temporisateur n'est pas remis à jour ; cas à tester.

## Tests requis avant qualification (non écrits)
- Enclenchement simple, désenclenchement avant fin, pause via `.DN`, changement de `.PRE` en cours de chronométrage, démarrage à chaud et à froid, prescan, appel conditionnel, valeurs limites de `.PRE` (0, négatif, maximal).
- Exécution comparée sur Logix Echo / simulateur Control Expert (D-03, D-06) : **non disponible actuellement**.
