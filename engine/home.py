"""Local read-only server. Run with Python 3.12."""
import collections, csv, io, secrets, threading, sqlite3, sys, webbrowser
from pathlib import Path
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
import monitor as m
import gateway as g, modems, quality
import insights as x
import time, json, os, re, socket, base64

ROOT=Path(__file__).resolve().parent
DATA=x.DATA
DATA.mkdir(exist_ok=True,parents=True)
DB=DATA/'measurements.sqlite'
PORT=8877 if '--preview' in sys.argv else 8875
BASE=f'http://127.0.0.1:{PORT}'
state={}
stop=threading.Event()
widget_visible=threading.Event()
mobile='--phone' in sys.argv
access=secrets.token_urlsafe(24)
phone_ip=m.local_ip()
lock=threading.Lock()

def db():
    return sqlite3.connect(DB,timeout=5)
def init():
    with db() as c:
        c.execute('CREATE TABLE IF NOT EXISTS samples(t INTEGER PRIMARY KEY, online INTEGER, ping INTEGER, gw INTEGER, down REAL, up REAL, signal INTEGER)')
        c.execute('CREATE TABLE IF NOT EXISTS info(k TEXT PRIMARY KEY, payload TEXT)')
        p=c.execute('SELECT payload FROM info WHERE k="printer"').fetchone()
        if p: state['printer']={**json.loads(p[0]),'status':'Checking'}
def printer():
    result={'status':'No response'}
    try:
        page=m.getpage()
        if 'M125nw' not in page: return {'status':'Identity mismatch'}
        status=re.search(r'itemLargeFont["\'][^>]*>([^<]+)',page,re.I)
        result={'status':m.clean(status[1])[:55] if status else 'Reachable','seen':int(time.time())}
        try:
            config=m.clean(m.getpage('/SSI/info_configuration.htm'))
            result['pages']=m.number(r'Total Impressions:\s*([\d]+)',config)
            result['toner']=m.number(r'(?:Black(?: Cartridge)?|Toner|Remaining)[^%]{0,28}?\b(\d{1,3})\s*%',m.clean(page)+' '+config)
        except Exception: pass
    except Exception: pass
    return result

def printer_loop():
    while not stop.is_set():
        if x.paused.is_set():stop.wait(1);continue
        if state.get('home') and m.PRINTER:
            generation=x.epoch
            p=printer()
            if generation!=x.epoch or stop.is_set():continue
            if p.get('seen'):
                with db() as c:c.execute('INSERT OR REPLACE INTO info VALUES (?,?)',('printer',json.dumps(p)))
            else: p={**state.get('printer',{}),**p}
            old=state.get('printer',{})
            if p.get('toner') is not None and p['toner']<=15 and (old.get('toner') is None or old['toner']>15):
                x.notify('Printer','HP toner is at '+str(p['toner'])+'%.')
            if old.get('status')=='Ready' and p.get('status')=='No response':
                x.notify('Printer','Printer stopped responding. It may be switched off.')
            state['printer']=p
        stop.wait(40 if state.get('home') else 3)

def rate(prev,cur,dt):
    if prev is None or cur is None or not 1<=dt<=28:return None
    diff=cur-prev
    if diff<0 and 4000000000<prev<2**32 and cur<300000000:diff+=2**32
    return round(diff*8/1e6/dt,5) if 0<=diff<=dt*1250000000 else None

class LiveRates:
    """Keep short-window rates separate from the ten-second usage history."""
    def __init__(self):
        self.previous={}
        self.stamp=0
        self.network=None
    def update(self,counts,stamp,network):
        dt=stamp-self.stamp
        valid=network and self.network==network and 1<=dt<=5
        values=[rate(self.previous.get(k),counts.get(k),dt) if valid else None
                for k in ('Received','Sent')]
        self.previous=counts
        self.stamp=stamp
        self.network=network
        return values
    def publish(self,counts,stamp,network):
        down,up=self.update(counts,stamp,network)
        if not widget_visible.is_set() or x.paused.is_set() or stop.is_set():return
        state['widgetRate']={'at':int(time.time()),'down':down,'up':up,'scope':network[0] if network else 'none'}
        print('speed|'+str(down if down is not None else '-')+'|'+str(up if up is not None else '-')+'|'+(network[0] if network else 'none'),flush=True)

recent=collections.deque(maxlen=8640)
series_lock=threading.Lock()

current={}
telemetry=None
def internet_loop():
    global current
    checks=quality.Checks()
    series=quality.Window()
    previous=None
    last_recorded=None
    last_sample=0
    count=0
    while not stop.is_set():
        if x.paused.is_set():
            stop.wait(.4)
            continue
        generation=x.epoch
        started=time.monotonic()
        try:
            path=(generation,quality.route())
            change=path!=previous
            if change:checks.reset()
            ms,method,target=checks.read()
            if stop.is_set() or x.paused.is_set() or generation!=x.epoch:continue
            if path[1]!=quality.route():
                checks.reset()
                stop.wait(.3)
                continue
            t=int(time.time())
            result,message=series.add(path,t,ms,method,target)
            # Publish before touching any router or history state.
            current=result
            print(message,flush=True)
            previous=path
        except Exception as exc:
            (DATA/'quality-error.txt').write_text(type(exc).__name__,encoding='utf8')
            stop.wait(2)
            continue
        try:
            snapshot=telemetry
            valid=bool(snapshot and snapshot['path']==path and 0<=t-snapshot['t']<=22)
            snap=snapshot if valid else {}
            fresh=valid and snapshot is not last_recorded
            keep=fresh and snap['keep']
            prior=last_recorded or {}
            comparable=keep and prior.get('keep') and snap['identity']==prior['identity'] and prior['path']==path
            dt=snap['stamp']-prior['stamp'] if comparable else 0
            gap=snap['t']-prior['t'] if comparable else (999 if change else t-last_sample)
            data=x.measure(t,prior['cur'] if comparable else {},snap['cur'] if keep else {},
                           dt,gap,snap.get('link'),
                           ms is not None,ms,target,snap.get('gw'))
            last_sample=t
            if fresh:last_recorded=snapshot
            if keep:state.update(data)
            with db() as c:
                c.execute('INSERT OR REPLACE INTO samples VALUES(?,?,?,?,?,?,?)',
                    (t,ms is not None,ms,snap.get('gw'),snap['down'] if keep else None,
                    snap['up'] if keep else None,snap.get('signal')))
                if count%60==0:c.execute('DELETE FROM samples WHERE t<?',(t-86400*45,))
            if fresh and not keep:
                with series_lock:recent.append((t,(snap['down'],snap['up'])))
            count+=1
        except Exception as exc:
            (DATA/'history-error.txt').write_text(type(exc).__name__,encoding='utf8')
        while generation==x.epoch and time.monotonic()-started<10:
            if stop.wait(min(1.5,max(.01,10-time.monotonic()+started))):return
            if quality.route()!=path[1]:break


def measure():
    global telemetry
    live=LiveRates()
    dev={};last={};last_t=check=n=wall=0
    ident=source=None
    totals=[0,0,0]
    while not stop.is_set():
        if x.paused.is_set():
            ident=None;stop.wait(.5);continue
        generation=x.epoch
        start=time.monotonic()
        try:
            path=(generation,quality.route())
            net=g.who()
            addr=net.get('ip')
            link=net.get('link')
            home=net.get('home',False)
            changed=net!=ident
            if changed:
                telemetry=None
                ident=net
                check=0;dev={};source=None;live=LiveRates()
                modems.set_network(net,{})
                state.update(home=False,reporting=False,scope='none',down=None,up=None,sessionTotals=[0,0,0])
                state.pop('widgetRate',None)
                with series_lock:recent.clear()
                if not home and x.app and x.app.poll() is None:x.bridge('close')
            if net and start>=check:
                profile,dev=g.detect(net)
                if net!=g.who() or generation!=x.epoch:
                    ident=None;continue
                modems.set_network(net,profile)
                check=start+(60 if not dev and (home or profile.get('kind') in ('generic','archer-c20')) else 600)
            info=m.wifi() if link=='Wi-Fi' else {}
            info.pop('home',None)
            now=int(time.time())
            gw_task=m.POOL.submit(m.ping,net['gateway']) if net else None
            cur=m.counters(dev) if dev else {}
            wan={k:cur.get(k) for k in ('wan','physical','wanError')}
            reporting='Received' in cur and 'Sent' in cur
            if not reporting and net:
                if dev:dev={};check=start+120
                cur=g.local_counts(net['index'])
            scope='wan' if reporting else 'laptop' if cur else 'none'
            network=(scope,generation)
            if source!=network or changed:
                source=network;last={};wall=last_t=0;totals=[0,0,0]
                with series_lock:recent.clear()
            stamp=time.monotonic()
            gw=gw_task.result() if gw_task else None
            if generation!=x.epoch or stop.is_set() or net!=g.who():
                ident=None;continue
            signal=m.number(r'^\s*(\d{1,3})\s*%?\s*$',info.get('signal',''))
            if signal is not None and signal>100:signal=None
            if widget_visible.is_set():
                encoded=base64.b64encode(info.get('ssid','').encode('utf-8')).decode('ascii')
                print('network|'+(link or '')+'|'+encoded+'|'+(str(signal) if signal is not None else '-'),flush=True)
            live.publish(cur,stamp,network)
            dt=stamp-last_t
            keys=('Received','Sent')
            down,up=[rate(last.get(k),cur.get(k),dt) if abs(now-wall-dt)<4 else None for k in keys]
            if down is not None and up is not None:
                for i,k in enumerate(keys):totals[i]+=(cur[k]-last[k])%2**64 if cur[k]>=last[k] else (cur[k]-last[k])%2**32
                totals[2]+=dt
            keep=home and reporting
            data={} if keep else dict(ppsIn=None,ppsOut=None,**wan)
            telemetry=dict(path=path,t=now,cur=cur,stamp=stamp,keep=keep,gw=gw,signal=signal,
                           link=link,down=down,up=up,source=network,identity=ident)
            if not keep and down is not None:
                for k,field in [('packetsReceived','ppsIn'),('packetsSent','ppsOut')]:
                    if k in cur and k in last and cur[k]>=last[k]:data[field]=round((cur[k]-last[k])/dt,1)
            wall=now
            state.update(data)
            state.update(t=now,gw=gw,wan=wan['wan'],down=down,up=up,link=link,
                         wifi=info,signal=signal,ip=addr,home=home,reporting=reporting,error=False,scope=scope,sessionTotals=totals.copy())
            last,last_t=cur,stamp
            if net:
                for offset in (2,4,6,8):
                    delay=start+offset-time.monotonic()
                    if delay<=0:continue
                    if stop.wait(delay) or generation!=x.epoch or x.paused.is_set():break
                    if not widget_visible.is_set():continue
                    if net!=g.who():
                        live.publish({},time.monotonic(),None)
                        modems.close();ident=None
                        break
                    snap=m.byte_counts(dev) if reporting else g.local_counts(net['index'])
                    if generation!=x.epoch:break
                    live.publish(snap,time.monotonic(),network)
                    if not snap:break
        except Exception as exc:
            ident=None
            modems.close()
            (DATA/'monitor-error.txt').write_text(type(exc).__name__+' '+str(exc)[:120],encoding='utf8')
            telemetry=None
            state.update(error=True,home=False,reporting=False,scope='none',gw=None,up=None,down=None,link=None)
        if generation==x.epoch and ident is not None:stop.wait(max(.1,10-time.monotonic()+start))
        elif ident is None:stop.wait(1)

def dashboard():
    result={**state,**x.view(),'modem':modems.view(),'printerIp':m.PRINTER}
    if not m.PRINTER: result.pop('printer',None)
    live=current
    result['routerError']=result.pop('error',False)
    result['error']=False
    result['routerAt']=result.pop('t',None)
    if live:
        result.update(live)
        result['health']=dict(live['health'],gw=x.health()['gw'])
    rows=records(86400)
    if not result.get('home'):
        result.update(devices=[],presence=[],rates=[],routerTables={})
    if not (result.get('home') and result.get('reporting')):
        with series_lock:samples=dict(recent)
        rows=[(*r[:4],*samples.get(r[0],(None,None)),r[6]) for r in rows]
    result['history']=rows
    return result


def records(span):
    with db() as c:
        return c.execute('SELECT * FROM samples WHERE t>=? ORDER BY t',(int(time.time())-span,)).fetchall()

class Server(ThreadingHTTPServer):
    daemon_threads=True
    allow_reuse_address=False
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*a):pass
    def allowed(self):
        addr,port=self.server.server_address
        return self.headers.get('Host')==f'{addr}:{port}' and self.headers.get('Sec-Fetch-Site') not in ('cross-site','same-site')
    def send(self,b,mime,code=200):
        self.send_response(code)
        self.send_header('Content-Type',mime+'; charset=utf-8')
        self.send_header('Content-Length',str(len(b)))
        self.send_header('Cache-Control','no-store')
        scripts="script-src 'self' blob:; " if mobile else ""
        self.send_header('Content-Security-Policy',scripts+"default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")
        self.send_header('X-Content-Type-Options','nosniff')
        self.send_header('Referrer-Policy','no-referrer')
        self.end_headers()
        try:self.wfile.write(b)
        except OSError:pass
    def do_GET(self):
        path=self.path.split('?')[0]
        if not self.allowed():return self.send(b'Open the dashboard directly.','text/plain',403)
        if path in ['/','/app.js','/style.css','/logo.svg']:
            file='index.html' if path=='/' else path[1:]
            return self.send((ROOT/file).read_bytes(),{'html':'text/html','css':'text/css','js':'text/javascript','svg':'image/svg+xml'}[file.split('.')[-1]])
        if self.server.server_address[0]!='127.0.0.1' and not secrets.compare_digest(self.headers.get('Authorization',''),'Bearer '+access):
            return self.send(b'Use the link shown on your laptop.','text/plain',403)
        if path=='/mode':return self.send(b'boot' if x.boot else b'desktop','text/plain')
        if path=='/api':
            return self.send(json.dumps(dashboard(),separators=(',',':')).encode(),'application/json')
        if path=='/history.csv':
            f=io.StringIO()
            w=csv.writer(f)
            w.writerow(['Local time','Internet reachable','Internet latency (ms)','Router ping (ms)','TP-Link download (Mbps)','TP-Link upload (Mbps)','Wi-Fi (%)'])
            for row in records(7*86400): w.writerow([time.strftime('%Y-%m-%d %H:%M:%S',time.localtime(row[0])),*row[1:]])
            return self.send(f.getvalue().encode(),'text/csv')
        self.send(b'Not found','text/plain',404)
    def do_POST(self):
        if self.path not in ('/stop','/action') or not self.allowed() or self.server.server_address[0]!='127.0.0.1' or self.headers.get('Origin')!=BASE or self.headers.get('X-LinkGauge')!=self.path[1:]:
            return self.send(b'Not allowed','text/plain',403)
        if self.path=='/action':
            if x.boot:return self.send(b'{"error":"Sign in to Windows to enable controls."}','application/json',403)
            try:
                size=int(self.headers.get('Content-Length',0))
                if not 0<size<4096:raise ValueError()
                result=x.action(json.loads(self.rfile.read(size)))
                return self.send(json.dumps(result).encode(),'application/json')
            except Exception as exc:
                return self.send(json.dumps({'error':str(exc)[:130] if type(exc)==ValueError and str(exc) else 'Unable to apply this action.'}).encode(),'application/json',400)
        self.send(b'Stopped','text/plain')
        stop.set()

def phone():
    if not m.home_link(phone_ip,m.wifi().get('home')):
        print('Join the home Wi-Fi before sharing.');return
    import urllib.request
    opener=urllib.request.build_opener(urllib.request.ProxyHandler({}))
    class Relay(Handler):
        def do_GET(self):
            if not self.allowed(): return self.send(b'Open the private link directly.','text/plain',403)
            if self.path=='/app.js':
                return self.send((ROOT/'pair.js').read_bytes(),'text/javascript')
            if self.path=='/api' or self.path.startswith('/api?') or self.path in ('/history.csv','/panel.js'):
                if not self.allowed() or not secrets.compare_digest(self.headers.get('Authorization',''),'Bearer '+access):
                    return self.send(b'Use your private link.','text/plain',403)
                if m.local_ip()!=phone_ip or not m.home_link(phone_ip,m.wifi().get('home')): stop.set();return
                if self.path=='/panel.js':return self.send((ROOT/'app.js').read_bytes(),'text/javascript')
                try:
                    with opener.open(BASE+self.path,timeout=5) as r:
                        return self.send(r.read(),r.headers.get_content_type())
                except Exception:return self.send(b'Monitor unavailable','text/plain',503)
            super().do_GET()
    with Server((phone_ip,8876),Relay) as srv:
        srv.timeout=1

        print(f'http://{phone_ip}:8876/#{access}')

        end=time.monotonic()+1800
        check=0
        while not stop.is_set() and time.monotonic()<end:
            if time.monotonic()>check:
                if m.local_ip()!=phone_ip or not m.home_link(phone_ip,m.wifi().get('home')):break
                check=time.monotonic()+10
            srv.handle_request()


def control():
    try:
        for line in sys.stdin:
            command=line.strip()
            if command=='exit':break
            if mobile:continue
            if command in ('widget-on','widget-off'):
                if command=='widget-on':widget_visible.set()
                else:
                    widget_visible.clear()
                    state.pop('widgetRate',None)
                continue
            if command=='forget':
                try:
                    x.bridge('disconnect')
                    if x.app and x.app.poll() is None:x.app.wait(timeout=6)
                    for name in ('router-login.dpapi','router-login.dpapi.new','router-login.pending'):
                        (DATA/name).unlink(missing_ok=True)
                    print('forgotten',flush=True)
                except Exception:print('forget-error',flush=True)
                continue
            if command=='pause':
                if x.speed.get('stage') not in ('Idle','Complete','Failed'):
                    print('busy',flush=True);continue
                x.paused.set();x.epoch+=1;modems.close()
                try:x.bridge('close')
                except OSError:pass
                print('paused',flush=True)
            elif command=='resume':
                x.paused.clear()
                print('running',flush=True)
    finally:stop.set()

if __name__=='__main__':
    if mobile:
        threading.Thread(target=control,daemon=True).start()
        phone()
    else:
        try:srv=Server(('127.0.0.1',PORT),Handler)
        except OSError:
            print('occupied',flush=True);sys.exit(1)
        with srv:
            init();x.init()
            for fn,args in [(internet_loop,()),(x.observe,(state,stop)),(x.auto_router,(state,stop)),(modems.auto_sync,(stop,)),(measure,()),(printer_loop,())]:
                threading.Thread(target=fn,args=args,daemon=True).start()
            print('ready',flush=True)
            threading.Thread(target=control,daemon=True).start()
            srv.timeout=.4
            while not stop.is_set():srv.handle_request()
        modems.close()
        try:x.bridge('close')
        except OSError:pass
        print('stopped',flush=True)
