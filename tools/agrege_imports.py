#!/usr/bin/env python3
"""Agrège les sorties de tools/import_lot.sh : comptages seulement (aucun nom de tag ni contenu). Usage : python3 tools/agrege_imports.py <dossier_sortie>"""
import os,sys
os.chdir(sys.argv[1])
import json,glob,collections

diag=collections.Counter(); rstat=collections.Counter(); n=0; ok=0; err_files=0; st=collections.Counter(); msg={}
for d in glob.glob('[0-9]*'):
    n+=1
    if not os.path.exists(d+'/ir.json'): continue
    ok+=1; ir=json.load(open(d+'/ir.json')); inv=json.load(open(d+'/inventaire.json'))
    for e in inv['entries']: st[e['status']]+=1
    if any(x['severity']=='ERREUR' for x in ir['diagnostics']): err_files+=1
    for x in ir['diagnostics']: diag[(x['severity'],x['code'])]+=1; msg.setdefault(x['code'],x['message'][:110])
    for p in ir['programs']:
        for r in p['routines']: rstat[(r['language'],r['status'])]+=1
    for a in ir['aois']:
        for r in a['routines']: rstat[(r['language'],r['status'])]+=1
print('fichiers',n,'importés',ok,'avec ≥1 ERREUR',err_files); print(dict(st)); print(dict(rstat))
for k,v in diag.most_common(14): print(v,k,'|',msg[k[1]])
