"""Internet checks for any Windows route. No dependency on modem features."""
from collections import deque
from statistics import median, mean
from concurrent.futures import ThreadPoolExecutor, wait, FIRST_COMPLETED
import socket, time
import monitor as m

def route():
    # UDP connect chooses the OS source address without sending a datagram.
    for family,host in ((socket.AF_INET,'1.1.1.1'),(socket.AF_INET6,'2606:4700:4700::1111')):
        try:
            with socket.socket(family,socket.SOCK_DGRAM) as s:
                s.connect((host,443))
                address=s.getsockname()[0]
            if family==socket.AF_INET:
                import ctypes
                path=(ctypes.c_uint32*14)()
                if not m.native.api.GetBestRoute(m.native.addr(host),0,ctypes.byref(path)):
                    return (address,path[4],path[3])
            return (address,)
        except (OSError,AttributeError):continue
    return ()

def tcp(host):
    # Exclude DNS lookup from the measured TCP connect time. No HTTP body.
    try:
        until=time.monotonic()+2.8
        for family,kind,proto,_,addr in socket.getaddrinfo(host,443,type=socket.SOCK_STREAM):
            remaining=until-time.monotonic()
            if remaining<=0:break
            try:
                with socket.socket(family,kind,proto) as s:
                    s.settimeout(min(1.5,remaining))
                    start=time.perf_counter()
                    s.connect(addr)
                    return max(1,round((time.perf_counter()-start)*1000))
            except OSError:continue
    except OSError:pass
    return None

class Checks:
    # Bound wait time even when a resolver or native ping is slow. Do not
    # queue repeated requests to a target while the old one is outstanding.
    def __init__(self):
        self.pool=ThreadPoolExecutor(5,thread_name_prefix='Internet')
        self.jobs={}
        self.preferred=None
        self.retry=0
    def reset(self):
        self.preferred=None
        self.retry=0
    def submit(self,kind,host):
        key=kind,host
        prior=self.jobs.get(key)
        if prior and not prior.done():return None
        task=self.pool.submit(m.ping if kind=='ICMP' else tcp,host)
        self.jobs[key]=task
        return task
    def read(self):
        primary=('ICMP','1.1.1.1')
        first=self.preferred if self.preferred and time.monotonic()<self.retry else primary
        initial=self.submit(*first)
        if initial:
            try:ms=initial.result(timeout=1.95)
            except Exception:ms=None
            if ms is not None:return ms,*first
        choices=[primary,('ICMP','8.8.8.8'),('TCP','1.1.1.1'),('TCP','www.microsoft.com'),('TCP','www.cloudflare.com')]
        jobs={}
        deadline=time.monotonic()+3.6
        for key in choices:
            if key==first:continue
            f=self.submit(*key)
            if f:jobs[f]=key
        while jobs and time.monotonic()<deadline:
            done,_=wait(jobs,timeout=max(0,deadline-time.monotonic()),return_when=FIRST_COMPLETED)
            if not done:break
            for f in done:
                key=jobs.pop(f)
                try:ms=f.result()
                except Exception:continue
                if ms is not None:
                    self.preferred=key
                    self.retry=time.monotonic()+120
                    for rest in jobs:rest.cancel()
                    return ms,*key
        self.reset()
        return None,'Offline',None

class Window:
    def __init__(self):
        self.rows=deque(maxlen=32)
        self.identity=None
    def add(self,identity,stamp,ms,kind,target):
        rows=self.rows
        if self.identity!=identity or rows and not 0<stamp-rows[-1][0]<=30:
            rows.clear()
        self.identity=identity
        while rows and stamp-rows[0][0]>300:rows.popleft()
        rows.append((stamp,ms,kind,target))
        values=[row[1] for row in rows if row[1] is not None]
        diffs=[abs(a[1]-b[1]) for a,b in zip(rows,list(rows)[1:])
               if a[1] is not None and b[1] is not None and a[2:]==b[2:]]
        loss=round((len(rows)-len(values))*100/len(rows),2)
        jitter=round(mean(diffs),1) if diffs else None
        health=dict(ping=round(median(values),1) if values else None,
                    jitter=jitter,loss=loss,checks=len(rows))
        trend=','.join(str(r[0])+':'+str(r[1] if r[1] is not None else -1) for r in rows)
        fields=('metric',stamp,int(ms is not None),ms,jitter,loss,trend,kind)
        message='|'.join('-' if x is None else str(x) for x in fields)
        return dict(t=stamp,online=ms is not None,ping=ms,method=kind,target=target,health=health),message
