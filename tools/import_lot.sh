#!/bin/bash
# Import par lot d'un dossier de fichiers .L5X (par ex. une bibliothèque publique CLONÉE HORS de ce dépôt).
# Usage : tools/import_lot.sh <dossier_L5X> <dossier_sortie>      (R-04 : ne jamais copier les fichiers dans ce dépôt)
set -u
src="$1"; out="$2"; bin="$(dirname "$0")/../src/Mgr.Cli/bin/Release/net10.0/migrate.dll"
rm -rf "$out"; mkdir -p "$out"; i=0
while read -r f; do
  i=$((i+1)); o="$out/$i"; mkdir -p "$o"
  timeout 120 dotnet "$bin" import "$f" --sortie "$o" >/dev/null 2>"$o/err.txt"
  printf '%s\t%s\n' "$i" "${f#"$src"/}" >> "$out/index.tsv"
done < <(find "$src" -iname '*.l5x' -not -path '*/.git/*' | sort)
