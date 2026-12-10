# HANDOFF — 2026-12-10 UTC
De : Claude (Opus puis Sonnet 5.5 selon l'environnement ; palier non déterminé car `MODELES.md` vide — tâches traitées comme P1)   Vers : prochain agent disponible
Jalon courant : J1a (critère atteint sous Linux, en attente de relecture)   Branche : claude/mgr-github-u5ejck   Dernier commit : voir `git log -1`
État réel des tests : `dotnet test` → 120 verts / 0 rouge / 0 non exécuté ; `python3 tools/check_repo.py` → OK (journaux : `docs/journaux/2026-12-10-TACHES-*.log`)
**Consigne de l'utilisateur : « un outil fiable, pas d'approximation ».** Lire `docs/LIMITATIONS.md` avant toute modification : ne jamais affaiblir une garantie listée, ne jamais accepter silencieusement ce qui n'est pas spécifié.
Fait depuis le dernier relais :
- Solution .NET 10 : `Mgr.Core` (noyau sans constructeur), `Mgr.Adapters.Logix` (L5X + ST), `Mgr.Cli` (`migrate import`), `tests/Mgr.Core.Tests`.
- `migrate import <L5X> [--sortie dir]` → `inventaire.json`, `ir.json`, `manifeste.json` (SHA-256 de l'original et des sorties), sorties déterministes.
- Corpus synthétique `corpus/synthetique/j1a-st/Projet_ST_Fictif.L5X` : 1 programme ST, 1 UDT, 1 AOI ST, 1 temporisateur (TONR/FBD_TIMER), 1 alias, 1 tâche périodique.
- CI : job `dotnet-linux` (build Release, tests, import de fumée).
En cours, non terminé : rien de partiellement écrit. Réservation `docs/claims/J1a-l5x-import.md` à libérer après relecture.
Prochaine action concrète : relecture indépendante (R-12) de `src/Mgr.Adapters.Logix/St/StSyntax.cs` et `IrBuilder.cs` par un autre agent ou modèle, avec ses propres tests ; puis démarrer J2 depuis `src/Mgr.Core/Ir/IrModel.cs`.
Pièges découverts :
- Le SDK .NET n'est pas préinstallé : `apt-get install -y dotnet-sdk-10.0` (Ubuntu 24.04) fonctionne dans l'environnement cloud.
- Le critère J1a cite « 1 TON » : en ST Logix le temporisateur s'écrit `TONR(FBD_TIMER)` ; TON/TIMER est l'instruction ladder. Le corpus utilise donc TONR. **À confirmer par l'utilisateur** (ou ajouter une routine RLL avec TON en J4).
- Le L5X du corpus est écrit à la main d'après la documentation publique : sa conformité à un export réel Studio 5000 n'est pas démontrée (EX-NOR-03).
- Les membres BOOL d'un UDT sont des `BIT` adossés à un `SINT` caché (`ZZZZZZZZZZ…`) : conservés et liés dans l'IR (`bitOf`, `bitHost`).
- Aucune règle de conversion implicite n'est encodée : opérations ou affectations entre types différents → INCONNU ou diagnostic (IR-TYP-05/07). Le corpus contient `P101.Marche := 1;` : c'est volontairement signalé (ne pas modifier le corpus pour « verdir », R-03).
- Les commentaires ST ne sont pas encore portés dans l'IR (ils restent dans le modèle source via les lignes brutes).
- RLL et FBD : analysés (structure, opérandes typés ; FBD toujours PARTIELLE car ordre d'évaluation non modélisé) ; SFC : graphe lu, toujours PARTIELLE (actions et conditions de transition = INCONNU, conservées brutes). Les structures FBD et SFC du L5X sont écrites de mémoire (SFC : la moins sûre) : à confronter à des exports réels. Le corpus RLL contient volontairement un opérande `?` : le diagnostic IR-RLL-09 est le résultat attendu, ne pas « corriger » le corpus (R-03).
Décisions en attente de l'utilisateur : voir `docs/QUESTIONS_UTILISATEUR.md` (lot unique D-01…D-09 + 4 décisions) — toujours sans réponse ; approbation d'ADR-0001 ; interprétation TON/TONR ; fourniture d'un export L5X fictif réel (D-05).
Palier recommandé pour la suite : P1 pour J2 sérialisation/persistance ; P2 pour le contrat d'équivalence et toute règle de typage/conversion ; P3 pour la relecture.
