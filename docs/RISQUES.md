# Registre des risques (J0)

| ID | Risque | Gravité | Mitigation | Statut |
|---|---|---|---|---|
| RK-01 | Pas d'accès à Control Expert / SDK : compilation et import réels impossibles | Haute | Jalons J1b+ marqués non franchis ; procédure de qualification locale (`tools/qualif-locale/`) | Ouvert |
| RK-02 | Format XEF sans spécification publique complète | Haute | Dériver la structure d'exports de projets fictifs réels ; valider uniquement par import réel | Ouvert |
| RK-03 | Erreurs de mode commun entre convertisseur et vérificateur | Haute | Agents/modèles distincts (R-12), cas positifs/négatifs indépendants, confrontation aux exécutions constructeur | Ouvert |
| RK-04 | Interpréteur de référence interne divergent du comportement constructeur | Haute | Qualification par Logix Echo / PLC Simulator dès disponibles ; tant que non fait : statut « non qualifié » | Ouvert |
| RK-05 | Sémantique différente : tâches, prescan, TIMER vs TON, STRING, PID | Haute | Fiches d'instruction EX-CNV-01 ; tests différentiels | Ouvert |
| RK-06 | Fuite de données industrielles dans Git | Haute | Dépôt public : vigilance renforcée, relecture avant chaque push, `.gitignore`, analyse de secrets en CI, corpus fictif uniquement | Ouvert |
| RK-07 | Seuils d'acceptation fixés par l'agent lui-même | Moyenne | Seuils proposés dans `SEUILS.md`, applicables seulement après approbation écrite | Ouvert |
| RK-08 | Épuisement du crédit d'un agent en cours de tâche | Moyenne | Commits fréquents, `HANDOFF.md` (section 4ter) | Ouvert |
| RK-09 | Contrat de licence des SDK interdisant l'usage prévu | Moyenne | Étude des licences en J0 avec l'utilisateur ; aucun contournement | Ouvert |
| RK-10 | Preuves vacues (hypothèses incohérentes) | Moyenne | EX-FRM-02, tests négatifs du vérificateur | Ouvert |
