"""Offline only. No credentials or network needed."""
import copy, json, tempfile, contextlib, io
from pathlib import Path
from unittest.mock import patch
from urllib.parse import parse_qs,urlsplit
import forum_mirror as m

def asset(i,n,h):
    return dict(id=i,name=n,digest="sha256:"+h,state="uploaded",label=None)
def case(d,fail):
    state=dict(id=m.RID,tag_name=m.OLD,immutable=False,draft=False,body="История 0.24\n",assets=[
        asset(866805157,m.LINK,m.ORIG),asset(866805154,m.SUM,m.SUM0)])
    orig=copy.deepcopy(state)
    calls=0
    cur=m.FIRST
    second="v0.26.0-ru.1-beta.3"
    def data(): return cur.encode()
    def filename(): return "PoB2-RU-"+cur[1:]+"-Windows.zip"
    def feed(tag):
        assert tag==cur
        return dict(assets=[asset(1,filename(),m.digest(data()))])
    def validate(tag,r,c,folder):
        f=d/filename();f.write_bytes(data())
        return f,m.digest(data())
    def mutate(method,path,value,*args):
        nonlocal calls
        calls+=1
        if calls==fail:
            raise RuntimeError("injected")
        if method=="POST":
            content=value if type(value)==bytes else value.read()
            v=asset(999000+calls,parse_qs(urlsplit(path).query)["name"][0],m.digest(content))
            v["size"]=len(content)
            state["assets"].append(v)
        elif "/assets/" in path:
            v=next(x for x in state["assets"] if x["id"]==int(path.split("/")[-1]))
            assert value["name"] not in m.byname(state)
            v.update(value)
        else:
            assert path=="/releases/"+str(m.RID)
            state.update(value);v=state
        return copy.deepcopy(v)
    def fetch(url,path,h,size):
        assert url.startswith(m.DL+m.OLD+"/"+m.LINK+m.UTM)
        if fail>=8 and url.endswith("build_guide"):
            raise RuntimeError("injected")
        assert m.byname(state)[m.LINK]["digest"]=="sha256:"+h
    with patch.object(m,"get",side_effect=lambda p:copy.deepcopy(state)),patch.object(m,"select",side_effect=feed), \
        patch.object(m,"validate",side_effect=validate),patch.object(m,"mutate",side_effect=mutate), \
        patch.object(m,"fetch",side_effect=fetch),patch.object(m.time,"sleep"):
        def run(name):
            m.sync(cur,"a"*40,d,True,d/name)
        try:
            run("one.json")
            assert not fail
        except RuntimeError as e:
            assert fail and str(e)=="injected"
            if 8<=fail<=12:
                j=json.loads((d/"one.json").read_text(encoding="utf8"))
                assert j["status"]=="RECOVERY_REQUIRED"
                m.rollback(j)
            assert m.pair(m.inspect_old(state))==m.pair(orig["assets"]) and state["body"]==orig["body"]
            return
        assert calls==7
        run("again.json")
        assert calls==7
        first=copy.deepcopy(state)
        cur=second
        run("two.json")
        assert calls==14 and m.byname(state)[m.LINK]["digest"]=="sha256:"+m.digest(data())
        assert state["body"].count(m.MARK)==1
        m.rollback(json.loads((d/"two.json").read_text(encoding="utf8")))
        assert m.pair(m.inspect_old(state))==m.pair(m.inspect_old(first)) and state["body"]==first["body"]
        m.rollback(json.loads((d/"one.json").read_text(encoding="utf8")))
        assert m.pair(m.inspect_old(state))==m.pair(orig["assets"]) and state["body"]==orig["body"]

if __name__=="__main__":
    for i in range(14):
        with tempfile.TemporaryDirectory() as t, contextlib.redirect_stdout(io.StringIO()):
            case(Path(t),i)
    print("PASS: first + repeat + next + two manual rollbacks + 13 fault scenarios including recovery")
