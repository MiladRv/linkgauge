"""Local data and UI integration for LinkGauge 3.8."""
import profile_config
from datetime import datetime, timedelta
from statistics import median, mean
from pathlib import Path
import ipaddress, time, sqlite3, json, statistics, threading, re, subprocess, sys, os, calendar, urllib.request, collections
import monitor as m
BASE=Path(__file__).resolve().parent
DATA=BASE/'data' if '--preview' in sys.argv else Path(os.environ['LOCALAPPDATA'])/'LinkGauge'/'3'/'data'
paused=threading.Event()
epoch=0
DB=DATA/'measurements.sqlite'
boot='--boot' in sys.argv
S=threading.RLock()
app=None
last_summary={}
summary_time=0
defaults={'cap':0,'limit':80,'alerts':True,'unknown':True,'outage':True,'printer':True,'warnPing':180}
def db():
    return sqlite3.connect(DB,timeout=10)
def read(k,default):
    with db() as c:r=c.execute('select payload from info where k=?',(k,)).fetchone()
    return json.loads(r[0]) if r else default
def save(k,v):
    with db() as c:c.execute('insert or replace into info values(?,?)',(k,json.dumps(v)))
def init():
    global prefs,stats
    with db() as c:
        c.execute('PRAGMA journal_mode=DELETE' if boot else 'PRAGMA journal_mode=WAL')
        c.executescript("""
        create table if not exists quality(t integer primary key,seconds real,rx integer,tx integer,sent real,received real,target text,loss integer,link text);
        create table if not exists devices(id text primary key,ip text,name text,alias text,icon text,known integer,first integer,last integer,src text,traffic integer,bps integer,updated integer);
        create table if not exists presence(id text,started integer,ended integer,source text,primary key(id,started));
        create table if not exists alerts(t integer,kind text,msg text,seen integer);
        create table if not exists tests(t integer,down real,up real,latency real);
        create table if not exists device_rates(id text,t integer,rate integer,total integer,primary key(id,t));
        """)
        if not c.execute("select 1 from info where k='migration'").fetchone():
            c.execute("""insert or ignore into quality(t,seconds,rx,tx)
              select t,s,round(down*s*125000),round(up*s*125000) from
              (select t,down,up,t-lag(t) over(order by t) s from samples)
              where s between 1 and 28 and down is not null and up is not null""")
            c.execute("insert into info values('migration','2')")
    prefs={**defaults,**read('prefs',{})}
    stats=read('routerTables',{})
def now():return int(time.time())
def rows(q,params=()):
    with db() as c:
        c.row_factory=sqlite3.Row
        return [dict(r) for r in c.execute(q,params)]
def notify(kind,text):
    with db() as c:c.execute('insert into alerts values(?,?,?,0)',(now(),kind,text))
    if boot or paused.is_set() or not prefs['alerts'] or kind=='System':return
    if not prefs.get({'Printer':'printer','Device':'unknown','Network':'outage'}.get(kind,'alerts'),True):return
    safe=re.sub('[^A-Za-z0-9 .,%():/+-]',' ',text)[:156]
    try:
        subprocess.Popen(['powershell.exe','-NoProfile','-NonInteractive','-Command',
        "Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName System.Drawing; $n=New-Object System.Windows.Forms.NotifyIcon; $n.Icon=[System.Drawing.SystemIcons]::Information; $n.Visible=$true;$n.ShowBalloonTip(6000,'LinkGauge', '"+safe+"',[System.Windows.Forms.ToolTipIcon]::Info); Start-Sleep -Seconds 8; $n.Dispose()"],creationflags=0x08000000)
    except OSError:pass

def summary(force=False):
    global last_summary,summary_time
    if not force and now()-summary_time<45:return last_summary
    current=datetime.now()
    day=current.replace(hour=0,minute=0,second=0,microsecond=0)
    month=day.replace(day=1)
    week=day-timedelta(days=6)
    oldest=min(month,week)
    with db() as c:
        def totals(start):
            a=c.execute('select sum(rx),sum(tx),sum(seconds) from quality where t>=? and rx is not null and tx is not null',(int(start.timestamp()),)).fetchone()
            return [round(v or 0) for v in a]
        days=list(c.execute("""select date(t,'unixepoch','localtime'),sum(rx),sum(tx),round(sum(seconds)) from quality where t>=? and rx is not null and tx is not null group by 1 order by 1""",(int(oldest.timestamp()),)))
        hours=list(c.execute("""select strftime('%H',t,'unixepoch','localtime'),sum(rx+tx),avg((rx+tx)*8.0/seconds/1000000),sum(seconds) from quality where t>=? and rx is not null and tx is not null group by 1""",(int(week.timestamp()),)))
        quality=list(c.execute("""select strftime('%H',s.t,'unixepoch','localtime'),round(avg(ping),1),round(avg(loss)*100,1),count(*) from samples s left join quality q on s.t=q.t where s.t>=? group by 1""",(int(week.timestamp()),)))
        reports=list(c.execute("""select date(s.t,'unixepoch','localtime'),count(*),sum(1-online),round(avg(ping),1),round(avg(loss)*100,2),sum(rx),sum(tx),round(sum(seconds)) from samples s left join quality q on s.t=q.t where s.t>=? group by 1 order by 1 desc""",(int((day-timedelta(days=34)).timestamp()),)))
        raw=list(c.execute("select t,online,gw from samples where t>=? order by t",(int(week.timestamp()),)))
        events=[];prev=None;active=False
        for t,online,gw in raw:
            if not prev or t-prev>28:active=False
            if not online:
                if not active:events.append([t,t,0,'Upstream' if gw!=None else 'Local or unknown',False])
                active=True
                events[-1][1]=t;events[-1][2]+=1
            elif active:events[-1][1]=t;events[-1][4]=True;active=False
            prev=t
        monthly=totals(month)
        forecast=None
        if monthly[2]>=3600:
            length=calendar.monthrange(day.year,day.month)[1]*86400
            forecast=round(sum(monthly[:2])*(1+max(0,length-(current-month).total_seconds())/monthly[2]))
        last_summary=dict(today=totals(day),week=totals(week),month=monthly,days=days,hours=hours,quality=quality,
                          forecast=forecast,monthSeconds=int((current-month).total_seconds()),reports=reports,events=events[-60:][::-1],
                          failures=sum(not r[1] for r in raw),count=len(raw),incidents=len(events),
                          downtime=sum(e[1]-e[0] for e in events))
    summary_time=now()
    return last_summary

def health(widget=False):
    with db() as c:
        samples=list(c.execute('select s.t,ping,gw,q.loss,q.target from samples s left join quality q on s.t=q.t where s.t>=? order by s.t',(now()-300,)))
    jit=[abs(a[1]-b[1]) for a,b in zip(samples,samples[1:]) if None not in (a[1],b[1]) and a[4]==b[4] and b[0]-a[0]<28]
    med=lambda a:round(median(a),1) if a else None
    loss=[s[3] for s in samples if s[3]!=None]
    if widget:
        trend=','.join(str(s[0])+':'+str(s[1] if s[1] is not None else -1) for s in samples)
        return '|'.join([str(round(mean(jit),1)) if jit else '-',str(round(mean(loss)*100,1)) if loss else '-',trend])
    return dict(ping=med([s[1] for s in samples if s[1]!=None]),gw=med([s[2] for s in samples if s[2]!=None]),
                jitter=round(mean(jit),1) if jit else None,loss=round(mean(loss)*100,2) if loss else None,checks=len(loss))
def delta(a,b):
    if a==None or b==None:return None
    if a>b:
        if a>3900000000 and b<390000000:return 2**32+b-a
        return None
    return b-a
bad=slow=0
def measure(t,last,cur,dt,gap,link,online,ping,target,gw):
    global bad,slow
    valid=1<=dt<=28 and 1<=gap<=28 and abs(dt-gap)<4 and link
    def step(k):return delta(last.get(k),cur.get(k)) if valid else None
    rx,tx=step('Received'),step('Sent')
    if rx is None or tx is None or max(rx,tx)>dt*14000000:rx=tx=None
    def pps(key):
        n=step(key)
        return round(n/dt,1) if n!=None and n/dt<200000 else None
    sent,received=pps('packetsSent'),pps('packetsReceived')
    with db() as c:
        c.execute('insert or replace into quality values(?,?,?,?,?,?,?,?,?)',(t,dt if rx!=None else None,rx,tx,sent,received,target,int(not online),link))
        if t%600<11:
            c.execute('delete from quality where t<?',(t-45*86400,))
            c.execute('delete from alerts where t<?',(t-90*86400,))
            c.execute('delete from presence where ended<?',(t-90*86400,))
            c.execute('delete from device_rates where t<?',(t-7*86400,))
    if gap>28:bad=slow=0
    if online and bad>=2:notify('Network','Internet restored.')
    bad=0 if online else bad+1
    if bad==2:notify('Network','Internet checks failed twice. '+('The router is reachable.' if gw!=None else 'Check the local connection.'))
    slow=slow+1 if ping!=None and ping>prefs['warnPing'] else 0
    if slow==3:notify('Network','High latency on three consecutive checks.')
    if prefs['cap']>0:
        used=sum(summary()['month'][:2])
        month=datetime.now().strftime('%Y-%m')
        key=[month,prefs['cap'],prefs['limit']]
        if used>=prefs['cap']*1e9*prefs['limit']/100 and read('capalert',None)!=key:
            notify('Usage','Recorded traffic reached '+str(prefs['limit'])+'% of the monthly limit.');save('capalert',key)
    return dict(ppsIn=received,ppsOut=sent,physical=cur.get('physical'),wanError=cur.get('wanError'))

def device(mac,ip,source,name='',total=None,bps=None):
    mac=mac.upper().replace(':','-')
    if not re.fullmatch(r'(?:[0-9A-F]{2}-){5}[0-9A-F]{2}',mac) or int(mac[:2],16)%2 or mac=='00-00-00-00-00-00':return
    if ip and (not re.fullmatch(r'192\.168\.1\.\d{1,3}',ip) or int(ip.split('.')[-1]) not in range(1,255)):return
    fixed={profile_config.ROUTER_MAC:('TP-Link TL-WR840N','router')} if profile_config.ROUTER_MAC else {}
    if profile_config.PRINTER_IP and ip==profile_config.PRINTER_IP:fixed[mac]=('HP LaserJet M125nw','printer')
    if source=='This PC':fixed[mac]=('This computer','laptop')
    label,icon=fixed.get(mac,(str(name)[:48] or 'New device','desk'))
    t=now()
    with S,db() as c:
        old=c.execute('select * from devices where id=?',(mac,)).fetchone()
        if not old:c.execute('insert into devices values(?,?,?,?,?,?,?,?,?,?,?,?)',(mac,ip,label,'',icon,int(mac in fixed),t,t,source,total,bps,t if total!=None else 0))
        else:
            src=source
            if (source in ('Lease','Traffic') and old[8] not in ('Lease','Traffic') and t-old[7]<80):
                src=old[8]; stamp=old[7]
            else:stamp=t
            c.execute('update devices set ip=?,name=?,last=?,src=? where id=?',(ip or old[1],label if name or mac in fixed else old[2],stamp,src,mac))
            if total!=None:c.execute('update devices set traffic=?,bps=?,updated=? where id=?',(total,bps,t,mac))
        if total!=None and bps!=None:
            c.execute('insert or replace into device_rates values(?,?,?,?)',(mac,t//30*30,bps,total))
        recent=c.execute('select started,ended from presence where id=? and source=? order by started desc limit 1',(mac,source)).fetchone()
        if not recent or t-recent[1]>100:c.execute('insert or ignore into presence values(?,?,?,?)',(mac,t,t,source))
        else:c.execute('update presence set ended=? where id=? and started=?',(t,mac,recent[0]))
    if not old and mac not in fixed:notify('Device','New device observed on home network. '+(ip or mac))
def auto_mode():
    if '--preview' in sys.argv or not (DATA/'router-login.dpapi').exists():return 'Off'
    return 'Needs attention' if (DATA/'router-login.pending').exists() else 'On'
def observe(state,stop):
    while not stop.is_set():
        try:
            if paused.is_set():stop.wait(1);continue
            ip=state.get('ip')
            if state.get('home') and ip:
                index,own,_=m.native.interface()
                visible=m.native.cached(index)
                if paused.is_set() or stop.is_set():continue
                if own:device(own,ip,'This PC')
                for address,(mac,reachable) in visible.items():
                    if reachable:device(mac,address,'Windows')
            elif app and app.poll()==None:bridge('close')
        except Exception:pass
        stop.wait(25 if state.get('home') else 4)
bridgeState='Closed'
suppressed=False
def auto_router(state,stop):
    global suppressed
    retry=0
    while not stop.wait(3):
        try:
            if paused.is_set() or boot:
                retry=0
                continue
            home=state.get('home') and state.get('reporting') and now()-state.get('t',0)<30
            active=app is not None and app.poll() is None
            if not state.get('home'):retry=0
            if active and not m.home_link(m.local_ip(),m.wifi().get('home')):
                bridge('close')
            elif home and not active and not suppressed and auto_mode()=='On' and time.monotonic()>retry:
                retry=time.monotonic()+120
                bridge('background')
        except (OSError,ValueError):pass
def reader(proc):
    global bridgeState
    previous=None;written=0
    try:
        for line in proc.stdout:
            try:
                payload=json.loads(line)
                if app!=proc:break
                if paused.is_set():continue
                bridgeState=payload['state']
                typ=payload.get('type')
                if typ not in ('leases','wireless','statistics'):continue
                if line==previous and time.monotonic()-written<8:continue
                previous=line;written=time.monotonic()
                source={'leases':'Lease','wireless':'Wi-Fi','statistics':'Traffic'}[typ]
                for r in payload['rows'][:256]:
                    device(r['mac'],r.get('ip',''),source,r.get('name',''),r.get('total'),r.get('bps'))
                if typ=='statistics':stats['enabled']=bool(payload.get('enabled'))
                stats[typ]=now()
                save('routerTables',stats)
            except Exception:continue
    finally:
        if app==proc:bridgeState='Closed'
def bridge(action):
    global app,bridgeState,suppressed
    if action not in {'close','status','sync','guest','limits','wireless','statistics','leases','reserve','led','reboot','access','logs','configure','background','hide','disconnect'}:raise ValueError()
    if action=='disconnect':
        suppressed=True
        action='close'
    elif action in ('configure','sync'):suppressed=False
    if boot:raise ValueError('Sign in to Windows first.')
    if action!='close' and not m.home_link(m.local_ip(),m.wifi().get('home')):raise ValueError('Join your home network first.')
    with S:
        if action=='background' and (suppressed or paused.is_set() or auto_mode()!='On' or (app and app.poll()==None)):return {'ok':False}
        if app and app.poll()==None:
            app.stdin.write(action+'\n');app.stdin.flush()
        elif action not in ('close','hide'):
            bridgeState='Opening'
            app=subprocess.Popen([str(BASE/'router'/'RouterWindow.exe'),action],cwd=BASE/'router',stdin=subprocess.PIPE,stdout=subprocess.PIPE,encoding='utf-8-sig',errors='replace',creationflags=0x08000000)
            threading.Thread(target=reader,args=(app,),daemon=True).start()
    return {'ok':True}
speed={'stage':'Idle'}
def test_speed():
    import http.client
    global speed
    result={'stage':'Latency','t':now()}
    speed=result
    headers={'User-Agent':'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36',
             'Origin':'https://speed.cloudflare.com','Referer':'https://speed.cloudflare.com/','Accept-Encoding':'identity','Cache-Control':'no-cache','Content-Type':'application/octet-stream'}
    conn=http.client.HTTPSConnection('speed.cloudflare.com',timeout=14)
    def transfer(size,upload=False):
        data=os.urandom(size) if upload else None
        start=time.monotonic()
        conn.request('POST' if upload else 'GET','/__up' if upload else '/__down?bytes='+str(size),data,headers)
        r=conn.getresponse()
        if r.status!=200:raise ValueError()
        received=r.read(size+4096)
        if not upload and len(received)!=size:raise ValueError()
        return time.monotonic()-start
    try:
        transfer(1000)
        result['latency']=round(1000*median(transfer(1000) for i in range(3)))
        for key,size in [('down',4000000),('up',1500000)]:
            result['stage']='Download' if key=='down' else 'Upload'
            dt=transfer(size,key=='up')
            result[key]=round(8*size/1e6/dt,2)
        with db() as c:c.execute('insert into tests values(?,?,?,?)',(now(),result['down'],result['up'],result['latency']))
        result['stage']='Complete'
    except Exception:result['stage']='Failed'
    finally:conn.close()
def action(payload):
    global prefs,speed
    op=payload.get('op')
    if paused.is_set() and op in ('test','router','modem'):raise ValueError('Resume monitoring first.')
    if op=='modem':
        import modems
        return modems.command(payload.get('page'))
    if op=='settings':
        p={k:payload[k] for k in defaults}
        if not all(type(p[k])==bool for k in ['alerts','outage','unknown','printer']):raise ValueError()
        if not all(type(p[k]) in [int,float] for k in ['cap','limit','warnPing']):raise ValueError()
        if not (0<=p['cap']<=1e6 and 1<=p['limit']<=100 and 5<=p['warnPing']<=5000):raise ValueError()
        save('prefs',p);prefs=p
    elif op=='edit':
        if payload['icon'] not in ['laptop','phone','tv','desk','router','printer','other']:raise ValueError()
        with db() as c:c.execute('update devices set alias=?,icon=?,known=? where id=?',(str(payload['alias']).strip()[:40],payload['icon'],int(bool(payload['known'])),payload['id']))
    elif op=='seen':
        with db() as c:c.execute('update alerts set seen=1')
    elif op=='test':
        with S:
            if now()-speed.get('t',0)<45 or speed['stage'] not in ('Idle','Complete','Failed'):raise ValueError('Wait 45 seconds between speed tests.')
            speed={'stage':'Starting','t':now()}
            threading.Thread(target=test_speed,daemon=True).start()
    elif op=='router':
        if payload['page'] in ('background','close'):raise ValueError()
        return bridge(payload['page'])
    else: raise ValueError()
    return {'ok':True}
def startup():
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER,r'Software\Microsoft\Windows\CurrentVersion\Run') as key:
            ok='linkgauge.exe' in winreg.QueryValueEx(key,'LinkGauge')[0].lower()
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER,r'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run') as key:
                if winreg.QueryValueEx(key,'LinkGauge')[0][0] in (3,7):ok=False
        except (OSError,IndexError):pass
    except OSError:ok=False
    return {'boot':boot,'login':ok,'session':'Boot' if boot else 'Desktop'}
def view():
    return dict(v=3,paused=paused.is_set(),summary=summary(),health=health(),devices=rows('select * from devices order by last desc limit 256'),
        presence=rows('select * from presence order by ended desc limit 300'),alerts=rows('select rowid,* from alerts order by rowid desc limit 100'),
        rates=rows('select id,t/300*300 as bucket,round(avg(rate)) as bps from device_rates where t>=? group by id,bucket order by bucket',(now()-7200,)),
        tests=rows('select * from tests order by t desc limit 15'),test=speed,settings=prefs,bridge=bridgeState,routerTables=stats,startup=startup(),autoRouter=auto_mode())
