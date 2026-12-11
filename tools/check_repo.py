#!/usr/bin/env python3
"""Contrôles de dépôt J0 : fichiers requis, CLAUDE.md == AGENTS.md, absence de fichiers industriels."""
import pathlib
import re
import sys

root = pathlib.Path(__file__).resolve().parent.parent
errors = []

required = [
    "README.md", "CLAUDE.md", "AGENTS.md", ".gitignore",
    "docs/PROMPT_MAITRE.md", "docs/HANDOFF.md", "docs/DEVELOPMENT_STATUS.md",
    "docs/ENVIRONNEMENT.md", "docs/RISQUES.md", "docs/SEUILS.md", "docs/MODELES.md",
]
for f in required:
    if not (root / f).is_file():
        errors.append(f"fichier requis manquant : {f}")

def body(name):
    p = root / name
    if not p.is_file():
        return None
    return re.sub(r"^# .*\n", "", p.read_text(encoding="utf-8"), count=1)

a, b = body("CLAUDE.md"), body("AGENTS.md")
if a is not None and b is not None:
    # Seule la première ligne (titre) peut différer.
    a2 = re.sub(r"\(identique à [A-Z]+\.md\)", "", a)
    b2 = re.sub(r"\(identique à [A-Z]+\.md\)", "", b)
    if a2.strip() != b2.strip():
        errors.append("CLAUDE.md et AGENTS.md ont un contenu différent")

forbidden = {".acd", ".l5k", ".l5x", ".xef", ".zef", ".apx", ".stu"}
for p in root.rglob("*"):
    if ".git" in p.parts or not p.is_file():
        continue
    if p.suffix.lower() in forbidden and "corpus/synthetique" not in p.as_posix():
        errors.append(f"fichier industriel interdit hors corpus synthétique : {p.relative_to(root)}")

secret = re.compile(r"(ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|sk-[A-Za-z0-9]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----)")
for p in root.rglob("*"):
    if ".git" in p.parts or not p.is_file() or p.suffix.lower() in {".png", ".zip"}:
        continue
    try:
        if secret.search(p.read_text(encoding="utf-8", errors="ignore")):
            errors.append(f"secret possible dans {p.relative_to(root)}")
    except OSError:
        pass

# D-11 : aucun extrait de manuel constructeur dans les référentiels publiés (structure seule) ; pas de PDF dans le dépôt.
for p in root.rglob("*"):
    if ".git" in p.parts or not p.is_file():
        continue
    if p.suffix.lower() == ".xsd" and "tests" not in p.parts and "corpus/synthetique" not in p.as_posix():
        errors.append(f"schéma XSD interdit dans le dépôt public (licence IEC/PLCopen non établie, D-12) : {p.relative_to(root)}")
    if p.suffix.lower() == ".pdf":
        errors.append(f"PDF interdit dans le dépôt public (droits de redistribution) : {p.relative_to(root)}")
sem = root / "src/Mgr.Adapters.Logix/Catalog/logix-semantique.json"
if sem.is_file():
    txt = sem.read_text(encoding="utf-8")
    for needle in ('"description"', '"texte"', "Unexpected operation", "is cleared to", "Rung-condition-in is true."):
        if needle in txt:
            errors.append(f"extrait de manuel probable dans logix-semantique.json (D-11) : {needle}")

if errors:
    print("ÉCHEC")
    for e in errors:
        print(" -", e)
    sys.exit(1)
print("OK : contrôles de dépôt réussis")
