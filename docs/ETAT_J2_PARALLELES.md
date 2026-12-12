# État des travaux parallèles (J2 et au-delà) — session 21

Niveaux : **présent** = code + tests dans le dépôt ; **partiel** ; **absent**. Rien n'est qualifié (R-12).

| Chantier | État | Preuve / limite |
|---|---|---|
| Représentation intermédiaire universelle | **partiel** | `Mgr.Core.Ir` (types, expressions, instructions ST, rungs RLL, feuilles FBD, SFC, diagnostics) ; neutre vis-à-vis du constructeur (R-09) ; sérialisation JSON propre. Pas encore de profil IEC 61131-3 (types dérivés, POU, configuration/ressources/tâches complètes). |
| IEC 61131-3 | **partiel** | Éléments ST/LD/FBD/SFC représentés ; la correspondance explicite IR ↔ éléments de la norme (tables d'écarts Logix → IEC) n'est écrite que pour les mnémoniques (renommages v36 alignés IEC, cités par Rockwell). Norme payante, non lue : **aucune affirmation tirée de la norme** (EX-NOR). |
| IEC 61131-10 (PLCopen XML) | **absent** | Les composants de code (XSD) sont publiés par PLCopen avec une licence liée à l'achat de la norme (« The purchase of this IEC standard carries a copyright license… »). **Non téléchargés** : décision D-12 ; étude des droits dans `docs/LICENCES_IEC_61131_10.md` ; chargeur local `Mgr.Core.Schemas.ExternalSchemaStore` implémenté (XSD fournis par l'utilisateur, aucune licence confirmée, PLCopen XML 2.01 ≠ IEC 61131-10, aucune conformité déclarée). L'hôte `www.plcopen.org` répond ; il indique que la version 2.01 de la spécification XML PLCopen est devenue IEC 61131-10 en 2019. |
| Source maps | **partiel** | Chaque nœud IR porte `SrcRef` (conteneur, routine, ligne, colonne, rung, feuille, id d'élément) : source → IR en 1-1. Le plusieurs-à-plusieurs avec transformations et cible (EX-IR-05) n'existe pas. |
| Architecture multilangage | **présent (4 langages en reconnaissance)** | ST, RLL, FBD, SFC importés ; FBD et SFC jamais « ANALYSEE » ; sémantique d'exécution non spécifiée ; interpréteur de référence seulement dans l'autre branche (voir `docs/RECONCILIATION_BRANCHES.md`). |
| Contrat d'équivalence fonctionnelle | **présent (figé, non approuvé)** | `migrate contract`, empreinte et approbation en attente ; tolérances = `docs/SEUILS.md` (propositions, D-07). Les effets prescan/postscan documentés (`docs/REFERENTIEL_SEMANTIQUE.md`) fournissent des **entrées** au contrat, pas encore branchées. |
| Faisabilité génération Control Expert | **étude seule, bloquée D-03/D-06** | Aucune spécification publique complète du format XEF (EX-GEN-01) ; pas de Control Expert ni d'export de référence fournis ; aucune génération n'est implémentée ni importée. Voies possibles à étudier : XEF établi depuis exports réels autorisés ; PLCopen XML/IEC 61131-10 en intermédiaire **si** Control Expert l'importe (à vérifier dans les manuels Schneider, hôtes `download.se.com` autorisés). |
| Réconciliation des branches | **inventaire fait, portage non fait** | `docs/RECONCILIATION_BRANCHES.md`. |

## Décision nécessaire
**D-12 — Composants de code IEC 61131-10** : acceptez-vous d'acheter la norme (ou de confirmer que votre organisation détient la licence) avant que je télécharge et utilise les XSD PLCopen ? Par défaut : non téléchargés ; le travail J2 sur la sérialisation reste en attente, sans bloquer le reste.
