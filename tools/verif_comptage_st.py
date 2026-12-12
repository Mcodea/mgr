#!/usr/bin/env python3
"""Contrôle de non-perte : pour chaque routine ST sans instruction inconnue, nombre d instructions de l IR == nombre de « ; » du source (hors commentaires et chaînes). Usage : python3 tools/verif_comptage_st.py <dossier_sortie_import_lot> <dossier_des_L5X>"""
import json,sys,os,re,collections
import xml.etree.ElementTree as ET
lot,base=sys.argv[1],sys.argv[2]
def strip(t):
    out=[];i=0;n=len(t)
    while i<n:
        c=t[i]
        if t.startswith('//',i):
            while i<n and t[i]!='\n': i+=1
        elif t.startswith('(*',i):
            j=t.find('*)',i+2); i=n if j<0 else j+2
        elif t.startswith('/*',i):
            j=t.find('*/',i+2); i=n if j<0 else j+2
        elif c in "'\"":
            q=c;i+=1
            while i<n and t[i]!=q:
                if t[i]=='$': i+=1
                i+=1
            i+=1
        else: out.append(c);i+=1
    return ''.join(out)
def count_ir(stmts):
    k=0
    for s in stmts or []:
        k+=1
        for b in s.get('branches',[]) or []: k+=count_ir(b.get('body'))
        k+=count_ir(s.get('else')) if s.get('noeud') in('si','selon') else 0
        if s.get('noeud') in('pour','tant_que','repeter'): k+=count_ir(s.get('body'))
    return k
def has_unknown(stmts):
    for s in stmts or []:
        if s.get('noeud')=='inconnu': return True
        for b in s.get('branches',[]) or []:
            if has_unknown(b.get('body')): return True
        if has_unknown(s.get('else')) or has_unknown(s.get('body')): return True
    return False
idx={l.split('\t')[0]:l.rstrip('\n').split('\t')[1] for l in open(os.path.join(lot,'index.tsv'))}
tot=collections.Counter(); bad=[]
for n,rel in idx.items():
    d=os.path.join(lot,n); 
    if not os.path.exists(d+'/ir.json'): continue
    ir=json.load(open(d+'/ir.json'))
    root=ET.parse(os.path.join(base,rel)).getroot()
    src={}
    for prog in root.iter('Program'):
        for r in prog.iter('Routine'):
            if r.get('Type')=='ST': src[('Program:'+prog.get('Name'),r.get('Name'))]=r
    for a in root.iter('AddOnInstructionDefinition'):
        for r in a.iter('Routine'):
            if r.get('Type')=='ST': src[('AOI:'+a.get('Name'),r.get('Name'))]=r
    conts=[('Program:'+p['name'],p['routines']) for p in ir['programs']]+[('AOI:'+a['name'],a['routines']) for a in ir['aois']]
    for cn,routs in conts:
        for r in routs:
            if r['language']!='ST': continue
            sr=src.get((cn,r['name']))
            if sr is None: tot['sans_source']+=1; continue
            lines=[(l.text or '') for l in sr.iter('Line')]
            semis=strip('\n'.join(lines)).count(';')
            irn=count_ir(r.get('body'))
            unk=has_unknown(r.get('body'))
            tot['routines']+=1
            if unk:
                tot['avec_inconnu']+=1
                if irn>semis: bad.append((n,cn,r['name'],'IR>source',irn,semis))
            else:
                tot['sans_inconnu']+=1
                if irn!=semis: bad.append((n,cn,r['name'],r['status'],irn,semis))
                else: tot['egal']+=1
print(dict(tot)); print('écarts:',len(bad)); 
for b in bad[:12]: print(b)
