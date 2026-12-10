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
                acts = [a for a in r[1].split("\n") if a.strip()]
                rows.append({"condition": " ".join(r[0].split()), "actions": [{"texte": a, **(effet(a) or {})} for a in acts]})
        elif col0 in ("Operand", "Mnemonic", "Attribute") or col0 in GROUP_ROLE:
            for r in tb["lignes"]:
                if not r[0]:
                    continue
                typ = [t for t in (r[1].split("\n") if len(r) > 1 else []) if t.strip()]
                if "Format" in cols:
                    d = {"nom": r[0], "types": typ, "format": r[cols.index("Format")] or None, "description": r[-1] or None}
                else:
                    d = {"nom": r[0], "types": typ, "description": r[-1] or None}
                if col0 in GROUP_ROLE:
                    d["role"] = GROUP_ROLE[col0]
                    d["groupe"] = col0
                    d["langage"] = lang
                    mem.append(d)
                elif col0 == "Operand":
                    d["role"] = None  # non spécifié par le manuel (pas de colonne de rôle)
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
                texts = [a["texte"] for a in r["actions"]]
                d[key] = "aucune_action_documentee_N/A" if [t.strip().upper() for t in texts] == ["N/A"] else "actions_documentees"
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
            rec = {"page": e["page_imprimee"], "titre": e["titre"], "mnemoniques": e["mnemoniques"],
                   "langages_listes": e["langages_listes"], "non_disponible": e["non_disponible"],
                   "drapeaux_math": e["affecte_drapeaux_math"], "operandes": ops, "membres": mem, "execution": exe,
                   "prescan_postscan": resume_exec(exe), "defauts": e["defauts"], "variantes_operandes_ladder": variantes(e)}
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
                return sorted((l, r["condition"].lower(), tuple(norm(t["texte"]) for t in r["actions"])) for l, rs in x["execution"].items() for r in rs)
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
        "statut": "extraction automatique de manuels officiels Rockwell ; non relue humainement ; aucune qualification fonctionnelle",
        "avertissement": "Les rôles lecture/écriture des opérandes ladder, les types de retour et les comportements aux limites non écrits dans les tables extraites ne sont PAS déduits.",
        "sources": sources,
        "instructions": dict(sorted(instr.items())),
    }
    json.dump(doc, open(dst, "w"), ensure_ascii=False, separators=(",", ":"))
    print(len(instr), "mnémoniques,", sum(1 for v in instr.values() if "ecarts_editions" in v), "avec écarts d'édition")


def strip_text(path):
    """Mode --structure-seule : retire les phrases du manuel (descriptions, textes d'actions), garde les faits structurés."""
    doc = json.load(open(path))
    for v in doc["instructions"].values():
        for ed in v["editions"].values():
            for lst in list(ed["operandes"].values()) + [ed["membres"]]:
                for o in lst:
                    o["description"] = None
            for rows in ed["execution"].values():
                for r in rows:
                    for a in r["actions"]:
                        if "effet" not in a:
                            a["texte"] = "(texte non conservé)"
                        else:
                            a["texte"] = a["effet"]
            for f in ed["defauts"]:
                f["condition"] = f["condition"]
    doc["statut"] += " ; mode structure seule (phrases du manuel retirées)"
    json.dump(doc, open(path, "w"), ensure_ascii=False, separators=(",", ":"))


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if a != "--structure-seule"]
    build(args[0], args[1:])
    if "--structure-seule" in sys.argv:
        strip_text(args[0])
