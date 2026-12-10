#!/usr/bin/env python3
"""Extrait de la documentation Rockwell 1756-RM014 les tables « Neutral Text Format » des instructions ladder (chap. 9) et ST (chap. 12).

Usage : tools/extrait_instructions_rm014.py <manuel.pdf>   (JSON sur la sortie standard)
Le PDF n'est PAS dans le dépôt (R-04) ; seuls le mnémonique, la forme, le nombre d'opérandes et la page sont retenus (faits d'interface, pas le texte du manuel).
Nécessite pdftotext (poppler). Aucune valeur n'est devinée : une ligne non reconnue est listée dans « non_reconnu ».
"""
import json, re, subprocess, sys

def pages(pdf):
    out = subprocess.run(["pdftotext", "-layout", pdf, "-"], capture_output=True, text=True, check=True).stdout
    return out.split("\f")

ROW = re.compile(r"^(\s*)([A-Za-z][A-Za-z0-9_.]*(?:\.\.\.[A-Z]+)?)\s{2,}(\S.*)$")

def table_rows(page_lines):
    """Renvoie [(mnémonique, texte, page)] : les lignes de continuation (indentées plus que la colonne du mnémonique) sont recollées."""
    rows = []
    started = False
    col1 = None
    for ln in page_lines:
        if "Neutral Text Format" in ln:
            started = True
            continue
        if not started or not ln.strip():
            continue
        if "Publication 1756-RM014" in ln or ln.strip().startswith("Chapter "):
            continue
        m = ROW.match(ln)
        if m and (col1 is None or abs(len(m.group(1)) - col1) <= 1):
            col1 = len(m.group(1)) if col1 is None else col1
            rows.append([m.group(2), m.group(3).strip()])
        elif rows and col1 is not None and len(ln) - len(ln.lstrip()) > col1 + 8:
            rows[-1][1] += " " + ln.strip()
        elif m is None and rows and col1 is not None and len(ln) - len(ln.lstrip()) > col1 + 8:
            rows[-1][1] += " " + ln.strip()
    return rows

def top_level_args(text, name):
    """Nombre d'opérandes de « NAME(a,b,c) » ; None si pas de parenthèses."""
    i = text.upper().find(name.upper() + "(")
    if i < 0:
        i = text.upper().find(name.upper() + " (")
        if i < 0:
            return None
    j = text.index("(", i)
    depth, n, cur = 0, 0, ""
    for ch in text[j:]:
        if ch == "(":
            depth += 1
            if depth == 1:
                continue
        elif ch == ")":
            depth -= 1
            if depth == 0:
                break
        elif ch == "," and depth == 1:
            n += 1
            continue
        cur += ch
    return 0 if cur.strip() == "" and n == 0 else n + 1

FBD_ROW = re.compile(r"^\s*([A-Z][A-Z0-9_]*)\s+Operand := ")

def fbd_blocks(pg):
    """Table « Default Operand and VisiblePins formats » (chap. 10, p. 248-255) : bloc -> broches visibles PAR DÉFAUT (pas forcément toutes les broches existantes).
    Le NOM du bloc est toujours retenu ; si le texte des broches est illisible (coquilles du manuel : guillemet manquant, texte parasite), broches = None."""
    out = {}
    for no, text in enumerate(pg, start=1):
        if not (240 <= no <= 262) or "Operand :=" not in text:
            continue
        lines = text.split("\n")
        for i, ln in enumerate(lines):
            m = FBD_ROW.match(ln)
            if not m:
                continue
            name, buf = m.group(1), ln
            j = i + 1
            while j < len(lines) and not FBD_ROW.match(lines[j]) and "Chapter " not in lines[j] and "Publication 1756" not in lines[j] and len(buf) < 1500:
                buf += " " + lines[j].strip(); j += 1
            mm = re.search(r'VisiblePins := "([^"]*)"', buf)
            pins = [x.strip() for x in mm.group(1).split(",") if x.strip()] if mm else None
            out.setdefault(name, {"broches_par_defaut": pins, "page": no})
    return out

def main(pdf):
    pg = pages(pdf)
    fbd = fbd_blocks(pg)
    rll, st, unknown = {}, {}, []
    for no, text in enumerate(pg, start=1):
        lines = text.split("\n")
        chap = next((l.strip() for l in lines if l.strip().startswith("Chapter ")), "")
        if "Relay Ladder Instructions" in text or (rll and "Chapter 9" in chap and "Neutral Text Format" in text):
            kind = "rll"
        elif "Structured Text Instructions" in text or (st and "Chapter 12" in chap and "Neutral Text Format" in text):
            kind = "st"
        else:
            continue
        for name, body in table_rows(lines):
            n = top_level_args(body, name)
            if kind == "rll":
                if re.fullmatch(r"[A-Za-z0-9_]+", name) and n is not None and body.upper().startswith(name.upper()):
                    rll.setdefault(name.upper(), {"operandes": n, "page": no})
                else:
                    unknown.append({"table": "rll", "mnemonique": name, "page": no})
            else:
                if ":=" in body and "(" in body and not body.upper().startswith(name.upper()):
                    form = "fonction"
                elif body.upper().startswith(name.upper() + "(") or body.upper().startswith(name.upper() + " ("):
                    form = "appel"
                elif ":=" in body:
                    form = "operateur"
                else:
                    form = "construction"
                st.setdefault(name.upper(), {"forme": form, "operandes": n if form in ("appel", "fonction") else None, "page": no})
    json.dump({"source": "Rockwell 1756-RM014 (tables Neutral Text Format)", "rll": dict(sorted(rll.items())), "st": dict(sorted(st.items())), "fbd": dict(sorted(fbd.items())), "non_reconnu": unknown},
              sys.stdout, ensure_ascii=False, indent=1)
    print()

if __name__ == "__main__":
    main(sys.argv[1])
