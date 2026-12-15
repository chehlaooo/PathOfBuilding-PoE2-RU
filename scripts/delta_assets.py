"""Create a hash-pinned file patch and external update manifest from reviewed inventories."""
from pathlib import Path, PurePosixPath
import argparse,hashlib,json,re,unicodedata,zipfile
TAG=re.compile(r'^v\d+\.\d+\.\d+-ru\.\d+(?:-beta\.\d+)?$')
REPO='chehlaooo/PathOfBuilding-PoE2-RU'
PROTECTED={'settings.xml','imgui.ini','simplegraphic.cfg','ru-update-pending.json','ru-update-ready.txt','installed.cfg','first.run','poe_api_response.json'}
DEVICES=re.compile(r'^(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)',re.I)
PACKAGED_MUTABLE_DEFAULTS={'SimpleGraphic/SimpleGraphic.cfg'}
def sha(p):
 with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def load_inventory(p):
 x=json.loads(p.read_text('utf-8-sig'))
 if isinstance(x,dict):
  if 'final_candidate_files' in x:x=x['final_candidate_files']
  elif 'targetFiles' in x:x=x['targetFiles']
  elif 'files' in x and isinstance(x['files'],dict):x=x['files']
 if isinstance(x,list):
  result={}
  for row in x:
   assert row['path'] not in result,'Duplicate inventory path';result[row['path']]=row['sha256']
  return result
 assert isinstance(x,dict)
 return x
def path_ok(path):
 assert isinstance(path,str) and path and path==unicodedata.normalize('NFC',path)
 assert '\\' not in path and ':' not in path and not path.startswith('/')
 parts=PurePosixPath(path).parts
 assert '/'.join(parts)==path and all(x not in ('','.','..') and not x.endswith((' ','.')) and not DEVICES.match(x) for x in parts)
 assert not any(x.casefold() in ('builds','profiles','.git','__pycache__','.ru-update') for x in parts)
 assert parts[-1].casefold() not in PROTECTED
 assert not any(ord(c)<32 for c in path)
 return path
def inventory(root,files):
 rows=[];seen=set()
 for path,value in sorted(files.items()):
  # The full ZIP supplies an initial renderer config; after installation it is
  # user state, so patches neither validate nor replace that one explicit path.
  if path in PACKAGED_MUTABLE_DEFAULTS:continue
  path_ok(path);assert path.casefold() not in seen;seen.add(path.casefold());p=root/path
  expected=value['sha256'] if isinstance(value,dict) else value
  assert sha(p)==expected,path
  rows.append({'path':path,'sha256':expected,'bytes':p.stat().st_size})
 return rows
def create(source,target,source_files,target_files,from_tag,to_tag,full_archive,out):
 assert TAG.fullmatch(from_tag) and TAG.fullmatch(to_tag) and from_tag!=to_tag
 for directory,tag in [(source,from_tag),(target,to_tag)]:
  version=directory/'RU-VERSION.json'
  if version.exists():assert json.loads(version.read_text('utf-8-sig'))['tag']==tag,'Inventory tag mismatch'
 base=inventory(source,source_files);dest=inventory(target,target_files)
 old={x['path']:x for x in base};new={x['path']:x for x in dest}
 # Reject case-only renames that Windows cannot represent as independent files.
 for path in new:
  prior=next((k for k in old if k.casefold()==path.casefold()),None)
  assert prior is None or prior==path,path
 changed=[p for p in new if old.get(p)!=new[p]]
 out.mkdir(parents=True,exist_ok=True);name='Delta-'+from_tag+'-to-'+to_tag+'.zip';archive=out/name
 assert not archive.exists()
 with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=6) as z:
  for path in sorted(changed):
   info=zipfile.ZipInfo(path,(2026,12,15,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;info.external_attr=0o100644<<16
   z.writestr(info,(target/path).read_bytes())
 with zipfile.ZipFile(archive) as z:
  assert len(z.namelist())==len(changed) and set(z.namelist())==set(changed) and z.testzip() is None
  for path in changed:assert hashlib.sha256(z.read(path)).hexdigest()==new[path]['sha256']
 url='https://github.com/'+REPO+'/releases/download/'+to_tag+'/'
 expected='PoB2-RU-'+to_tag[1:]+'-Windows.zip';assert full_archive.name==expected
 manifest={'schema':1,'application':'PoB2-RU','fromTag':from_tag,'toTag':to_tag,'baseFiles':base,'targetFiles':dest,'delta':{'url':url+name,'sha256':sha(archive),'bytes':archive.stat().st_size},'full':{'url':url+expected,'sha256':sha(full_archive),'bytes':full_archive.stat().st_size}}
 path=out/('Update-'+to_tag+'.json');assert not path.exists();path.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf8')
 sums=out/'UPDATE-SHA256SUMS.txt';sums.write_text(sha(archive)+'  '+archive.name+'\n'+sha(path)+'  '+path.name+'\n','ascii')
 return {'schema':1,'fromTag':from_tag,'toTag':to_tag,'changed':len(changed),'removed':sorted(set(old)-set(new)),'baseManaged':len(base),'targetManaged':len(dest),'unmanagedPackagedDefaults':sorted(PACKAGED_MUTABLE_DEFAULTS),'delta':str(archive),'deltaBytes':archive.stat().st_size,'deltaSha256':sha(archive),'manifest':str(path),'manifestSha256':sha(path),'fullBytes':full_archive.stat().st_size}
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--source',type=Path,required=True);ap.add_argument('--target',type=Path,required=True);ap.add_argument('--source-inventory',type=Path,required=True);ap.add_argument('--target-inventory',type=Path,required=True);ap.add_argument('--from-tag',required=True);ap.add_argument('--to-tag',required=True);ap.add_argument('--full-archive',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);a=ap.parse_args()
 result=create(a.source,a.target,load_inventory(a.source_inventory),load_inventory(a.target_inventory),a.from_tag,a.to_tag,a.full_archive,a.out)
 (a.out/'delta-build-result.json').write_text(json.dumps(result,indent=2),'utf8');print(json.dumps(result))
