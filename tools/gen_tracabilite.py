#!/usr/bin/env python3
"""Génère docs/EXIGENCES_TRACABILITE.md : exigences (EX-xxx) et règles (R-xx) du prompt maître → tests liés.

Les liens viennent des attributs xUnit `[Trait("Exigence", "EX-...")]` posés sur une classe de test
(s'applique à tous ses tests) ou sur une méthode de test. Un lien signifie « au moins un test exerce cette
exigence », JAMAIS « exigence satisfaite » ni « qualifiée ».

Usage : gen_tracabilite.py          → réécrit le fichier
        gen_tracabilite.py --check  → échoue (code 1) si le fichier n'est pas à jour ou si un test cite un identifiant inexistant
"""
import pathlib
import re
import sys

root = pathlib.Path(__file__).resolve().parent.parent
prompt = (root / "docs" / "PROMPT_MAITRE.md").read_text(encoding="utf-8")
out_path = root / "docs" / "EXIGENCES_TRACABILITE.md"

# Identifiants définis : « - **EX-XXX-nn** texte » et « | R-nn | texte | »
defs = {}
for m in re.finditer(r"^- \*\*(EX-[A-Z]+-\d+)\*\* (.+)$", prompt, re.M):
    defs[m.group(1)] = m.group(2).strip()
for m in re.finditer(r"^\| (R-\d+) \| (.+?) \|$", prompt, re.M):
    defs[m.group(1)] = m.group(2).strip()

trait_re = re.compile(r'\[Trait\("Exigence",\s*"([A-Z]+-[A-Z0-9-]+)"\)\]')
class_re = re.compile(r"\bclass\s+(\w+)")
method_re = re.compile(r"public\s+(?:async\s+)?(?:void|Task)\s+(\w+)\s*\(")
test_attr_re = re.compile(r"\[(Fact|Theory)\b")

links = {k: set() for k in defs}
unknown = []
for cs in sorted((root / "tests").rglob("*.cs")):
    if "/obj/" in cs.as_posix() or "/bin/" in cs.as_posix():
        continue
    rel = cs.relative_to(root).as_posix()
    pending, class_ids, cls, is_test = [], [], None, False
    class_methods = []
    for line in cs.read_text(encoding="utf-8").splitlines():
        pending += trait_re.findall(line)
        if test_attr_re.search(line):
            is_test = True
        cm = class_re.search(line)
        if cm and not line.strip().startswith("//"):
            cls, class_ids, pending = cm.group(1), pending, []
            continue
        mm = method_re.search(line)
        if mm and is_test:
            name = f"{cls}.{mm.group(1)}"
            for i in set(pending) | set(class_ids):
                if i in links:
                    links[i].add(f"`{name}` ({rel})")
                else:
                    unknown.append(f"{rel} : {name} cite {i}, absent du prompt maître")
            pending, is_test = [], False

def short(t, n=90):
    t = re.sub(r"\*\*|`", "", t)
    return t if len(t) <= n else t[: n - 1].rstrip() + "…"

order = lambda k: (0 if k.startswith("R-") else 1, k.split("-")[1] if k.startswith("EX") else "", int(k.split("-")[-1]))
lines = [
    "# Traçabilité exigences → tests (FICHIER GÉNÉRÉ — ne pas éditer)",
    "",
    "Généré par `python3 tools/gen_tracabilite.py` à partir de `docs/PROMPT_MAITRE.md` et des attributs `[Trait(\"Exigence\", …)]` des tests.",
    "",
    "**Lecture :** « tests liés » signifie qu'au moins un test exerce une partie de l'exigence. Cela ne signifie **ni** que l'exigence est satisfaite, **ni** qu'elle est qualifiée (R-01, R-02). « aucun » = aucun test ne la touche.",
    "",
    f"Identifiants : {len(defs)} — avec au moins un test lié : {sum(1 for v in links.values() if v)} — sans test : {sum(1 for v in links.values() if not v)}",
    "",
    "| Identifiant | Énoncé (abrégé) | Tests liés |",
    "|---|---|---|",
]
for k in sorted(defs, key=order):
    tests = "<br>".join(sorted(links[k])) if links[k] else "aucun"
    lines.append(f"| {k} | {short(defs[k])} | {tests} |")
content = "\n".join(lines) + "\n"

if unknown:
    print("ÉCHEC : identifiants inconnus cités par des tests :")
    for u in unknown:
        print(" -", u)
    sys.exit(1)

if "--check" in sys.argv:
    if not out_path.is_file() or out_path.read_text(encoding="utf-8") != content:
        print("ÉCHEC : docs/EXIGENCES_TRACABILITE.md n'est pas à jour ; lancer python3 tools/gen_tracabilite.py")
        sys.exit(1)
    print("OK : matrice de traçabilité à jour")
else:
    out_path.write_text(content, encoding="utf-8")
    print(f"écrit {out_path.relative_to(root)} ({len(defs)} identifiants)")
