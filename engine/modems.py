"""Per-gateway profiles and optional local router windows."""
import threading, subprocess, json, re, ipaddress
import gateway as g, insights as x

lock=threading.RLock()
net={}
profile={}
live={}
process=None
status='Disconnected'
static=('model','hardware','firmware')
radio=('rssi','rsrp','sinr','rsrq')
allowed=static+radio+('band','carrier','network','received','sent','signal','cpu','ram','storage')
ARCHER='archer-c20'
ARCHER_MENUS={'open','status','bands','wireless','guest','leases','reserve','statistics','limits','access','logs'}

def same():
    try:
        active=g.who()
        return bool(net.get('key')) and all(active.get(k)==net[k] for k in ('key','index','ip'))
    except Exception:return False

def send(cmd):
    if process and process.poll() is None:
        try:
            process.stdin.write(cmd+'\n')
            process.stdin.flush()
        except OSError:pass

def close():
    global process,status
    with lock:
        send('close')
        process=None
        live.clear()
        status='Disconnected'

def set_network(current,info):
    global net,profile,attempted_key
    with lock:
        if current!=net or profile.get('kind')!=info.get('kind'):
            close()
            net=current.copy()
            attempted_key=None
        profile=info.copy()
        if info.get('kind')=='irancell' and net.get('key'):
            saved=x.read('modem:'+net['key'],{})
            profile.update({k:saved[k] for k in (*static,'verifiedAt') if k in saved})
        elif info.get('kind')!=ARCHER:close()

def view():
    with lock:
        out=dict(profile,status=status,autoSignIn=mode(),canConnect=bool(net.get('key')))
        if status=='Connected' or (profile.get('kind')==ARCHER and process is not None):
            for key,entry in live.items():
                if x.now()-entry['at']<100 or (profile.get('kind')==ARCHER and key=='overview'):
                    out.update(entry['values'])
                    out[key+'At']=entry['at']
        return out

def accept_archer(data):
    """Use session-only snapshots. Do not put Archer clients into home history."""
    global status
    state=data.get('state')
    if state in ('Sign in','Unavailable','Open dashboard'):
        status=state
        if state=='Sign in':live.clear()
        return
    if state!='Connected' or data.get('page')!='archer':return
    status='Connected'
    now=x.now()
    fields=data.get('fields',{})
    if isinstance(fields,dict):
        values={k:g.safe(fields[k]) for k in ('hardware','firmware')
                if isinstance(fields.get(k),str) and re.search(r'\d',fields[k])}
        if values:
            live['overview']={'at':now,'values':{**live.get('overview',{}).get('values',{}),**values}}
    for key,page in [('leases','devicelist'),('counters','statistics')]:
        if not isinstance(data.get(key),list):continue
        rows=[]
        for item in data[key][:256]:
            if not isinstance(item,dict):continue
            ip=item.get('ip')
            if not isinstance(ip,str) or not g.private(ip):continue
            if key=='leases':
                rows.append(dict(ip=ip,name=g.safe(item.get('name'))[:48]))
            elif type(item.get('total'))==int and 0<=item['total']<10**15:
                rows.append(dict(ip=ip,total=item['total']))
        live[page]={'at':now,'values':{key:rows}}

def accept(data):
    global status
    if profile.get('kind')==ARCHER:return accept_archer(data)
    value=data.get('state')
    if value=='Loading':return
    if value in ('Sign in','Unavailable','Open dashboard','Signing in','Needs attention'):
        status=value
        if status!='Open dashboard':live.clear()
        return
    page=data.get('page')
    if value!='Connected' or page not in ('overview','cellular','devicelist'):return
    now=x.now()
    vals={}
    if page=='devicelist':
        leases=[]
        for item in data.get('leases',[])[:128]:
            try:ip=str(ipaddress.IPv4Address(item['ip']))
            except Exception:continue
            if g.private(ip):leases.append(dict(name=g.safe(item.get('name'))[:48],ip=ip))
        vals={'leases':leases,'unparsed':bool(data.get('unparsed'))}
    else:
        for k,v in data.get('fields',{}).items():
            if k not in allowed or not v:continue
            if k in radio or k in ('signal','cpu','ram','storage'):
                hit=re.fullmatch(r'(-?\d{1,3}(?:\.\d+)?)\s*(?:dBm|dB|%)?',str(v).strip(),re.I)
                if not hit:continue
                if k not in radio and not 0<=float(hit[1])<=100:continue
                vals[k]=hit[1]
            elif g.safe(v):vals[k]=g.safe(v)
        if page=='overview' and vals.get('model') and vals.get('firmware'):
            ident={k:vals[k] for k in static if vals.get(k)}
            if any(profile.get(k)!=v for k,v in ident.items()) or now-profile.get('verifiedAt',0)>3600:
                ident['verifiedAt']=now
                x.save('modem:'+net['key'],ident)
                profile.update(ident)
    live[page]={'at':now,'values':vals}
    status='Connected'

def reader(proc):
    global process,status
    try:
        for line in proc.stdout:
            with lock:
                if process is not proc:break
                if not same() or x.paused.is_set():
                    close()
                    break
                try:accept(json.loads(line))
                except (ValueError,TypeError,AttributeError):continue
    finally:
        with lock:
            if process is proc:close()

suppressed=False
attempted_key=None
def saved_path():
    return x.DATA/('irancell-'+net['key']+'.dpapi')
def mode():
    if profile.get('kind')!='irancell' or not net.get('key'):return 'Off'
    path=saved_path()
    if not path.is_file():return 'Off'
    return 'Needs attention' if path.with_suffix('.dpapi.pending').exists() else 'On'

def start_view(action):
    global process,status
    folder=x.BASE/'router'
    process=subprocess.Popen([str(folder/'ModemView.exe'),net['gateway'],net['key'],action],cwd=folder,
        stdin=subprocess.PIPE,stdout=subprocess.PIPE,encoding='utf-8-sig',errors='replace',creationflags=0x08000000)
    status='Opening'
    threading.Thread(target=reader,args=(process,),daemon=True).start()

def command(action,internal=False):
    global process,status,suppressed,attempted_key
    with lock:
        if profile.get('kind')==ARCHER:
            if action=='stop':
                close()
                return {'ok':True}
            if x.boot or x.paused.is_set() or not same() or net.get('home'):
                raise ValueError('Wait for the Archer C20 gateway to be detected.')
            if action=='hide':
                send('hide')
                return {'ok':True}
            if not isinstance(action,str) or action not in {'archer-'+menu for menu in ARCHER_MENUS}:
                raise ValueError('Unsupported Archer C20 action.')
            if process and process.poll() is None:
                send(action)
                return {'ok':True}
            start_view(action)
            return {'ok':True}
        if action=='stop':
            suppressed=True
            close()
        elif action=='hide':send('hide')
        elif action in ('configure','connect','background','forget'):
            if x.boot or x.paused.is_set() or profile.get('kind')!='irancell' or not same():
                raise ValueError('Wait for your Irancell gateway to be detected.')
            if action=='background' and (not internal or suppressed or mode()!='On' or attempted_key==net['key']):return {'ok':False}
            if action=='forget':
                suppressed=True
                old=process
                close()
                if old and old.poll() is None:old.wait(timeout=6)
                for ext in ('.dpapi','.dpapi.pending','.dpapi.new'):
                    saved_path().with_suffix(ext).unlink(missing_ok=True)
                return {'ok':True}
            if process and process.poll() is None:
                if action=='configure':
                    if status=='Connected':raise ValueError('Disconnect first, then choose Set up auto sign-in.')
                    send('configure')
                elif action=='connect':send('show')
                return {'ok':True}
            suppressed=False
            attempted_key=net['key']
            start_view(action)
        else:raise ValueError()
    return {'ok':True}

def auto_sync(stop):
    global attempted_key
    while not stop.wait(3):
        try:
            with lock:
                if x.boot or x.paused.is_set() or suppressed or process is not None:continue
                if mode()=='On' and attempted_key!=net['key']:
                    command('background',True)
        except (ValueError,OSError):pass
