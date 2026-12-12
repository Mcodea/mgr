# Comparer les relevés d’un essai local

Réserver cette procédure aux projets fictifs et aux logiciels de simulation ou bancs isolés autorisés. MGR compare des fichiers locaux. La collecte et la configuration de l’essai restent manuelles.

1. Noter les versions exactes des deux logiciels et les profils utilisés. Conserver les journaux d’import et de compilation avec les programmes qui ont servi aux essais.
2. Préparer les deux projets dans des conditions initiales correspondantes, avec une période connue. Réinitialiser avant chaque scénario. Appliquer les mêmes entrées et relever les mêmes observables à la fin de chaque cycle. Donner aux signaux des noms communs explicites et garder la table de correspondance avec les journaux.
3. Enregistrer les deux séries en JSON UTF-8 selon l’exemple ci-dessous. Reporter la version réelle et l’origine de chaque série. Conserver aussi les relevés bruts. Une donnée inaccessible ou un cycle manquant impose de suspendre l’essai.
4. Lancer `migrate comparer-traces source.json cible.json`. Conserver le JSON de sortie avec les traces et les journaux hors du dépôt public. Pour partager un résultat, vérifier que les traces, les noms et les journaux ne contiennent que des données fictives ou autorisées. Le rapport contient les noms de fichier, les empreintes des traces et les valeurs au premier écart.

## Format de trace version 1

Exemple complet dans [corpus/synthetique/j3-traces/source.json](../../corpus/synthetique/j3-traces/source.json). Les cycles commencent à zéro, sans trou ni doublon. La période positive `periodMs` doit correspondre sur les deux côtés. Les noms des variables et du scénario sont comparés avec leur casse. Les signaux gardent les mêmes noms et types sur tous les cycles et dans les deux fichiers. Les seules valeurs admises sont les booléens JSON et les entiers JSON signés sur 32 bits. Il faut au moins une observable et au moins un cycle. Une table d’entrées vide est admise pour un scénario sans entrées.

Le champ `origin.execution` indique l’origine déclarée : `SYNTHETIQUE`, `INTERPRETEUR_INTERNE`, `SIMULATEUR_CONSTRUCTEUR` ou `BANC_AUTORISE`. `origin.toolVersion` indique l’outil et sa version, ou la version du jeu de données fictif.

## Vérifier l’outil avec le corpus fictif

Depuis la racine du dépôt :

```sh
dotnet run --project src/Mgr.Cli -- comparer-traces corpus/synthetique/j3-traces/source.json corpus/synthetique/j3-traces/cible-mutee.json
```

Le corpus est écrit à la main. Le cas ci-dessus doit signaler `DIVERGENCE_DÉMONTRÉE` au cycle 1 sur `Relais`, source `false`, cible `true`, avec le code de retour 4. Une comparaison sans écart renvoie `AUCUN_ÉCART_OBSERVÉ` et le code 0. Si les entrées, la structure, le scénario ou le nombre de cycles diffèrent, le code 3 et le diagnostic `NON_EXÉCUTÉ` indiquent qu’aucun rapport de comparaison n’a été produit. En cas d’écarts simultanés, le rapport retient la première observable dans l’ordre ordinal des noms.

Le verdict porte sur les échantillons des fichiers. Les conditions initiales, la période mesurée et la provenance déclarée ne sont pas vérifiées par la commande. Les essais dans les outils constructeurs de ce projet sont encore `NON_EXÉCUTÉ`.
