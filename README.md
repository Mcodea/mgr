# mgr

Plateforme locale de migration et de qualification de programmes d'automates industriels.
V1 : Allen-Bradley (Studio 5000 / RSLogix 5000) vers Schneider Modicon M580 (Control Expert), en ST, LD, FBD et SFC.

**Statut : J1a (import L5X → inventaire + IR + SHA-256, sous Linux) ; ST analysé, RLL/FBD/SFC lus structurellement ; en attente de relecture indépendante. Aucune migration n'est qualifiée.** Garanties et limites : `docs/LIMITATIONS.md`. Voir `docs/DEVELOPMENT_STATUS.md`.

## Démarrage rapide
```
dotnet test                                    # .NET 10 SDK requis (global.json)
dotnet run --project src/Mgr.Cli -- import corpus/synthetique/j1a-st/Projet_ST_Fictif.L5X --sortie sortie/
```
Sorties : `inventaire.json`, `ir.json`, `manifeste.json` (empreintes SHA-256).

Pour préparer la revue des appels ST avant migration vers un M580 standard :

```sh
dotnet run --project src/Mgr.Cli -- plan-cible corpus/synthetique/j1a-st/Projet_ST_Fictif.L5X --sortie sortie/
```

Le fichier `plan-cible.json` localise les appels, indique les références source disponibles et conserve les diagnostics d’import. Le plan reste bloqué en l’absence de règles de conversion démontrées. [Périmètre du plan cible](docs/adr/0002-plan-cible-structurel.md).

Pour produire un relevé avec l’interpréteur interne, utiliser `migrate rejouer-st source.L5X scenario.json`. Pour comparer deux relevés de simulation, utiliser `migrate comparer-traces source.json cible.json`. [Protocole, format des traces et exemple](tools/qualif-locale/README.md).

- Cahier des charges de référence : `docs/PROMPT_MAITRE.md`
- Reprise de travail entre agents : `docs/HANDOFF.md`
- Risques : `docs/RISQUES.md` — Seuils proposés (non approuvés) : `docs/SEUILS.md`

Ce dépôt est **public** (décision de l'utilisateur, 2026-12-09) : il ne doit contenir que des données fictives ou publiques autorisées. Aucun programme industriel réel, secret ou trace confidentielle.
