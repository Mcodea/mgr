# État du développement

## Session 2026-12-09 (Claude, P1)
Jalon courant : **J3 (ST) — interpréteur de référence écrit ; CI verte, garde-fou ≥57 tests passés sur Linux et Windows ; fusion dans main en attente**
Modifications : références croisées ST et extraction des tags/types (J3), lexer et parser ST (J3, début), cœur .NET (`Mgr.Core`, `Mgr.Cli`), tests xUnit, échantillon L5X synthétique, CI Linux + Windows, ADR-0001 (proposée), docs/formats/L5X.md, fiche sémantique TON (brouillon, `docs/semantique/TON.md`), garde-fou CI du nombre de tests. Dépôt public `Mcodea/mgr` créé par l'utilisateur ; J0 poussé sur `main`.
Tests exécutés : `python3 tools/check_repo.py` → OK. CI GitHub Actions run 48403198724 (commit d9eb0f9) : repo-checks, dotnet ubuntu, dotnet windows = success, y compris l'étape « Garde-fou - au moins 57 tests réellement exécutés » (≥57 passés, 0 échoué ; annotation de comptage non relue). Aucun SDK .NET local. L'interpréteur n'est PAS qualifié : jamais confronté à une exécution constructeur.
Exigences avancées (en code, non vérifiées par exécution) : EX-IMP-01 (partiel), EX-IMP-02 (partiel), EX-IR-03, EX-SEC-01 (DTD interdit, taille limitée), R-07 (détection safety), R-08 (éléments inconnus).
Blocages :
- Aucun SDK .NET ici ; build et tests dépendent de GitHub Actions.
- Control Expert / SDK Rockwell / Windows licencié : J1b bloqué (D-03, D-06).
- L'utilisateur n'a pas de PC ; D-01…D-09 sans réponse.
Décisions (ADR) : ADR-0001 proposée.
Prochaine tâche concrète : fiches TONR/CTU et interpréteur de référence ST ; documenter COUNTER/CONTROL ; fusionner la branche via pull request (action de l'utilisateur), épingler xUnit, extraire le contenu des routines vers un modèle source.

## Jalons
| Jalon | Statut |
|---|---|
| J0 | partiel (documents ; D-xx à répondre) |
| J1a | critères techniques atteints (build, tests, CLI) ; **à clôturer après fusion dans main** |
| J1b | bloqué (D-03, D-06) |
| J2 | non démarré |
| J3 (ST) | **en cours** : lexer, parser, références croisées testés en CI ; reste interpréteur, génération, comparaison |
| J4 → J12 | non démarrés |
