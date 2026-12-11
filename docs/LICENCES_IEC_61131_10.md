# Licences applicables aux schémas PLCopen XML 2.01 et IEC 61131-10 (D-12) — étude du 2026-12-11

**Aucune acquisition de licence IEC 61131-10 n'est confirmée. Aucun schéma officiel n'a été téléchargé, copié ou embarqué.** Ce document distingue ce qui est établi par des sources lues, ce qui ne l'est pas, et l'architecture retenue.

## Deux documents distincts (à ne jamais confondre)
| | PLCopen XML (TC6) version 2.01 | IEC 61131-10:2019 |
|---|---|---|
| Nature | Spécification PLCopen « XML formats for IEC 61131-3 », dernière version 2.01 selon PLCopen | Norme internationale, édition 1.0, publiée le 2019-04-24, ISBN 9782832267608, TC 65/SC 65B (fiche de la boutique IEC) |
| Lien | PLCopen indique que la spécification XML est devenue en 2019 partie intégrante de la série IEC 61131 sous la forme d'IEC 61131-10 | Titre : « Programmable controllers — Part 10: PLC open XML exchange format » |
| Schémas proposés sur la page de téléchargement PLCopen | « PLCopen XML version 2.01 xsd file » (zip, 7,26 Ko) ; documents « technical document 2.01 » et « xsd.pdf » | « Code Components of IEC 61131-10 » (zip, 16,87 Ko, mis en ligne le 2025-03-03) |
| Équivalence des contenus | **Non établie** : on ne sait pas, sans lire les deux, si les schémas sont identiques, ni si les espaces de noms coïncident. Aucune équivalence n'est supposée. | |

## Conditions de licence : ce qui est établi
- Page PLCopen « Code Components of IEC 61131-10 » : les composants sont fournis « comme fichier lisible par machine » ; **l'achat de la norme IEC confère une licence de droit d'auteur à l'acheteur pour vendre des logiciels contenant ces Code Components à des utilisateurs finaux, directement ou via des distributeurs, sous les conditions de licence logicielle de l'IEC** (renvoi à la licence « CCv1 » de l'IEC).
- La page de téléchargement PLCopen ne présente pas de condition d'usage sur la ligne du zip « PLCopen XML version 2.01 xsd file » ; **les conditions figurant dans le fichier lui-même n'ont pas été lues** (non téléchargé).
- Le texte de la licence IEC « CCv1 » (`iec.ch/CCv1`) **n'a pas pu être lu** : l'hôte renvoie 403 aux clients automatisés (non contourné). Les droits exacts de consultation, d'usage interne, d'intégration et de redistribution sous CCv1 ne sont donc **pas établis par lecture** ; seul le principe ci-dessus (licence liée à l'achat, pour la vente de logiciels contenant les composants) est cité par PLCopen.

## Grille de droits (hypothèses de travail prudentes, à valider juridiquement)
| Usage | Situation retenue | Statut |
|---|---|---|
| Consultation (lire un schéma) | autorisée pour les fichiers publiquement offerts ; **pas exercée** ici | non vérifié juridiquement |
| Usage interne (valider ses propres exports avec le XSD) | exige, par prudence, que l'utilisateur détienne les droits (achat de la norme pour les Code Components) | attestation de l'utilisateur |
| Intégration (embarquer le XSD dans un logiciel) | **non faite** ; exige licence CCv1 applicable | interdite par défaut |
| Redistribution commerciale (livrer le XSD avec MGR) | **non faite** ; relève de CCv1 | interdite par défaut |
| Dépôt public | **jamais** (le dépôt est public) ; `check_repo.py` n'interdit pas encore `*.xsd` hors tests : à ajouter | interdit |

## Architecture retenue (implémentée : `Mgr.Core.Schemas.ExternalSchemaStore`)
- Les schémas officiels ne sont **pas** dans le dépôt ni dans le binaire : l'utilisateur ayant les droits les place dans un répertoire local configurable (MGR reste hors ligne).
- Un fichier `schemas.manifest.json` déclare, par empreinte SHA-256, **quel document** est le fichier (`PLCopen XML 2.01` ou `IEC 61131-10:2019`) et si l'utilisateur **détient les droits** ; le logiciel enregistre cette déclaration sans la vérifier.
- Trois états : `Absent` (fonction désactivée, jamais simulée), `PresentNonAttested` (pas de validation), `AttestedForValidation` (validation XSD possible).
- Un fichier non attesté n'est rattaché à **aucun** document ; PLCopen 2.01 et IEC 61131-10 ne partagent jamais d'état.
- La validation XSD renvoie toujours sa portée : **elle n'établit pas la conformité normative**. Aucune conformité n'est déclarée tant que la norme n'a pas été lue et que des tests indépendants ne l'ont pas démontrée.
- Sérialisation PLCopen/IEC (J2) : à bâtir sur ce mécanisme ; sans schémas, le logiciel produit un diagnostic « schémas absents » et n'émet pas de fichier présenté comme conforme.

## Prochaines actions
1. Ajouter à `check_repo.py` l'interdiction des `*.xsd` officiels (hors fixtures fictives des tests).
2. Quand l'utilisateur fournira les schémas (ou la preuve des droits) : lire leurs conditions, ajouter le manifeste, écrire les tests d'aller-retour sur des exemples fictifs.
3. Question à l'utilisateur, non bloquante : autorise-t-il le téléchargement du seul zip « PLCopen XML version 2.01 xsd file » pour lire ses conditions (sans l'intégrer) ?
