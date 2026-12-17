"""PoB RU legacy forum URL. Python 3.11+. Read-only unless --apply/--rollback."""
import argparse, hashlib, http.client, json, os, re, ssl, tempfile, time, uuid, zipfile
from pathlib import Path
from urllib.parse import quote, urlsplit
from urllib.request import Request, urlopen

REPO = "chehlaooo/PathOfBuilding-PoE2-RU"
API = "https://api.github.com/repos/" + REPO
DL = "https://github.com/" + REPO + "/releases/download/"
OLD = "v0.24.0-ru.1-beta.1"
RID = 478711117
FIRST = "v0.26.0-ru.1-beta.2"
ORIG = "6109185ffb753173b4f170650d4258eef597403afccef1fa59005c0a7568e497"
SUM0 = "b994929ac894161ddd008abd3ed101ee7d04f51f7b3118043dc35f854af68eaa"
SUM = "SHA256SUMS.txt"
LINK = "PoB2-RU-" + OLD[1:] + "-Windows.zip"
MARK = "<!-- PoB-legacy-v1 "
END = "<!-- /PoB-legacy -->"
UTM = "?utm_source=poe_forum&utm_medium=referral&utm_campaign=ru_beta2&utm_content="
HEAD = {"User-Agent":"PoB-RU-legacy-link", "Cache-Control":"no-cache"}

def require(ok, msg):
    if not ok:
        raise RuntimeError(msg)

def key(tag):
    m = re.fullmatch(r"v(\d+)\.(\d+)\.(\d+)-ru\.(\d+)(?:-beta\.(\d+))?",tag)
    return tuple(map(int,m.groups("999999999"))) if m else ()

def digest(data):
    return hashlib.sha256(data).hexdigest()

def save(path, obj):
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(obj,ensure_ascii=False,indent=2),encoding="utf-8")
    tmp.replace(path)

def get(path):
    with urlopen(Request(API+path,headers=HEAD),timeout=60) as r:
        return json.load(r)

def mutate(method, route, data, mime="application/json"):
    host = "uploads.github.com" if method=="POST" else "api.github.com"
    token = os.environ["GH_TOKEN"]
    if isinstance(data,dict):
        data = json.dumps(data).encode()
    headers = {**HEAD,"Authorization":"Bearer "+token,"Content-Type":mime,
               "Content-Length":str(len(data) if isinstance(data,bytes) else os.fstat(data.fileno()).st_size)}
    con = http.client.HTTPSConnection(host,timeout=600,context=ssl.create_default_context())
    try:
        con.request(method,"/repos/"+REPO+route,data,headers)
        res = con.getresponse()
        require(res.status in (200,201),f"{method} {route}: HTTP {res.status}")
        return json.load(res)
    finally:
        con.close()

def old():
    r = get(f"/releases/{RID}?check={uuid.uuid4().hex}")
    require(r["id"]==RID and r["tag_name"]==OLD and r.get("immutable") is False and not r["draft"],"old release locked or wrong")
    return r

def byname(r):
    return {a["name"]:a for a in r["assets"]}

def select(tag):
    feed = get("/releases?per_page=30")
    top = max((r for r in feed if not r["draft"]),key=lambda r:key(r["tag_name"]))
    require(top["tag_name"]==tag and key(tag)>=key(FIRST),"not newest supported published tag in updater feed")
    return top

def await_feed(tag):
    for n in range(8):
        try:
            names=byname(select(tag))
            if {SUM,"UPDATE-SHA256SUMS.txt","Update-"+tag+".json","PoB2-RU-"+tag[1:]+"-Windows.zip"} <= names.keys():
                return
        except (RuntimeError,OSError):
            pass
        if n<7:
            time.sleep(15)
    raise RuntimeError("Release not ready in public feed")

def fetch(url, path, sha, size):
    h = hashlib.sha256()
    with urlopen(Request(url,headers=HEAD),timeout=180) as src, path.open("wb") as dst:
        require(src.status==200 and urlsplit(src.url).scheme=="https","download failed")
        while chunk:=src.read(1024*1024):
            dst.write(chunk)
            h.update(chunk)
            require(dst.tell()<=size,"oversize")
    require(path.stat().st_size==size and h.hexdigest()==sha,"wrong file size/digest "+url)

def validate(tag, release, commit, folder):
    assets = byname(release)
    prefix = DL+tag+"/"
    def check(name):
        a = assets[name]
        require(a["browser_download_url"]==prefix+name and a["state"]=="uploaded" and
                re.fullmatch("sha256:[a-f0-9]{64}",a["digest"]) and a["size"]>0,name)
        return a
    def download(name):
        a=check(name)
        file=folder/name
        fetch(prefix+name,file,a["digest"][7:],a["size"])
        return file
    name = "PoB2-RU-"+tag[1:]+"-Windows.zip"
    manifest = "Update-"+tag+".json"
    raw = download(manifest).read_bytes()
    m=json.loads(raw)
    require(m["schema"]==1 and m["application"]=="PoB2-RU" and m["toTag"]==tag
            and key(FIRST)<=key(tag) and ()<key(m["fromTag"])<key(tag),"manifest version")
    ref = get("/git/ref/tags/"+tag)["object"]
    require(ref["type"]=="commit" and ref["sha"]==commit,"tag/commit mismatch")
    blob=get("/contents/localization/updates/"+manifest+"?ref="+commit)
    # Git can normalize CRLF on commit. Keep the release SHA-256 byte-exact.
    variants=(raw,raw.replace(b"\r\n",b"\n"))
    require(blob["sha"] in {hashlib.sha1(b"blob "+str(len(b)).encode()+b"\0"+b).hexdigest()
                           for b in variants},"manifest differs from tag")
    delta = "Delta-"+m["fromTag"]+"-to-"+tag+".zip"
    for k,n in (("full",name),("delta",delta)):
        a=check(n)
        require((m[k]["url"],m[k]["sha256"],m[k]["bytes"])==(prefix+n,a["digest"][7:],a["size"]),k+" mismatch")
    for sums,names in [(SUM,[name]),("UPDATE-SHA256SUMS.txt",[delta,manifest])]:
        lines=download(sums).read_text(encoding="utf-8-sig").splitlines()
        for n in names:
            require([check(n)["digest"][7:],n] in [s.split() for s in lines],"checksum "+n)
    path=download(name)
    root=name.removesuffix("-Windows.zip")+"/"
    with zipfile.ZipFile(path) as z:
        require(json.loads(z.read(root+"RU-VERSION.json"))["tag"]==tag,"internal version")
        for n in ("Path of Building-PoE2.exe","PoB2RUUpdater.exe","PoB2RUUpdater.exe.config",
                  "Modules/RuUpdate.lua","Launch.lua","Modules/Main.lua"):
            require(z.getinfo(root+n).file_size>0,n)
        require(z.testzip() is None,"zip CRC")
    return path,m["full"]["sha256"]

def banner(tag,sha,body):
    if body.startswith(MARK):
        require(END in body,"broken notice")
        body=body.split(END,1)[1].lstrip("\r\n")
    return (MARK+tag+" -->\n**Старая ссылка с форума ведёт на сборку "+tag+".** "
            "В имени загрузки сохранено 0.24 для совместимости со старыми ссылками. "
            "Версия внутри архива — "+tag+".\n\n[Сайт проекта](https://chehlaooo.github.io/PathOfBuilding-PoE2-RU/) · "
            "[Описание актуальной сборки](https://github.com/"+REPO+"/releases/tag/"+tag+")\n\n"
            "SHA-256 старой ссылки: "+sha+"\n\nИсходный архив 0.24 сохранён как Original-"+LINK+
            ". Тег, исходный код и описание ниже относятся к 0.24.\n\n"+END+"\n\n"+body)

def inspect_old(r):
    a=byname(r)
    z,s=a[LINK],a[SUM]
    if z["id"]==866805157:
        require(z["digest"]=="sha256:"+ORIG and s["id"]==866805154 and s["digest"]=="sha256:"+SUM0
                and not r["body"].startswith(MARK),"original changed")
    else:
        require(a["Original-"+LINK]["id"]==866805157 and a["Original-"+LINK]["digest"]=="sha256:"+ORIG
                and a["Original-"+SUM]["id"]==866805154 and a["Original-"+SUM]["digest"]=="sha256:"+SUM0
                and r["body"].startswith(MARK) and z["digest"][7:] in r["body"].split(END)[0],"unrecognized mirror")
    return [z,s]

def rename(a,name,label):
    x=mutate("PATCH","/releases/assets/"+str(a["id"]),{"name":name,"label":label or ""})
    require(x["id"]==a["id"] and x["name"]==name and x["digest"]==a["digest"],"asset rename failed")

def body_edit(body):
    x=mutate("PATCH",f"/releases/{RID}",{"body":body})
    require(x["body"].replace("\r\n","\n")==body.replace("\r\n","\n"),"notice mismatch")

def pair(a):
    return [(x["id"],x["digest"],x["name"]) for x in a]

def rollback(j):
    r=old()
    require([x["name"] for x in j["orig"]]==[LINK,SUM] and len(j["stage"])==2
            and all(re.fullmatch("Staged-[a-f0-9]{12}-"+re.escape(name),x["name"])
                    for x,name in zip(j["stage"],[LINK,SUM])),"invalid journal")
    require(r["body"] in (j["before"],j["after"]),"notice edited by another publisher")
    assets={a["id"]:a for a in r["assets"]}
    for i in (0,1):
        pre,stage=j["orig"][i],j["stage"][i]
        a,b=assets[pre["id"]],assets[stage["id"]]
        require(a["name"] in (pre["name"],j["archive"][i]) and a["digest"]==pre["digest"]
                and b["name"] in (stage["name"],pre["name"]) and b["digest"]==stage["digest"],"foreign edits; stop")
    for i in (0,1):
        pre,stage=j["orig"][i],j["stage"][i]
        if assets[stage["id"]]["name"]==pre["name"]:
            rename(stage,stage["name"],"Unused staging file")
        if assets[pre["id"]]["name"]!=pre["name"]:
            rename(pre,pre["name"],pre.get("label"))
    if r["body"]!=j["before"]:
        body_edit(j["before"])
    r=old()
    require(pair(inspect_old(r))==pair(j["orig"]) and r["body"]==j["before"],"rollback unverified")
    print("ROLLBACK_VERIFIED")

def verify(tag,sha,size,folder,expected_body):
    require(byname(select(tag))["PoB2-RU-"+tag[1:]+"-Windows.zip"]["digest"]=="sha256:"+sha,"feed changed")
    r=old()
    z,s=inspect_old(r)
    require(z["digest"]=="sha256:"+sha and r["body"]==expected_body and z["size"]==size,"mirror mismatch")
    require(s["digest"]=="sha256:"+digest(checksums(sha)),"mirror sums")
    for content in ("announcement","build_guide"):
        fetch(DL+OLD+"/"+LINK+UTM+content,folder/"verified.zip",sha,size)
        print("UTM_SHA_OK",content,flush=True)
    print("VERIFIED",tag,sha,"mirror asset",z["id"],"original",866805157)

def checksums(sha):
    return f"{sha}  {LINK}\n{ORIG}  Original-{LINK}\n".encode()

def sync(tag,commit,folder,apply,journal):
    release=select(tag)
    before=old()
    orig=inspect_old(before)
    z=orig[0]
    already=before["body"].startswith(MARK+tag+" -->")
    if z["id"]!=866805157:
        prev=before["body"].split(" -->")[0][len(MARK):]
        require(already or key(FIRST)<=key(prev)<key(tag),"downgrade blocked")
    path,sha=validate(tag,release,commit,folder)
    size=path.stat().st_size
    after=banner(tag,sha,before["body"])
    if already:
        verify(tag,sha,size,folder,after)
        return
    suffix=uuid.uuid4().hex[:12]
    archive=["Original-"+LINK,"Original-"+SUM] if z["id"]==866805157 else [
        "Previous-"+str(z["id"])+"-"+prev+"-Windows.zip","Previous-"+str(z["id"])+"-"+SUM]
    require(not set(archive).intersection(byname(before)),"archive name conflict")
    print("PLAN",OLD,"=>",tag,commit,sha,"previous assets",pair(orig),flush=True)
    if not apply:
        print("READ_ONLY_OK")
        return
    require(not journal.exists(),"keep prior journal; use a new folder")
    stage=[]
    info={"tag":tag,"commit":commit,"before":before["body"],"after":after,
          "orig":orig,"archive":archive,"stage":stage,"status":"STAGING"}
    save(journal,info)
    for name,mime,value,expected in [(LINK,"application/zip",path,sha),(SUM,"text/plain",checksums(sha),digest(checksums(sha)))]:
        tmp="Staged-"+suffix+"-"+name
        route=f"/releases/{RID}/assets?name="+quote(tmp)+"&label=Staging"
        if isinstance(value,bytes):
            obj=mutate("POST",route,value,mime)
        else:
            with value.open("rb") as stream:
                obj=mutate("POST",route,stream,mime)
        require(obj["state"]=="uploaded" and obj["name"]==tmp and obj["digest"]=="sha256:"+expected,"staging mismatch")
        stage.append(obj)
        save(journal,info)
    require(byname(select(tag))[path.name]["digest"]=="sha256:"+sha,"latest changed")
    r=old()
    require(pair(inspect_old(r))==pair(orig) and r["body"]==before["body"] and
            pair([byname(r)[x["name"]] for x in stage])==pair(stage),"concurrent edit")
    info["status"]="SWAPPING"
    save(journal,info)
    try:
        for i in (0,1):
            rename(orig[i],archive[i],"Archive "+archive[i])
            rename(stage[i],orig[i]["name"],"Forum link "+tag if not i else SUM)
        body_edit(after)
        for attempt in range(4):
            try:
                verify(tag,sha,size,folder,after)
                break
            except Exception as e:
                if attempt==3: raise
                print("Rechecking public link",type(e).__name__,flush=True)
                time.sleep(12)
    except BaseException:
        info["status"]="RECOVERY_REQUIRED"
        save(journal,info)
        rollback(info)
        info["status"]="ROLLED_BACK"
        save(journal,info)
        raise
    info["status"]="VERIFIED"
    save(journal,info)

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--tag")
    p.add_argument("--commit")
    p.add_argument("--journal",type=Path,default=Path("mirror-journal.json"))
    g=p.add_mutually_exclusive_group()
    g.add_argument("--apply",action="store_true")
    g.add_argument("--rollback",type=Path)
    args=p.parse_args()
    if args.apply or args.rollback:
        require(os.environ.get("GH_TOKEN"),"GH_TOKEN required")
    if args.rollback:
        j=json.loads(args.rollback.read_text(encoding="utf8"))
        require(j["status"] in ("SWAPPING","RECOVERY_REQUIRED","VERIFIED"),"no swap to roll back")
        rollback(j)
        j["status"]="ROLLED_BACK"
        save(args.rollback,j)
        return
    require(key(args.tag or "") and re.fullmatch("[0-9a-f]{40}",args.commit or ""),"specify --tag and --commit")
    if args.apply:
        await_feed(args.tag)
    with tempfile.TemporaryDirectory() as d:
        sync(args.tag,args.commit,Path(d),args.apply,args.journal)

if __name__=="__main__":
    main()
