# Questions à l'utilisateur — lot unique D-01 à D-09 (prompt maître, section 2)

Date : 2026-12-10. Les travaux continuent sur les **valeurs par défaut** ci-dessous tant qu'aucune réponse n'est donnée. Répondre par « D-xx : valeur » ; « défaut » suffit.

| ID | Question | Valeur par défaut utilisée en attendant | Ce que la réponse débloque |
|---|---|---|---|
| D-01 | Version(s) de Studio 5000 / Logix Designer source ? | v33 à v37 « référencées », aucune qualifiée | Vérifier catalogues de types, instructions et blocs contre le bon manuel |
| D-02 | Références CPU source (ex. 1756-L8x, 5069-L3x) et firmware ? | L8x / v33+ comme premier profil analysable | Profil source et limites de ressources |
| D-03 | Version de Control Expert, licence, UDE / PLC Simulator disponibles ? | génération XEF « non importée » jusqu'à preuve | **J1b** (génération XEF, import et build réels) |
| D-04 | Références CPU cible M580 (BMEP58xxxx / BMEH58xxxx) et firmware ? | BMEP582040 standard | Profil cible, dimensionnement (EX-CAT-03) |
| D-05 | Pouvez-vous fournir des L5X **fictifs ou autorisés**, idéalement **exportés par un vrai Studio 5000** (au moins : un programme ST, un ladder, un FBD, un SFC, une AOI, un UDT) ? | corpus synthétique écrit à la main (non représentatif d'un export réel) | **Prouver que l'outil lit un vrai export** ; lever la réserve principale de `docs/LIMITATIONS.md` |
| D-06 | Un poste Windows ou une CI Windows est-il disponible ? | cœur Linux seulement | Adaptateurs Windows, J1b, J12 |
| D-07 | Seuils d'acceptation quantitatifs (`docs/SEUILS.md`) : faux positifs sur réécritures équivalentes, score de mutation minimal par langage, taux maximal d'indéterminés ? | aucun chiffre (non inventés, EX-VAL-06) | Critères de qualification applicables |
| D-08 | Autorisation de commit / push et dépôt cible ? | **déjà donnée** : `Mcodea/mgr` (public), branche `claude/mgr-github-u5ejck` | — |
| D-09 | Agents autorisés (Claude, ChatGPT/Codex…), noms exacts des modèles par palier ? | un seul agent, palier non déterminé, pas de relecture indépendante | **Relecture indépendante (R-12)** : sans second agent ou modèle, rien ne peut être qualifié |

## Autres décisions en attente
1. **ADR-0001** (pile .NET 10, 3 projets) : approuver, modifier ou refuser.
2. **« 1 TON » du critère J1a** : en ST Logix le temporisateur s'écrit `TONR` ; le corpus J1a utilise `TONR`, et `TON` est exercé en ladder (corpus RLL). Acceptez-vous cette lecture du critère ?
3. **Prompt maître** : corriger le commentaire de fin (`v2.0` → `v2.1`) et créer `docs/CHANGELOG_EXIGENCES.md` ? (Toute modification du prompt passe par vous.)
4. **Hôtes réseau** : ouverts à votre demande (session 21) ; `www.plcopen.org` répond, mais `literature.rockwellautomation.com`, `www.rockwellautomation.com` et `studylib.net` renvoient 403 aux clients automatisés (non contourné). RM003Z a été lu via `www.nhp.com.au`.

## D-13 — Manuels de programmation FBD et SFC (nouveau, 2026-12-15)
L'exécution FBD (ordre d'évaluation des blocs) et SFC (actions, qualifiants, transitions) ne peut pas être modélisée sans les manuels de programmation Rockwell correspondants (1756-PM009 pour FBD, 1756-PM006 pour SFC — références à confirmer). Pouvez-vous les fournir (PDF de travail, jamais versés au dépôt) ou autoriser leur téléchargement via un hôte déjà ouvert ? Sans eux, FBD et SFC restent analysés mais non exécutés (aucun ordre supposé). Les autres chantiers continuent.

## D-10 — `#region` / `#endregion` dans le ST (RÉSOLU par source vérifiable, à confirmer)

La documentation Rockwell « About outlining in Structured Text routines » (Studio 5000 Logix Designer 37.00, https://www.rockwellautomation.com/en-no/docs/studio-5000-logix-designer/37-00/contents-ditamap/studio-5000-logix-designer/structured-text-editor/enter-structured-text-logic/about-outlining-in-structured-text-routines.html) décrit `#region` / `#endregion` comme marqueurs de segments repliables de l'éditeur (le repli automatique couvre aussi `if`, `while`, `repeat`, `for`, `case`), et les liste parmi les extraits de code prédéfinis. Ce sont donc des aides d'édition sans effet d'exécution.
**Appliqué :** reconnus uniquement en début de ligne, suivis d'une fin de mot, insensibles à la casse, traités comme un commentaire (tests `RegionDirectiveTests`, mutation détectée). `#` ailleurs, `#regions`, `#pragma` restent des erreurs lexicales.
**Réserve :** page lue via un moteur de recherche, non téléchargée (CDN du constructeur bloqué) ; relecture indépendante en attente. Contredire cette décision ne demande que de retirer la reconnaissance dans `StLexer`.

## D-11 — Redistribution d'extraits de manuels dans le dépôt public (RÉSOLU le 2026-12-11)
Décision de l'utilisateur : **structure seule**. `logix-semantique.json` ne contient plus aucune phrase des manuels ; descriptions reformulées en codes/paramètres techniques ou remplacées par une référence de page. Historique Git : un blob antérieur (commit b995430, branche de travail uniquement) contenait les extraits ; plan de nettoyage dans `docs/NETTOYAGE_HISTORIQUE.md`, **non exécuté** (aucune réécriture ni force-push sans autorisation).

## D-12 — Composants de code IEC 61131-10 (XSD PLCopen) — aucune licence confirmée (2026-12-11)
Aucun schéma officiel n'est téléchargé ni embarqué. Architecture prévue : chargement local de schémas fournis par un utilisateur titulaire des droits (`docs/LICENCES_IEC_61131_10.md`). Les travaux ne sont pas bloqués.
