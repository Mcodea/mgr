# ADR-0001 — Pile technique du cœur

Statut : **proposée** (en attente de confirmation de l'utilisateur, D-09) — 2026-12-09

## Contexte
EX-ARC-05 demande C#/.NET LTS. Au 2026-12-09, .NET 8 est hors support (fin de support en novembre 2026) ; .NET 10 est la version LTS courante.

## Décision
- Cible `net10.0` (fichier `Directory.Build.props`).
- Tests : xUnit (versions flottantes mineures tant qu'aucune compilation réelle n'a eu lieu ; **à épingler** après le premier build vert).
- Cœur (`Mgr.Core`) sans dépendance externe en J1a, uniquement la bibliothèque standard.
- CLI minimale (`Mgr.Cli`, binaire `mgr`).
- Intégration continue : GitHub Actions sur Linux et Windows (les runners hébergés fournissent le SDK .NET).

## Conséquences
- Le code écrit avant le premier build CI est **non compilé** : il ne compte pas comme jalon franchi.
- Si `net10.0` n'est pas disponible sur les runners, le build échoue visiblement ; repli à décider avec l'utilisateur, pas en silence.
- WPF, COM et SDK constructeurs ne seront ajoutés que dans des projets Windows séparés (EX-ARC-02).

## Alternatives écartées
- Python pour le cœur : rapide à prototyper mais contredit EX-ARC-05 ; non retenu sans décision de l'utilisateur.
