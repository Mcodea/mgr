# Fiche sémantique — CTU (Logix) — BROUILLON

Statut : brouillon, non vérifié sur contrôleur. Côté Control Expert : NON RELEVÉ.

## Faits relevés (documentation Rockwell, Studio 5000 v37/v38)
- CTU n'est pas disponible en texte structuré (ST) ; il existe en ladder (LD).
- Structure COUNTER : membres relevés CU, DN, OV, UN (BOOL) ; PRE, ACC (DINT). CD (CTD) non relevé.
- Le compteur s'incrémente quand l'échelon passe à vrai et que CU était faux (front montant).
- Au prescan, CU est mis à vrai.
- OV/UN : disponibles à partir de la version 38.02 (à confirmer par version de firmware).

## Hypothèses / inconnues
- Comportement de ACC aux bornes DINT (débordement, OV) : NON ÉTABLI.
- Effet d'une valeur PRE négative : NON ÉTABLI.
- Interaction avec RES : non relevée.

## Prise en charge dans le projet
- Interpréteur ST : appel non modélisé -> `Unsupported` (volontaire).
- Types : COUNTER connu partiellement dans `SymbolScope` (membres relevés seulement).
- Verdict d'équivalence autorisé : NON_PRIS_EN_CHARGE tant que la fiche n'est pas validée.
