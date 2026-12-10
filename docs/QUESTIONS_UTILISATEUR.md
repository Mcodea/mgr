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

## D-10 — `#region` / `#endregion` dans le ST (RÉSOLU par source vérifiable, à confirmer)

La documentation Rockwell « About outlining in Structured Text routines » (Studio 5000 Logix Designer 37.00, https://www.rockwellautomation.com/en-no/docs/studio-5000-logix-designer/37-00/contents-ditamap/studio-5000-logix-designer/structured-text-editor/enter-structured-text-logic/about-outlining-in-structured-text-routines.html) décrit `#region` / `#endregion` comme marqueurs de segments repliables de l'éditeur (le repli automatique couvre aussi `if`, `while`, `repeat`, `for`, `case`), et les liste parmi les extraits de code prédéfinis. Ce sont donc des aides d'édition sans effet d'exécution.
**Appliqué :** reconnus uniquement en début de ligne, suivis d'une fin de mot, insensibles à la casse, traités comme un commentaire (tests `RegionDirectiveTests`, mutation détectée). `#` ailleurs, `#regions`, `#pragma` restent des erreurs lexicales.
**Réserve :** page lue via un moteur de recherche, non téléchargée (CDN du constructeur bloqué) ; relecture indépendante en attente. Contredire cette décision ne demande que de retirer la reconnaissance dans `StLexer`.

## D-11 — Redistribution d'extraits de manuels dans le dépôt public (décision de licence)
`logix-semantique.json` contient de courts extraits factuels de manuels Rockwell (descriptions d'opérandes, conditions/actions d'exécution), sans les PDF. Le dépôt est public. **Valeur par défaut retenue** : conservés (usage de recherche et d'interopérabilité, extraits courts, provenance et pages citées). **Question** : confirmez-vous, ou faut-il réduire le fichier aux seuls faits structurés (noms, types, effets codés, pages) et retirer les phrases du manuel ? La réduction est un simple paramètre de `tools/construit_referentiel_semantique.py`.

## D-12 — Composants de code IEC 61131-10 (XSD PLCopen)
Publiés par PLCopen avec une licence rattachée à l'achat de la norme. Non téléchargés par défaut. Voir `docs/ETAT_J2_PARALLELES.md`. Réponse attendue : achat/licence confirmés (oui/non).
