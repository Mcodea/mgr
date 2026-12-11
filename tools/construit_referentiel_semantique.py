#!/usr/bin/env python3
"""Construit le référentiel sémantique versionné des instructions Logix (logix-semantique.json).

Entrées : sorties JSON de extrait_semantique_rm.py pour chaque manuel (hors dépôt).
Usage : construit_referentiel_semantique.py <sortie.json> <id=extraction.json=pdf.sha256=origine>...

Règles :
 - aucune valeur n'est déduite ; les « effets » structurés ne sont produits que si la phrase correspond à un patron strict,
   sinon le texte est conservé tel quel ;
 - les RÔLES lecture/écriture des opérandes ladder ne sont pas inférés : le manuel n'a pas de colonne de rôle pour le ladder.
   Les rôles explicites (entrée/sortie) ne sont attribués que lorsque la structure du manuel les porte (tables « Input… » / « Output… »).
"""
import json, re, sys

EFFETS = [
    (re.compile(r"^The (\.\w+|data bit|[\w ]+?) (?:bit |value |member )?is (?:cleared to false|set to false)\.?$", re.I), "mise_a_faux"),
    (re.compile(r"^The (\.\w+|data bit|[\w ]+?) (?:bit |value |member )?is (?:set to true)\.?$", re.I), "mise_a_vrai"),
    (re.compile(r"^The (\.\w+|data bit|[\w ]+?) (?:bit |value |member )?is cleared to (?:zero|0)\.?$", re.I), "mise_a_zero"),
]
RCO = re.compile(r"^Set Rung-condition-out to Rung-condition-in\.?$", re.I)


def effet(ligne):
    l = ligne.strip()
    if RCO.match(l):
        return {"effet": "sortie_rung_egale_entree_rung"}
    for rx, op in EFFETS:
        m = rx.match(l)
        if m:
            return {"effet": op, "cible": m.group(1).strip()}
    return None


def norm(t):
    return re.sub(r"\s+", " ", re.sub(r"[\.;:]+\s*$", "", t.strip())).lower()


GROUP_ROLE = {"Input Members": "entree", "Input Member": "entree", "Input Parameter": "entree", "Input Parameters": "entree",
              "Input Operands (Left Pins)": "entree", "Output Members": "sortie", "Output Member": "sortie", "Output Parameter": "sortie",
              "Output Parameters": "sortie", "Output Operand (Right Pin)": "sortie", "InOut Members": "entree_sortie",
              "InOut Member": "entree_sortie", "InOut Parameter": "entree_sortie", "InOut Parameters": "entree_sortie"}


# ---------------------------------------------------------------------------------------------------------------------------
# Reformulation : le dépôt public ne reçoit AUCUNE phrase du manuel (droits de redistribution non établis, décision D-11).
# Chaque action est ramenée à un code d'un vocabulaire fermé + paramètres techniques (membres, valeurs, formules courtes).
# Ce qui ne correspond à aucun patron est renvoyé à la page du manuel (« reference ») avec le drapeau a_reformuler : l'information
# n'est alors PAS recopiée, et le moteur sémantique doit la traiter comme non spécifiée.
# ---------------------------------------------------------------------------------------------------------------------------
SYMB = r"[\w.\[\]]+"
FORMULE = re.compile(r"^" + SYMB + r" (?:=|:=) (?:" + SYMB + r"|\w+\([\w., ]*\))(?: ?[-+*/<>=] ?(?:" + SYMB + r"|\([\w.+\-*/ ]*\)))*$")  # formule symbolique seulement (pas de prose)
RENVOI = re.compile(r"^See (.+?)(?: in the (.+?))?\.?$", re.I)
PATRONS = [
    (re.compile(r"^(?:N/A\.?|No action taken\.?)$", re.I), lambda m: {"code": "aucune_action"}),
    (re.compile(r"^The instruction executes\.?$", re.I), lambda m: {"code": "instruction_executee"}),
    (re.compile(r"^EnableIn and EnableOut bits are cleared to false\.?$", re.I),
     lambda m: {"code": "effets", "effets": [{"effet": "mise_a_faux", "cible": "EnableIn"}, {"effet": "mise_a_faux", "cible": "EnableOut"}]}),
    (re.compile(r"^EnableIn and EnableOut bits are set to true\.?$", re.I),
     lambda m: {"code": "effets", "effets": [{"effet": "mise_a_vrai", "cible": "EnableIn"}, {"effet": "mise_a_vrai", "cible": "EnableOut"}]}),
    (re.compile(r"^Set EnableOut to EnableIn\.?$", re.I), lambda m: {"code": "copie", "cible": "EnableOut", "source": "EnableIn"}),
    (re.compile(r"^(?:Set|Clear) ([\w.\-]+) to (true|false)\.?$", re.I),
     lambda m: {"code": "effets", "effets": [{"effet": "mise_a_vrai" if m.group(2).lower() == "true" else "mise_a_faux", "cible": m.group(1)}]}),
    (re.compile(r"^The (\.\w+) (?:bit |value )?is cleared\.?$", re.I), lambda m: {"code": "effets", "effets": [{"effet": "remise_a_zero_ou_faux", "cible": m.group(1)}]}),
    (re.compile(r"^(?:The )?(\.?[\w.\-]+)(?: bits?)? (?:is|are) (?:cleared to false|set to false)\.?$", re.I), lambda m: {"code": "effets", "effets": [{"effet": "mise_a_faux", "cible": m.group(1)}]}),
    (re.compile(r"^(?:The )?(\.?[\w.\-]+)(?: bits?)? (?:is|are) set to true\.?$", re.I), lambda m: {"code": "effets", "effets": [{"effet": "mise_a_vrai", "cible": m.group(1)}]}),
    (re.compile(r"^(Tag\.EnableOut|[\w.]+) is cleared to false\.?$", re.I), lambda m: {"code": "effets", "effets": [{"effet": "mise_a_faux", "cible": m.group(1)}]}),
    (re.compile(r"^Parameters are passed and the subroutine is executed\.?$", re.I), lambda m: {"code": "appel_sous_programme_avec_parametres"}),
    (re.compile(r"^(else|If overflow occurs|If output is true|If output is false|Numeric compare:|String compare:)$", re.I),
     lambda m: {"code": "fragment_conditionnel", "fragment": m.group(1).lower()}),
]


def reformule(texte):
    """Retourne (dict de description structurée, effet/cible historique éventuel). Aucun texte du manuel n'est conservé."""
    t = " ".join(texte.split())
    e = effet(t)
    if e:
        return {"code": "effets", "effets": [e]} if e["effet"] != "sortie_rung_egale_entree_rung" else {"code": "sortie_rung_egale_entree_rung"}
    for rx, fn in PATRONS:
        m = rx.match(t)
        if m:
            return fn(m)
    m = RENVOI.match(t)
    if m:
        return {"code": "renvoi", "vers": m.group(1)[:60], "table": (m.group(2) or "")[:40] or None}
    if FORMULE.match(t):
        return {"code": "formule", "formule": t}
    return {"code": "non_reformule", "a_reformuler": True}


ROLE_NOM_SORTIE = re.compile(r"^(Dest(ination)?|Result)\b", re.I)
ROLE_DESC_SORTIE = re.compile(r"\b(store|stores)\b.*\b(result|value)\b|^tag to store|^result of", re.I)
ROLE_DESC_ENTREE = re.compile(r"^(value (to|of which|for|that)|input\b|source\b)", re.I)


def role_ladder(nom, description):
    """Rôle d'un opérande ladder, par reformulation prudente (nom ou description). Retourne (role, base) ; (None, None) si indéterminé."""
    if ROLE_NOM_SORTIE.match(nom):
        return "sortie", "nom_operande"
    d = (description or "").strip()
    if ROLE_DESC_SORTIE.search(d):
        return "sortie", "description_reformulee"
    if re.match(r"^Source", nom, re.I) or ROLE_DESC_ENTREE.match(d):
        return "entree", "description_reformulee" if not re.match(r"^Source", nom, re.I) else "nom_operande"
    return None, None


def convert(entry):
    ops, mem, exe = {}, [], {}
    for tb in entry["tables"]:
        col0, lang, rub = tb["colonnes"][0], tb.get("langage") or "indetermine", tb.get("rubrique")
        cols = tb["colonnes"]
        if col0 in ("Condition/State", "Condition / State", "Condition") and cols[1] == "Action Taken":
            rows = exe.setdefault(lang, [])
            for r in tb["lignes"]:
                if not r[0] and rows:
                    continue
                acts = []
                for a in r[1].split("\n"):
                    if not a.strip():
                        continue
                    if acts and (a.strip()[0].islower() or acts[-1].rstrip().endswith((",", " to", " of", " the", " and", " is", " are", " not", " or"))):
                        acts[-1] += " " + a.strip()  # ligne de continuation d'une même phrase
                    else:
                        acts.append(a)
                rows.append({"condition": (" ".join(r[0].split()).rstrip(".") if len(" ".join(r[0].split())) <= 60 else "(libellé long non recopié)"), "actions": [reformule(a) for a in acts]})
        elif col0 in ("Operand", "Mnemonic", "Attribute") or col0 in GROUP_ROLE:
            for r in tb["lignes"]:
                if not r[0]:
                    continue
                typ = [t for t in (r[1].split("\n") if len(r) > 1 else []) if t.strip()]
                if "Format" in cols:
                    d = {"nom": r[0], "types": typ, "format": r[cols.index("Format")] or None}
                else:
                    d = {"nom": r[0], "types": typ}
                desc_locale = r[-1] or None  # utilisée seulement pour déduire le rôle, jamais conservée
                if col0 in GROUP_ROLE:
                    d["role"] = GROUP_ROLE[col0]
                    d["role_base"] = "table_manuel"
                    d["groupe"] = col0
                    d["langage"] = lang
                    mem.append(d)
                elif col0 == "Operand":
                    d["role"], d["role_base"] = role_ladder(r[0], desc_locale)  # None = indéterminé : jamais comblé par défaut
                    ops.setdefault(lang, []).append(d)
                else:
                    d["langage"] = lang
                    d["groupe"] = col0
                    mem.append(d)
    return ops, mem, exe


def variantes(entry):
    return [len(tb["lignes"]) for tb in entry["tables"] if tb.get("rubrique") == "Operands" and tb.get("langage") == "Ladder Diagram" and tb["colonnes"][0] == "Operand"]


def resume_exec(exe):
    """Prescan/postscan/scan normal documentés, par langage ; None si le manuel n'a pas de ligne correspondante."""
    out = {}
    for lang, rows in exe.items():
        d = {}
        for r in rows:
            c = r["condition"].lower()
            key = "prescan" if c.startswith("prescan") else "postscan" if c.startswith("postscan") else None
            if key:
                codes = [a["code"] for a in r["actions"]]
                d[key] = "aucune_action_documentee_N/A" if codes == ["aucune_action"] else "actions_documentees"
        out[lang] = d
    return out


def build(dst, specs):
    sources, instr = [], {}
    for sp in specs:
        sid, path, sha, origine = sp.split("=", 3)
        j = json.load(open(path))
        sources.append({"id": sid, "edition": j["edition"], "sha256_pdf": j["source_sha256"], "origine": origine})
        for e in j["instructions"]:
            ops, mem, exe = convert(e)
            for rows in exe.values():
                for r in rows:
                    for a in r["actions"]:
                        if a["code"] == "non_reformule":
                            a["reference"] = f"{sid} p. {e['page_imprimee']}, condition « {r['condition']} »"
            rec = {"page": e["page_imprimee"], "titre": e["titre"], "mnemoniques": e["mnemoniques"],
                   "langages_listes": e["langages_listes"], "non_disponible": e["non_disponible"],
                   "drapeaux_math": e["affecte_drapeaux_math"], "operandes": ops, "membres": mem, "execution": exe,
                   "prescan_postscan": resume_exec(exe), "defauts": [dict(f, condition=f["condition"]) if re.fullmatch(r"[\w.\[\]]+(?: ?(?:<|>|<=|>=|=|<>|\+|-|\*|/) ?[\w.\[\]]+)*", f["condition"]) else {"condition": None, "a_reformuler": True, "reference": f"{sid} p. {e['page_imprimee']}", "type": f["type"], "code": f["code"]} for f in e["defauts"]], "variantes_operandes_ladder": variantes(e)}
            for m in e["mnemoniques"] or [e["titre"]]:
                instr.setdefault(m, {"editions": {}})["editions"].setdefault(sid, rec)
    # différences entre éditions (effet d'extraction possible : à relire)
    for m, v in instr.items():
        eds = v["editions"]
        if len(eds) < 2:
            continue
        ids = list(eds)
        diffs = []
        for a, b in zip(ids, ids[1:]):
            ea, eb = eds[a], eds[b]
            def sigx(x):
                return sorted((l, r["condition"].lower(), tuple(json.dumps({k: v for k, v in t.items() if k != "reference"}, sort_keys=True) for t in r["actions"])) for l, rs in x["execution"].items() for r in rs)
            def sigo(x):
                return sorted((l, o["nom"], tuple(o["types"])) for l, os_ in x["operandes"].items() for o in os_)
            if sigx(ea) != sigx(eb):
                diffs.append({"entre": [a, b], "aspect": "execution"})
            if (ea["drapeaux_math"] or "").strip() != (eb["drapeaux_math"] or "").strip():
                diffs.append({"entre": [a, b], "aspect": "drapeaux_math"})
            if sigo(ea) != sigo(eb):
                diffs.append({"entre": [a, b], "aspect": "operandes"})
            if ea["defauts"] != eb["defauts"]:
                diffs.append({"entre": [a, b], "aspect": "defauts"})
        if diffs:
            v["ecarts_editions"] = {"statut": "écart d'édition OU d'extraction automatique : à relire avant toute conclusion", "liste": diffs}
    # contrôle croisé : arité ladder documentée par RM014 (catalogue documentees_rm014) vs lignes de tables d'opérandes extraites
    try:
        cat = json.load(open("src/Mgr.Adapters.Logix/Catalog/logix-types.json"))
        rll = cat["documentees_rm014"]["rll"]
        ren = {x["ancien"]: x["nouveau"] for x in cat["renommages_v36"]["table"]}
        for ancien, r in rll.items():
            nom = ren.get(ancien, ancien)
            v = instr.get(nom)
            if not v or r.get("operandes") is None:
                continue
            for sid, ed in v["editions"].items():
                counts = ed.get("variantes_operandes_ladder") or []
                if not counts:
                    ed["controle_rm014"] = "non_comparable"
                else:
                    ed["controle_rm014"] = "concordant" if r["operandes"] in counts else "divergent (extraction ou édition : à relire)"
    except FileNotFoundError:
        pass
    doc = {
        "version_referentiel": "0.1.0",
        "statut": "faits techniques extraits de manuels officiels Rockwell (structure seule : aucune phrase du manuel) ; rôles ladder par heuristique ; non relu ; aucune qualification fonctionnelle",
        "avertissement": "Rôle ladder : déduit du nom ou de la description (heuristique prudente, champ role_base) ou null ; types de retour et comportements aux limites non présents dans les tables ne sont PAS déduits. Les actions non reformulées (code non_reformule) renvoient à la page du manuel et doivent être traitées comme non spécifiées.",
        "sources": sources,
        "instructions": dict(sorted(instr.items())),
    }
    json.dump(doc, open(dst, "w"), ensure_ascii=False, separators=(",", ":"))
    print(len(instr), "mnémoniques,", sum(1 for v in instr.values() if "ecarts_editions" in v), "avec écarts d'édition")


if __name__ == "__main__":
    # Mode unique : structure seule (D-11). Aucune phrase du manuel n'est écrite dans la sortie.
    args = [a for a in sys.argv[1:] if a != "--structure-seule"]
    build(args[0], args[1:])
