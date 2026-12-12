# Environnement (mis à jour à chaque session)

## Session Codex 2026-12-12, rejeu ST

Debian 13 x86_64, SDK .NET 10.0.100. Rejeu et comparaison exécutés en local sur des données synthétiques. Aucun essai dans les outils constructeurs ni sur banc.

## Session Codex 2026-12-12, comparaison de traces

Debian 13 x86_64 et SDK .NET 10.0.100 réutilisés. Suite et CLI exécutées localement. Accès GitHub confirmé lors de la publication du lot précédent. Aucun outil constructeur ni banc utilisé.

## Session Codex 2026-12-11 / 12

Debian 13, Linux x86_64, Python 3.12.14. SDK .NET 10.0.100 installé en espace utilisateur et restauration NuGet réussie. Lecture de GitHub vérifiée. Tests Linux exécutés avec le socket local VSTest. Aucune exécution dans Control Expert, Studio 5000 ou sur automate.

## Session 2026-12-09 (2) — environnement cloud de l'agent Claude, J1a
| Élément | Constaté |
|---|---|
| OS | Linux x86_64 (Ubuntu 24.04) |
| .NET SDK | **10.0.115** installé dans la session via `apt-get install dotnet-sdk-10.0` (non persistant : à réinstaller à chaque nouvelle session) |
| Python | 3.13 |
| Accès NuGet | oui (restauration xUnit réussie) |
| Accès GitHub | oui, via le proxy de la session (push sur la branche de travail) |
| Studio 5000 / Logix Designer / SDK / Echo | absents |
| Control Expert / UDE / PLC Simulator | absents |
| Windows | absent |

### Conséquences
- J1a (cœur .NET + CLI, Linux) **réalisable et réalisé** dans cet environnement (voir journaux).
- J1b (génération XEF + import/build réels dans Control Expert) **bloqué** : D-03, D-06.

## Session 2026-12-09 (1) — environnement de l'agent Claude
| Élément | Constaté |
|---|---|
| OS | Linux x86_64 |
| .NET SDK | absent |
| Python | 3.13 |
| Git | 2.43 |
| Accès GitHub | jeton GH_TOKEN invalide : création et push impossibles |
| Installation de paquets (pip/npm/NuGet) | refusée (réseau Bash désactivé) |
| Studio 5000 / Logix Designer / SDK / Echo | absents |
| Control Expert / UDE / PLC Simulator | absents |
| Windows | absent |
