# Fiche sémantique — TONR / RTOR (Logix, usage en ST) — BROUILLON

Statut : brouillon, non vérifié sur contrôleur. Côté Control Expert : NON RELEVÉ.

## Faits relevés (documentation Rockwell, Studio 5000 v37/v38)
- En ST, TONR et RTOR utilisent la structure FBD_TIMER.
- Membres relevés : EnableIn, TimerEnable, Reset (BOOL) ; PRE (DINT) ; EnableOut, EN, TT, DN (BOOL) ; ACC ; Status.
- Incohérence documentaire : ACC est DINT sur RTOR mais listé BOOL sur la page TONR. Le projet retient DINT (hypothèse, à vérifier sur contrôleur ou export réel).
- TON (pour comparaison) : non rétentif ; échelon faux remet EN/TT/DN et ACC à 0 ; TIMER (DINT en ms) vs TIMER_T (TIME) sur 5380/5580/5590.

## Hypothèses / inconnues
- Granularité et horloge de ACC (tick vs durée de balayage) : NON ÉTABLIES.
- Comportement de Reset et de TimerEnable simultanés : NON ÉTABLI.
- Valeur de Status : NON RELEVÉE.

## Prise en charge dans le projet
- Interpréteur ST : appel non modélisé -> `Unsupported` (test `Instruction_non_modelisee...`).
- Verdict d'équivalence autorisé : NON_PRIS_EN_CHARGE tant que la fiche n'est pas validée.

## Recoupement avec les manuels officiels (session 21)
- L'incohérence « ACC est BOOL sur la page TONR, DINT sur RTOR » est **confirmée dans les deux éditions lues** (RM018B nov. 2026 et RM003Z sept. 2024) : elle est dans le manuel, pas dans l'extraction. Hypothèse DINT toujours non vérifiée sur contrôleur/export réel.
- Les conditions d'exécution ST (Prescan, EnableIn faux/vrai, Instruction first run/scan, Reset, Postscan) sont extraites dans `logix-semantique.json` ; leur lecture humaine reste à faire avant toute règle de conversion.
