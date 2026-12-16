namespace Mgr.Core.Ir;

/// <summary>Architecture d'une application, indépendante de tout constructeur (EX-HA-01).</summary>
public enum Architecture { Standard, Redondante, Indeterminee }

/// <summary>Rôle d'un automate dans une paire redondante.</summary>
public enum RedundancyRole { Primaire, Secondaire }

/// <summary>Élément transféré/synchronisé entre rôles. <c>Connu</c> = false tant que la source ne l'établit pas : jamais déduit.</summary>
public sealed record SyncedItem(string Name, string Kind, bool Connu, string? Origine);

/// <summary>
/// Profil de redondance neutre (EX-HA-01) : rôles, éléments synchronisés, comportement au basculement, à la resynchronisation et en
/// mode dégradé. Les champs non établis valent null (INCONNU) — aucune valeur par défaut n'est supposée.
/// </summary>
public sealed record RedundancyProfile(
    IReadOnlyList<RedundancyRole> Roles,
    IReadOnlyList<SyncedItem> SyncedItems,
    bool? KeepTestEditsOnSwitchOver,
    string? SwitchoverBehaviour,
    string? ResyncBehaviour,
    string? DegradedModeBehaviour);

public enum PathVerdict { Autorise, BloqueSansDerogation, AutoriseParDerogation, Indetermine }

public sealed record PathDecision(PathVerdict Verdict, string Reason);

/// <summary>Chemins de migration admis en V1 (EX-HA-02) : std→std, redondant→redondant, std→redondant ; redondant→std bloqué sauf dérogation écrite.</summary>
public static class RedundancyMigrationPaths
{
    public static Architecture SourceArchitecture(IrRedundancy? r) =>
        r?.Enabled switch { true => Architecture.Redondante, false => Architecture.Standard, _ => Architecture.Indeterminee };

    public static PathDecision Evaluate(Architecture source, Architecture target, bool derogationEcrite)
    {
        if (target == Architecture.Indeterminee)
            return new(PathVerdict.Indetermine, "Architecture cible non déclarée.");
        return (source, target) switch
        {
            (Architecture.Indeterminee, _) => new(PathVerdict.Indetermine, "Architecture source non établie (déclaration absente ou illisible) : jamais supposée non redondante."),
            (Architecture.Standard, Architecture.Standard) => new(PathVerdict.Autorise, "standard → standard"),
            (Architecture.Redondante, Architecture.Redondante) => new(PathVerdict.Autorise, "redondant → redondant"),
            (Architecture.Standard, Architecture.Redondante) => new(PathVerdict.Autorise, "standard → redondant"),
            _ => derogationEcrite
                ? new(PathVerdict.AutoriseParDerogation, "redondant → standard sous dérogation écrite")
                : new(PathVerdict.BloqueSansDerogation, "redondant → standard bloqué : dérogation écrite requise (EX-HA-02)")
        };
    }
}
