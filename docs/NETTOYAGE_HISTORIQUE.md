# Audit de l'historique Git — extraits de manuels constructeurs (2026-12-11)

## Constat (dépôt `Mcodea/mgr`, 28 commits sur la branche de travail)
- **Aucun PDF** de manuel n'a jamais été commité (`git rev-list --all --objects` : aucun `.pdf`).
- **Un seul blob** contenait des extraits textuels de manuels (descriptions d'opérandes, phrases des tables d'exécution) : `src/Mgr.Adapters.Logix/Catalog/logix-semantique.json`, introduit par le commit `b995430` (branche `claude/mgr-github-u5ejck` uniquement ; `main` et `agent/claude/J1a-l5x-inventory` ne le contiennent pas). Recherche : `git log --all -S'Unexpected operation'` → ce seul commit.
- Les autres fichiers sourcés des manuels (`logix-types.json`, section `documentees_rm014` : mnémoniques, formes, nombres d'opérandes, pages) ne contiennent que des faits courts (noms, arités) ; les citations de phrases dans les docs ont été reformulées le 2026-12-11.
- Le HEAD de la branche ne contient plus d'extraits (version « structure seule », test `Aucune_phrase_de_manuel_dans_le_referentiel_publie_D11`).

## Pourquoi le HEAD propre ne suffit pas
Le commit `b995430` et son blob restent accessibles par SHA tant que la branche distante les référence, et GitHub peut conserver des objets non référencés après suppression.

## Plan de nettoyage (NON EXÉCUTÉ — autorisation requise)
1. **Option A, sans réécriture du distant (recommandée)** : créer une nouvelle branche `claude/mgr-propre-<date>` depuis `main`, y rejouer le contenu courant en commits propres (le contenu du dépôt à l'état courant est déjà conforme), puis, **après autorisation**, supprimer l'ancienne branche distante `claude/mgr-github-u5ejck`.
2. **Option B, réécriture** : `git filter-repo --path src/Mgr.Adapters.Logix/Catalog/logix-semantique.json --invert-paths` limité à ce blob (ou remplacement du contenu par la version structure seule dans les commits concernés), puis `git push --force-with-lease` — **interdit sans autorisation explicite**.
3. Dans tous les cas : demander à GitHub (support) la purge des objets non référencés et des caches de vues ; vérifier l'absence de forks/PR référençant `b995430` (aucune PR ouverte à ce jour).
4. Contrôle final : `git log --all -S'Unexpected operation'` ne retourne rien ; taille et contenu des blobs vérifiés ; CI verte.

## Prévention
- `tools/check_repo.py` : ajouter un contrôle bloquant (amorces de phrases de manuels, champs `description`/`texte` dans les référentiels) — voir test existant côté C#.
- Les extractions brutes restent hors dépôt (répertoire de travail de session) ; seul `construit_referentiel_semantique.py` écrit dans le dépôt, en mode structure seule.
