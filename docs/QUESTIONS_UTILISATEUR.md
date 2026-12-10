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
4. **Hôtes réseau** : `literature.rockwellautomation.com` et `www.plcopen.org` sont refusés par le réseau de la session de développement ; leur ouverture permettrait de citer les documents exacts (EX-NOR-05).

## D-10 — `#region` / `#endregion` dans le ST (décision à prendre, valeur par défaut appliquée)

Des exports réels contiennent des lignes `#region …` / `#endregion` dans le code ST. Sans documentation constructeur vérifiée (hôtes bloqués), je ne peux pas prouver qu'elles sont de purs marqueurs de pliage sans effet à l'exécution.
**Valeur par défaut appliquée :** ne pas les ignorer ; l'instruction reste « inconnue » et la routine PARTIELLE (53 cas dans le second lot).
**Décision demandée :** confirmer, avec une référence vérifiable, qu'elles sont non exécutables ; je les lirai alors comme marqueurs dans l'IR (avec test).

