# Journal des agents (ajout seulement)

| Date (UTC) | Agent | Modèle | Palier | Action |
|---|---|---|---|---|
| 2026-12-09 | Claude | non consigné | P1 | J0 : squelette du dépôt, prompt maître v2.1, risques, seuils proposés, CI de contrôle |
| 2026-12-09 | Claude | Opus (famille Claude 5) | non déterminé (MODELES.md vide) ; tâche de type P1 | J1a : solution .NET 10, import L5X sécurisé, analyseur ST, IR typée, inventaire, SHA-256, CLI `migrate import`, 40 tests verts, CI .NET |
| 2026-12-09 | Claude | Opus (famille Claude 5) | non déterminé | J1a durcissement « aucune approximation » : importeur exhaustif, typage strict, 6 défauts corrigés, 62 tests verts, `docs/LIMITATIONS.md` |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Matrice de traçabilité générée ; parseur RLL (grammaire stricte, IR, inventaire), corpus RLL, 88 tests verts |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Lecture FBD (graphe, contrôles IR-FBD), corpus FBD, 97 tests ; un test trop faible détecté par mutation et renforcé |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Lecture SFC (graphe, contrôles IR-SFC), corpus SFC, 105 tests, 4 mutations détectées |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Validation des paramètres de tâches (IR-TSK), lot de questions D-01…D-09, 120 tests, 3 mutations détectées |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P2 | Contrat d'équivalence brouillon (analyse d'accès certains, empreinte, CLI `contract`), 140 tests, 2 mutations détectées ; en attente de relecture indépendante |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Adaptateur tiers fictif TinyPLC (EX-ARC-04), 145 tests, travail poursuivi sur valeurs par défaut |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Audit de fiabilité de l'analyse d'accès : 2 défauts propres corrigés, 148 tests, 2 mutations de production détectées |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Audit parseur RLL (aucun défaut), tests de robustesse CRLF/BOM/UTF-16 sur 4 corpus, 156 tests |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Import de 485 L5X réels (MIT, hors dépôt) : 3 défauts de l'outil corrigés, rapport agrégé, 161 tests |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Second lot réel avec FBD (sans licence, local seulement) : élément Function et adresses à deux-points corrigés, 166 tests, 5 mutations détectées |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Contrôle de non-perte des instructions ST sur 625 routines réelles (0 écart), test permanent, 167 tests |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Troisième lot : 2 projets contrôleur complets (local, origine générée), constat consigné, aucun code modifié |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Quatrième lot (3 fichiers, local) : accès dynamique à un bit, bruit sous appel inconnu, 171 tests, 5 mutations détectées |
| 2026-12-10 | Claude | Sonnet 5.5 (indiqué par l'environnement) | P1 | Arguments omis et préfixe `\` : 640/640 routines ST LogixLibraries sans instruction inconnue, 178 tests, 5 mutations détectées ; manuels Rockwell inaccessibles (403 du CDN) |
| 2026-12-12 | Codex | GPT-6.2 Astra | P1 | J1b : plan cible ST structurel, relecture et tests indépendants, 298 tests Linux réussis. |
| 2026-12-12 | Codex | GPT-6.2 Sol | P2 | J3 : comparateur de traces, procédure locale, relecture indépendante et 310 tests Linux réussis. |
| 2026-12-12 | Codex | GPT-6.2 Sol | P2 | J3 : rejeu ST et production de traces, relecture indépendante et 321 tests Linux réussis. |
