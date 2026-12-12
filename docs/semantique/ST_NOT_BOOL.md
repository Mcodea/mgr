# Inversion d’un BOOL en ST

Correspondance candidate pour le premier essai M580 standard. Statut **documentée, non vérifiée dans les outils constructeurs**. Ce cas ne déclenche aucune règle de génération ni verdict de qualification.

## Domaine

| Élément | Conditions à vérifier |
|---|---|
| Source | Studio 5000 Logix Designer 37.00, profil ControlLogix 5580 à confirmer sur le firmware de l’essai |
| Cible | EcoStruxure Control Expert 16.4, profil M580 BMEP582040 standard et firmware à confirmer |
| Affectation | L’écriture remplace la valeur du BOOL de sortie par le complément du BOOL d’entrée courant. Les deux variables sont distinctes, scalaires, ordinaires et sans alias. |
| Cycle observé | Une exécution de la routine à chaque cycle, avec la même valeur d’entrée fournie sur les deux côtés avant l’exécution. Lecture de la sortie après la routine. |
| Cas hors domaine | Valeur d’entrée lue directement sur une E/S asynchrone, affectation non rétentive Logix, registres de bits, types entiers, ordonnancement entre tâches, redondance et fonctions de sécurité. |

Sous ces conditions, les références décrivent la même transformation pour les deux valeurs possibles : faux donne vrai, et vrai donne faux. Les effets du démarrage, du redémarrage, d’un changement asynchrone d’entrée et d’une exécution sur des cycles différents restent à établir séparément.

## Références lues

- Rockwell Automation, Studio 5000 Logix Designer 37.00. La table des opérateurs donne NOT comme complément sur BOOL et la section sur l’affectation confirme le type BOOL de l’expression affectée à une destination BOOL. [Use logical operators](https://www.rockwellautomation.com/en-us/docs/studio-5000-logix-designer/37-00/contents-ditamap/instruction-set/structured-text-attributes/use-logical-operators.html) · [Assignments](https://www.rockwellautomation.com/en-us/docs/studio-5000-logix-designer/37-00/contents-ditamap/instruction-set/structured-text-attributes/st-components--assignments.html)
- Schneider Electric, *Program Languages and Structure*, édition 35006144.27, juillet 2026. La p. 12 identifie Control Expert 16.4. La p. 321 inclut BOOL dans le complément NOT et la p. 324 décrit l’affectation d’une expression au même type. Empreinte SHA-256 du PDF consulté : 1c27acbfc9876e44e3f2d2e36bebaa11134128a8d89ea9b5e6099ef4c8a13a8d. [Manuel éditeur](https://www.se.com/us/en/download/document/35006144K01000/)

## Vérification à effectuer

Le [cas fictif du dépôt](../../corpus/synthetique/j3-traces/Inversion_Fictive.L5X) déclare une révision synthétique 33.00. Il exerce l’interpréteur sur les deux valeurs BOOL et vérifie que le comparateur détecte la modification volontaire. Il ne valide ni une version réelle de Studio 5000 ni le format XEF.

Pour l’essai, utiliser deux projets fictifs sous les versions des références et consigner les références CPU et firmware. Appliquer le scénario faux → vrai → faux, relever les sorties des logiciels constructeurs et comparer les fichiers de traces. Joindre les journaux d’import et de compilation et conserver les résultats défavorables. [Procédure d’essai](../../tools/qualif-locale/README.md)
