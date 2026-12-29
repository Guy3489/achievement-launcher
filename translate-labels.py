import json,urllib.parse,urllib.request,urllib.error,time,pathlib,re,unicodedata
codes = 'de uk fr es it pl ja zh-CN zh-TW pt-PT pt-BR es-419 tr ko ar kk be cs bg da nl fi el hu id ms no ro sv th vi ka hy az uz tg ky tt sr hr sk sl et lt lv he hi fa bn ta ur sw ca af am sq eu bs ceb co cy eo fy ga gd gl gu ha haw ht ig is jv km kn ku la lb lo mg mi mk ml mn mr mt my ne ny or pa ps sd si sm sn so st su te tl xh yi yo zu as ay bm bho ckb dv doi ee gn hmn ilo kri lg ln lus mai mni-Mtei nso om qu sa tk ts ug ak gom rw zh-HK'.split()
labels=json.load(open('catalog-input.json',encoding='utf-8'))
out=pathlib.Path('AchievementLauncher/Languages')
out.mkdir(exist_ok=True)
chunks=[]
for i,x in enumerate(labels):
    item=str(100+i)+'|'+x.replace('\n',' ')+'\n'
    if not chunks or len(urllib.parse.quote_plus(chunks[-1]+item))>6700 or len(chunks[-1]+item)>4400:
        chunks.append('')
    chunks[-1]+=item
def translate(q,lang):
    url='https://translate.googleapis.com/translate_a/single?'+urllib.parse.urlencode(dict(client='gtx',sl='en',tl=lang,dt='t',q=q))
    with urllib.request.urlopen(url,timeout=15) as r:
        return ''.join(x[0] for x in json.load(r)[0] if x[0])
def normalize(x):
    return ''.join(str(unicodedata.decimal(c)) if c.isdecimal() else c for c in x)
print('catalog',len(labels),len(chunks),flush=True)
for lang in codes:
    if (out/(lang+'.json')).exists(): continue
    values={}
    stop=False
    for chunk in chunks:
        try:
            raw=translate(chunk,lang)
        except urllib.error.HTTPError as ex:
            print('HTTP',lang,ex.code,flush=True)
            stop=ex.code in (403,429)
            break
        except Exception as ex:
            print('Unavailable',lang,type(ex).__name__,flush=True)
            break
        finally: time.sleep(0.5)
        for row in raw.splitlines():
            m=re.match(r'^\s*(\d{3})\s*[|｜│।]\s*(.+)$',row)
            if not m: continue
            idx=int(m[1])-100
            if idx<0 or idx>=len(labels) or (str(idx+100)+'|') not in chunk: continue
            s=labels[idx]
            v=m[2].strip().replace('｛','{').replace('｝','}')
            v=re.sub(r'\{\s*(\d)\s*\}',lambda m:'{'+normalize(m[1])+'}',v)
            if not v or len(v)>max(128,5*len(s)) or sorted(re.findall(r'\{\d\}',s))!=sorted(re.findall(r'\{\d\}',v)) or re.search(r'\d{3}\s*[|｜]',v): continue
            values[s]=v
    print('PACK',lang,len(values),[values.get(k,'') for k in ('Settings','Achievements','Interface language','My route')],flush=True)
    if stop: break
    if len(values)>=len(labels)*.75:
        with (out/(lang+'.json')).open('w',encoding='utf-8') as f: json.dump(values,f,ensure_ascii=False,indent=2)
    if lang=='uk' and not list(out.glob('*.json')): break
