# État du développement

## Session 2026-12-09 (Claude, P1)
Jalon courant : **J1a — CI verte sur Linux et Windows ; nombre de tests exécutés non confirmé**
Modifications : cœur .NET (`Mgr.Core`, `Mgr.Cli`), tests xUnit, échantillon L5X synthétique, CI Linux + Windows, ADR-0001 (proposée), docs/formats/L5X.md. Dépôt public `Mcodea/mgr` créé par l'utilisateur ; J0 poussé sur `main`.
Tests exécutés : `python3 tools/check_repo.py` → OK. Lecture XML de l'échantillon en Python → bien formé, structure conforme aux attentes des tests. CI GitHub Actions run 48395221579 (commit a28eb1d) : build, tests et CLI = success sur ubuntu et windows. **Non confirmé** : le nombre de tests exécutés (9 attendus). Aucun SDK .NET local.
Exigences avancées (en code, non vérifiées par exécution) : EX-IMP-01 (partiel), EX-IMP-02 (partiel), EX-IR-03, EX-SEC-01 (DTD interdit, taille limitée), R-07 (détection safety), R-08 (éléments inconnus).
Blocages :
- Aucun SDK .NET ici ; build et tests dépendent de GitHub Actions.
- Control Expert / SDK Rockwell / Windows licencié : J1b bloqué (D-03, D-06).
- L'utilisateur n'a pas de PC ; D-01…D-09 sans réponse.
Décisions (ADR) : ADR-0001 proposée.
Prochaine tâche concrète : confirmer 9 tests exécutés, fusionner la branche via pull request, épingler xUnit.

## Jalons
| Jalon | Statut |
|---|---|
| J0 | partiel (documents ; D-xx à répondre) |
| J1a | CI verte ; **non franchi** tant que le nombre de tests exécutés n'est pas confirmé et la branche fusionnée |
| J1b | bloqué (D-03, D-06) |
| J2 → J12 | non démarrés |
