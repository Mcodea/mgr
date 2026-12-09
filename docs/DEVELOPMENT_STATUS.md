# État du développement

## Session 2026-12-09 (Claude, P1)
Jalon courant : **J1a — code écrit, non compilé ; en attente du premier build CI**
Modifications : cœur .NET (`Mgr.Core`, `Mgr.Cli`), tests xUnit, échantillon L5X synthétique, CI Linux + Windows, ADR-0001 (proposée), docs/formats/L5X.md. Dépôt public `Mcodea/mgr` créé par l'utilisateur ; J0 poussé sur `main`.
Tests exécutés : `python3 tools/check_repo.py` → OK. Lecture XML de l'échantillon en Python → bien formé, structure conforme aux attentes des tests. **Aucun test .NET exécuté** (pas de SDK dans l'environnement).
Exigences avancées (en code, non vérifiées par exécution) : EX-IMP-01 (partiel), EX-IMP-02 (partiel), EX-IR-03, EX-SEC-01 (DTD interdit, taille limitée), R-07 (détection safety), R-08 (éléments inconnus).
Blocages :
- Aucun SDK .NET ici ; build et tests dépendent de GitHub Actions.
- Control Expert / SDK Rockwell / Windows licencié : J1b bloqué (D-03, D-06).
- L'utilisateur n'a pas de PC ; D-01…D-09 sans réponse.
Décisions (ADR) : ADR-0001 proposée.
Prochaine tâche concrète : lire le résultat de la CI de la branche `agent/claude/J1a-l5x-inventory` et corriger.

## Jalons
| Jalon | Statut |
|---|---|
| J0 | partiel (documents ; D-xx à répondre) |
| J1a | **code écrit, non compilé** ; non franchi tant que la CI n'est pas verte |
| J1b | bloqué (D-03, D-06) |
| J2 → J12 | non démarrés |
