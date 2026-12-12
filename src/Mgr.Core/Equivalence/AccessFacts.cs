using Mgr.Core.Ir;

namespace Mgr.Core.Equivalence;

public static class AccessKind
{
    public const string Read = "LECTURE";
    public const string Write = "ECRITURE";
}

/// <summary>
/// Accès démontré à une variable. <c>Variable</c> = « portée/nom » de la variable racine ; <c>Path</c> = chemin accédé
/// (ex. « P101.Marche », « Tab[*] » : les valeurs d'index ne sont pas évaluées). <c>Basis</c> = règle qui justifie le classement.
/// </summary>
public sealed record AccessFact(string Variable, string Path, string Access, SrcRef Src, string Basis);

/// <summary>Emploi d'une instruction ou d'un élément dont les rôles d'opérandes (lecture/écriture) ne sont PAS spécifiés : jamais deviné.</summary>
public sealed record UnspecifiedUse(string Element, int Occurrences);

public sealed record AccessAnalysis(IReadOnlyList<AccessFact> Facts, IReadOnlyList<UnspecifiedUse> Unspecified, int UnresolvedReferences);
