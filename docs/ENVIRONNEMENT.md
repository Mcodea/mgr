# Environnement (mis à jour à chaque session)

## Session 2026-12-09 — environnement de l'agent Claude
| Élément | Constaté |
|---|---|
| OS | Linux x86_64 |
| .NET SDK | **absent** |
| Python | 3.13 |
| Git | 2.43 |
| Accès GitHub | **jeton GH_TOKEN invalide** : création et push impossibles |
| Installation de paquets (pip/npm/NuGet) | refusée (réseau Bash désactivé) |
| Studio 5000 / Logix Designer / SDK / Echo | absents |
| Control Expert / UDE / PLC Simulator | absents |
| Windows | absent |

## Conséquences
- J1a (cœur .NET) **non démarrable** ici : pas de SDK .NET, pas de compilation possible.
- J1b (import et build réels dans Control Expert) **bloqué** : D-03, D-06.
- Seuls des documents, scripts Python et contrôles de dépôt sont réalisables dans cet environnement.
