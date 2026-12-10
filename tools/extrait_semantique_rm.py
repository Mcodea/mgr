#!/usr/bin/env python3
"""Extrait un référentiel sémantique des instructions Logix 5000 depuis les manuels Rockwell (PDF fournis hors dépôt).

Usage : extrait_semantique_rm.py <manuel.pdf> <sortie.json> [--edition "1756-RM018B-EN-P - November 2026"]

Principes (R-04, R-03) :
 - le PDF n'est jamais copié dans le dépôt ; seul un extrait structuré est produit ;
 - aucune valeur n'est déduite : une cellule absente reste absente (null) ; les rôles lecture/écriture
   NE SONT PAS inférés (le manuel ne les donne pas dans une colonne dédiée) ;
 - chaque entrée porte la page imprimée et l'édition source ;
 - les textes conservés sont de courts extraits factuels (descriptions d'opérandes, conditions/actions d'exécution).
"""
import json, re, subprocess, sys, hashlib

PB = "\x01PAGE"  # marqueur de saut de page (non blanc)
HEAD_RE = re.compile(r"Publication\s+1756-\S+\s+-\s+\w+\s+\d{4}")
CHAP_RE = re.compile(r"^\s*Chapter\s+\d+\s+")
TITLE_RE = re.compile(r"^([A-Z][A-Za-z0-9 /,&'\-\.]+?) \(([A-Za-z0-9_/\.,\- ]+)\)\s*$")
COLS_LADDER = ["Operand", "Data Type", "Format", "Description"]


def pages_of(pdf):
    txt = subprocess.run(["pdftotext", "-layout", pdf, "-"], capture_output=True, text=True, check=True).stdout
    return txt.split("\f")


def printed_page(lines):
    for l in lines[:3] + lines[-4:]:
        if HEAD_RE.search(l):
            m = re.search(r"(?:^\s*(\d+)\s+Publication)|(?:(\d+)\s*$)", l)
            if m:
                return int(m.group(1) or m.group(2))
    return None


def clean_page(raw):
    lines = raw.split("\n")
    pp = printed_page(lines)
    body = [l.rstrip() for l in lines if not HEAD_RE.search(l) and not CHAP_RE.match(l) and l.strip() != "Rockwell Automation, Inc."]
    nonblank = [l for l in body if l.strip()]
    if not nonblank:
        return pp, [PB]
    # marge gauche de la page : indentation minimale des lignes de corps non titre
    indents = sorted(len(l) - len(l.lstrip()) for l in nonblank)
    margin = indents[len(indents) // 10] if len(indents) > 10 else indents[0]
    return pp, [PB] + [(l[margin:] if (len(l) - len(l.lstrip())) >= margin else l) for l in body]


def split_cells(line, starts):
    cells = []
    for i, s in enumerate(starts):
        e = starts[i + 1] if i + 1 < len(starts) else len(line) + 1
        cells.append(line[s:e].strip() if len(line) > s else "")
    return cells


def header_starts(line, labels):
    pos = []
    for lab in labels:
        i = line.find(lab)
        if i < 0:
            return None
        pos.append(i)
    return pos if pos == sorted(pos) else None


TABLE_HEADERS = [
    ["Operand", "Data Type", "Format", "Description"],
    ["Operand", "Data Type", "Description"],
    ["Mnemonic", "Data Type", "Description"],
    ["Input Members", "Data Type", "Description"],
    ["Output Members", "Data Type", "Description"],
    ["InOut Members", "Data Type", "Description"],
    ["Input Operands", "Data Type", "Description"],
    ["Output Operand", "Data Type", "Description"],
    ["Condition/State", "Action Taken"],
    ["Fault type", "Fault code"],
]



FIRST_LABELS = {"Operand", "Mnemonic", "Input Members", "Input Member", "Output Members", "Output Member", "InOut Members", "InOut Member",
                "Input Parameter", "Input Parameters", "Output Parameter", "Output Parameters", "InOut Parameter", "InOut Parameters",
                "Input Operands (Left Pins)", "Output Operand (Right Pin)", "Condition/State", "Condition / State", "Condition",
                "Attribute", "Type", "Fault type"}
SECOND_LABELS = {"Data Type", "Type", "Action Taken", "Fault code", "Code"}


def detect_header(line):
    """Retourne (étiquettes, positions) si la ligne est un en-tête de table connu, sinon None."""
    if not line.strip() or line[0] == " " and len(line) - len(line.lstrip()) > 12:
        pass
    cells = [(m.start(), m.group(0).strip()) for m in re.finditer(r"\S(?:.*?\S)?(?=\s{2,}|$)", line)]
    if len(cells) < 2 or cells[0][1] not in FIRST_LABELS or cells[1][1] not in SECOND_LABELS:
        return None
    return [c[1] for c in cells], [c[0] for c in cells]


def parse_tables_with_pos(lines):
    """Découpe en tables : une table commence par une ligne d'en-tête connue et dure jusqu'à une ligne non conforme."""
    tables, i = [], 0
    n = len(lines)
    while i < n:
        hit = detect_header(lines[i])
        if not hit:
            i += 1
            continue
        labs, st = hit
        rows, j = [], i + 1
        cur = None
        blank = 0
        pagebreak = False
        while j < n:
            l = lines[j]
            if l == PB:
                pagebreak = True
                blank = 0
                j += 1
                continue
            if pagebreak and l.strip():
                pagebreak = False
                h2 = detect_header(l)
                if h2 is not None:
                    if h2[0] == labs:
                        st = h2[1]  # en-tête répété en haut de page : colonnes de cette page
                        j += 1
                        continue
                    break
                if len(l) - len(l.lstrip()) >= st[1] - 3 and cur is not None:
                    # continuation sans en-tête : colonnes propres à la page, estimées sur la première ligne complète
                    for q in range(j, min(n, j + 40)):
                        if lines[q] == PB:
                            break
                        toks = [(m.start(), m.group(0)) for m in re.finditer(r"\S(?:.*?\S)?(?=\s{2,}|$)", lines[q])]
                        if len(toks) == len(labs) and lines[q][:1] != " ":
                            st = [t[0] for t in toks]
                            break
                else:
                    break
            if not l.strip():
                if pagebreak:
                    j += 1
                    continue
                blank += 1
                if blank > 2:
                    q = j
                    while q < n and not lines[q].strip():
                        q += 1
                    if not (q < n and lines[q] == PB):
                        break
                j += 1
                continue
            # une nouvelle en-tête de table ou un titre de section termine la table
            if detect_header(l) is not None:
                break
            ind = len(l) - len(l.lstrip())
            if ind < st[0] - 1 and cur is not None and re.fullmatch(r"[A-Z][A-Z0-9_]*\*?", l.strip()) and len(cur) > 1:
                # marge de page décalée : un type de donnée seul sur sa ligne prolonge la colonne « type » de la ligne courante
                cur[1] = (cur[1] + "\n" + l.strip()).strip()
                blank = 0
                j += 1
                continue
            if ind < st[0] - 1 and not rows:
                break
            if ind < st[0] - 1:
                break
            if any(0 < s_ <= len(l) - 1 and l[s_ - 1] != " " and l[s_] != " " for s_ in st[1:]):
                break  # coupure au milieu d'un mot : paragraphe, pas une ligne de table
            cells = split_cells(l, st)
            if blank > 0 and cells[0] and not any(cells[1:]) and len(cells[0].split()) >= 2 and rows:
                break  # titre de la table suivante (ex. « TIMER Structure »)
            if cells[0] and ind <= st[0] + 1 and not (blank == 0 and cur is not None and not any(cells[1:]) and len(cells[0]) < 3):
                cur = cells
                rows.append(cur)
            elif cur is None and not cells[0]:
                cur = cells
                rows.append(cur)
            elif cur is not None:
                for k, c in enumerate(cells):
                    if c:
                        cur[k] = (cur[k] + " " + c).strip() if cur[k] and k != 1 else (cur[k] + ("\n" if cur[k] and k == 1 else "") + c).strip()
            else:
                break
            blank = 0
            j += 1
        if rows or (j < n and not rows):
            tables.append((i, {"colonnes": labs, "lignes": rows, "_fin": j}))
        i = max(j, i + 1)
    return tables


def parse_tables(lines):
    return [t for _, t in parse_tables_with_pos(lines)]


CTX = ["Ladder Diagram", "Function Block Diagram", "Structured Text", "FBD Block", "FBD Function", "Operands", "Execution",
       "Major/Minor Faults", "Arithmetic Status Flags", "Description", "Example", "Fault Conditions"]


def contextualise(lines):
    """Associe à chaque table la dernière rubrique (langage, bloc) rencontrée avant elle."""
    tables = parse_tables_with_pos(lines)
    ctx, bloc, tabs, k = None, None, [], 0
    marks = []
    for i, l in enumerate(lines):
        t = l.strip()
        if t in ("Ladder Diagram", "Function Block Diagram", "Structured Text", "FBD Block", "FBD Function"):
            marks.append((i, "langage", t))
        elif t in ("Operands", "Execution", "Major/Minor Faults", "Arithmetic Status Flags", "Description", "Example", "Available Languages"):
            marks.append((i, "rubrique", t))
    for pos, tb in tables:
        lang = rub = None
        for (i, kind, v) in marks:
            if i < pos:
                if kind == "langage":
                    lang = v
                else:
                    rub = v
        tb["langage"] = lang
        tb["_debut"] = pos
        tb["rubrique"] = rub
        tabs.append(tb)
    # fusion : une table de mêmes colonnes dont la première ligne n'a pas de première cellule prolonge la précédente
    merged = []
    for tb in tabs:
        if (merged and tb["rubrique"] == "Execution" and merged[-1]["rubrique"] == "Execution" and merged[-1]["langage"] == tb["langage"]
                and merged[-1]["colonnes"] == tb["colonnes"] and tb["lignes"]
                and not any(x.strip() and x != PB for x in lines[merged[-1]["_fin"]:tb["_debut"]])):
            if tb["lignes"][0][0] or not merged[-1]["lignes"]:
                merged[-1]["lignes"].extend(tb["lignes"])
            else:
                last = merged[-1]["lignes"][-1]
                for kx, c in enumerate(tb["lignes"][0]):
                    if c:
                        last[kx] = (last[kx] + "\n" + c).strip() if last[kx] else c
                merged[-1]["lignes"].extend(tb["lignes"][1:])
            merged[-1]["_fin"] = tb["_fin"]
            continue
        if merged and merged[-1]["colonnes"] == tb["colonnes"] and tb["lignes"] and not tb["lignes"][0][0] and merged[-1]["lignes"]:
            last = merged[-1]["lignes"][-1]
            for kx, c in enumerate(tb["lignes"][0]):
                if c:
                    last[kx] = (last[kx] + "\n" + c).strip() if last[kx] else c
            merged[-1]["lignes"].extend(tb["lignes"][1:])
        else:
            merged.append(tb)
    for tb in merged:
        tb.pop("_fin", None)
        tb.pop("_debut", None)
    return merged


FAULT_RE = re.compile(r"^\s*(?:A (?:major|minor) fault will occur if:\s+)?(.*?\S)\s{2,}(\d{1,3})\s{2,}(\d{1,4})\s*$")


def parse_faults(lines):
    """Lignes « condition   type   code » situées sous « Major/Minor Faults » (types et codes de défaut)."""
    out, on = [], False
    for l in lines:
        t = l.strip()
        if t.startswith("Major/Minor Faults") or t.startswith("A major fault will occur") or t.startswith("A minor fault will occur"):
            on = True
        if t == "Execution" or t.startswith("Arithmetic Status") or t == "Example":
            on = False
        if on:
            m = FAULT_RE.match(l)
            if m and m.group(1) not in ("Fault type",):
                out.append({"condition": m.group(1).strip(), "type": int(m.group(2)), "code": int(m.group(3))})
    return out


def parse(pdf, edition):
    pages = pages_of(pdf)
    # corps complet : liste de (page imprimée, index pdf, ligne)
    allines = []
    for idx, raw in enumerate(pages):
        pp, ls = clean_page(raw)
        for l in ls:
            allines.append((pp if pp is not None else idx + 1, idx + 1, l))
    # titres d'instruction : autorité = table des matières (« Titre (MNEM) ..... page »)
    toc = {}
    for l in "\n".join(pages[:12]).split("\n"):
        m = re.match(r"^\s*(.+?)\.{5,}\s*(\d+)\s*$", l)
        if m and re.search(r"\([A-Za-z0-9_]+\)\s*$", m.group(1).strip()):
            toc[m.group(1).strip()] = int(m.group(2))
    titles = []
    for k, (pp, ix, l) in enumerate(allines):
        if l and not l[0].isspace() and l.strip() in toc and abs(toc[l.strip()] - pp) <= 1:
            name = l.strip()
            mn = re.findall(r"\(([A-Za-z0-9_]+)\)", name)
            titles.append((k, re.sub(r"\s*\([A-Za-z0-9_]+\)", "", name).strip(), mn))
    seen = {t[1] for t in titles}
    entry_missing = [x for x in toc if re.sub(r"\s*\([A-Za-z0-9_]+\)", "", x).strip() not in seen]
    out = []
    for t, (k, name, mnems) in enumerate(titles):
        end = titles[t + 1][0] if t + 1 < len(titles) else len(allines)
        sec = allines[k:end]
        text = [x[2] for x in sec]
        entry = {"titre": name, "mnemoniques": mnems, "page_imprimee": sec[0][0], "page_pdf": sec[0][1], "edition": edition}
        full = "\n".join(text)
        # disponibilité par langage
        disp = {}
        for lang, key in (("ladder", "Ladder Diagram"), ("fbd", "Function Block"), ("st", "Structured Text")):
            pass
        block = re.search(r"Available Languages\n(.*?)(?:\n\s*\n\s*\n|\nOperands|\n\s*Operands\n)", full, re.S)
        listed = block.group(1) if block else ""
        entry["langages_listes"] = [x for x in ("Ladder Diagram", "Function Block Diagram", "Structured Text") if x in listed]
        entry["non_disponible"] = [lang for lang, pat in (("ladder", r"not available in ladder"), ("fbd", r"not available in function block"), ("st", r"not available in structured text")) if re.search(pat, full, re.I)]
        m = re.search(r"Affects Math Status Flags\s*\n\s*(\S[^\n]*)", full)
        entry["affecte_drapeaux_math"] = m.group(1).strip() if m else None
        entry["tables"] = contextualise(text)
        entry["defauts"] = parse_faults(text)
        # contexte (langage) des tables : section la plus proche au-dessus
        out.append(entry)
    if entry_missing:
        print("titres de la table des matières non retrouvés :", entry_missing, file=sys.stderr)
    return out


def main():
    pdf, dst = sys.argv[1], sys.argv[2]
    ed = sys.argv[sys.argv.index("--edition") + 1] if "--edition" in sys.argv else ""
    data = parse(pdf, ed)
    h = hashlib.sha256(open(pdf, "rb").read()).hexdigest()
    json.dump({"source_sha256": h, "edition": ed, "instructions": data}, open(dst, "w"), ensure_ascii=False, indent=1)
    print(len(data), "instructions")


if __name__ == "__main__":
    main()
