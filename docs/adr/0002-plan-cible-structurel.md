# ADR-0002 — Plan cible structurel à partir de l’IR

Statut proposé, 2026-12-11. Périmètre du premier lot de J1b, EX-IR-01, EX-CNV-02, EX-GEN-01 et R-08/R-09.

L’IR décrit le programme source. Déterminer le type cible d’une variable, choisir une tâche cible ou traduire un appel exige des règles propres aux profils concernés. Nous disposons de données documentaires côté source. Les références Schneider, exports XEF de référence et journaux de compilation du projet cible restent à obtenir.

La commande `migrate plan-cible` construit un brouillon versionné à partir du même import que `migrate import`. Le projet cible envisagé est un M580 standard. Le noyau reçoit le nom de profil et un moyen de rechercher les références source. Il conserve les déclarations, l’empreinte de l’original, l’inventaire et les diagnostics. Il recense chaque occurrence d’appel dans les corps ST analysables des programmes et des AOI. Une routine partielle peut donc avoir un relevé incomplet. Les routines graphiques sont signalées hors de ce relevé, y compris si elles contiennent du ST.

La première table de correspondance dans le plan est `stCalls`. Chaque ligne associe un nom, une catégorie et une position source au statut `NON_MIGRABLE_AUTOMATIQUEMENT`. Pour une instruction du catalogue, les références proviennent des entrées au nom exact, avec l’édition, la page disponible et la version du référentiel embarqué. Une référence ne vaut pas preuve de comportement équivalent. La cible de chaque conversion reste à déterminer ; aucun choix de type, d’adressage, de cycle ou d’instruction équivalente n’est implicite.

La réussite de la commande signifie que le rapport a été écrit. Le plan reste `BLOQUE`, y compris quand il contient zéro appel. Pour instruire une première correspondance, il faudra préciser les profils, les conditions d’application, les références des deux côtés et les tests indépendants. La génération XEF et sa qualification restent soumises à l’import et à la compilation dans Control Expert.
