# Format L5X — hypothèses de travail (J1a)

**Statut : hypothèses non validées.** La structure ci-dessous a été écrite de mémoire pour construire un échantillon synthétique. Elle doit être confrontée à de **vrais exports fictifs** produits par Logix Designer (D-05) et à la publication Rockwell 1756-RM014 avant toute confiance.

## Structure supposée
```
RSLogixProject (SchemaRevision, SoftwareRevision, ...)
└─ Controller (Name, ProcessorType, MajorRev, MinorRev)
   ├─ DataTypes / DataType / Members / Member
   ├─ Modules / Module
   ├─ AddOnInstructionDefinitions / AddOnInstructionDefinition / Parameters, Routines
   ├─ Tags / Tag
   ├─ Programs / Program (Name, MainRoutineName, Class) / Tags, Routines / Routine (Type = RLL | ST | FBD | SFC)
   └─ Tasks / Task (Type, Priority) / ScheduledPrograms / ScheduledProgram
```

## Ce que J1a fait
- Lit le fichier avec DTD interdit, résolveur désactivé, taille limitée.
- Calcule SHA-256 des octets d'origine.
- Inventorie : types, AOI, programmes, routines et leur langage, tâches, nombre de tags et de modules.
- Signale comme **inconnu** tout élément enfant de `Controller` hors liste, et les modules (non analysés).
- Signale comme **sécurité** tout élément portant `Class="Safety"` ou un nom contenant « Safety » ; ces objets ne sont jamais migrés (R-07).

## Ce que J1a ne fait pas
Pas d'analyse du contenu des routines, des types de données, des E/S, des références croisées ni de la sémantique. Pas de L5K, pas d'ACD, pas d'export partiel (composant isolé), pas de fermeture des dépendances.

## Échantillon
`corpus/synthetique/demo_st.L5X` : écrit à la main, **pas** un export Studio 5000.
