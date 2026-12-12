# ADR-0001 — Pile technique du cœur multiplateforme

Statut : **PROPOSÉE** (2026-12-09, Claude) — à approuver par l'utilisateur ; relecture par un autre agent souhaitée (R-12, décision structurante P3).

## Contexte
EX-ARC-05 impose C#/.NET LTS. J1a exige un cœur + CLI testés sous Linux. D-01…D-09 restent sans réponse.

## Décision proposée
- .NET 10 LTS (SDK épinglé via `global.json`, `rollForward: latestFeature`), C# `latest`, avertissements traités comme erreurs, globalisation invariante, build déterministe.
- Projets (pas de projets vides, EX-ARC-02) :
  - `src/Mgr.Core` — noyau sans aucune référence constructeur (R-09) : IR (couche b), contrat d'adaptateur avec capacités déclarées, inventaire, empreintes SHA-256, lecture XML durcie, orchestration d'import.
  - `src/Mgr.Adapters.Logix` — adaptateur source Studio 5000 (L5X) : modèle source (couche a), analyseur ST, catalogue de types en données JSON, construction de l'IR.
  - `src/Mgr.Cli` — exécutable `migrate`.
  - `tests/Mgr.Core.Tests` — xUnit 2.9.
- Sérialisation : `System.Text.Json` (BCL, aucune dépendance tierce dans le produit).
- Aucune dépendance NuGet dans le produit à ce stade ; dépendances de test uniquement (xUnit, Microsoft.NET.Test.Sdk, coverlet).

## Conséquences
- Le cœur se construit et se teste sous Linux (CI `dotnet-linux`).
- Les adaptateurs Windows (WPF, COM, SDK constructeurs) seront des projets séparés, non construits sous Linux.
- Un analyseur ST écrit à la main (pas ANTLR) : choix provisoire, à confronter à ANTLR/MatIEC par essai comparatif (EX-SCI-03) avant J3.
