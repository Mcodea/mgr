# État du développement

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
| J0 | partiel (documents ; questions D-xx et ADR restants) |
| J1a | non démarré (bloqué : .NET absent) |
| J1b | bloqué (D-03, D-06) |
| J2 → J12 | non démarrés |
