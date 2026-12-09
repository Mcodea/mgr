# État du développement

## Session 2026-12-09 (Claude, P1)
Jalon courant : **J1a — CI verte, 13/13 tests sur Linux et Windows ; fusion dans main en attente**
Modifications : cœur .NET (`Mgr.Core`, `Mgr.Cli`), tests xUnit, échantillon L5X synthétique, CI Linux + Windows, ADR-0001 (proposée), docs/formats/L5X.md, fiche sémantique TON (brouillon, `docs/semantique/TON.md`), garde-fou CI du nombre de tests. Dépôt public `Mcodea/mgr` créé par l'utilisateur ; J0 poussé sur `main`.
Tests exécutés : `python3 tools/check_repo.py` → OK. Lecture XML de l'échantillon en Python → bien formé, structure conforme aux attentes des tests. CI GitHub Actions run 48398545862 (commit d7680bf) : build, tests, CLI = success sur ubuntu et windows ; annotation ubuntu : total=13 passed=13 failed=0 ; Windows : garde-fou (≥13 passés, 0 échoué) en succès, annotation illisible. Aucun SDK .NET local.
Exigences avancées (en code, non vérifiées par exécution) : EX-IMP-01 (partiel), EX-IMP-02 (partiel), EX-IR-03, EX-SEC-01 (DTD interdit, taille limitée), R-07 (détection safety), R-08 (éléments inconnus).
Blocages :
- Aucun SDK .NET ici ; build et tests dépendent de GitHub Actions.
- Control Expert / SDK Rockwell / Windows licencié : J1b bloqué (D-03, D-06).
- L'utilisateur n'a pas de PC ; D-01…D-09 sans réponse.
Décisions (ADR) : ADR-0001 proposée.
Prochaine tâche concrète : lexer/parser ST ; fusionner la branche via pull request (action de l'utilisateur), épingler xUnit, extraire le contenu des routines vers un modèle source.

## Jalons
| Jalon | Statut |
|---|---|
| J0 | partiel (documents ; D-xx à répondre) |
| J1a | critères techniques atteints (build, 13/13 tests, CLI) ; **à clôturer après fusion dans main** |
| J1b | bloqué (D-03, D-06) |
| J2 → J12 | non démarrés |
