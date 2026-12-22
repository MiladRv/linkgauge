'use strict'
const $=s=>document.querySelector(s), view=$('#view'), now=()=>Date.now()/1000
const paths={
refresh:'M20 10a8 8 0 1 0-1.6 7M20 4v6h-6',
options:'M4 7h8m4 0h4M4 17h3m4 0h9M12 5h4v4h-4zM7 15h4v4H7z',
router:'M3 13h18v7H3zM6 13V9m12 4V9M7 16h1m3 0h.1M7 5q5-4 10 0M10 8q2-2 4 0',
printer:'M6 9V3h12v6M6 17H3V9h18v8h-3M6 14h12v7H6zM17 11.5h1',
laptop:'M4 5h16v12H4zM2 20h20',
phone:'M7 2h10v20H7zM11 19h2',
down:'M12 3v17m-7-7 7 7 7-7',up:'M12 21V4m-7 7 7-7 7 7',
wifi:'M2 8q10-9 20 0M5 12q7-7 14 0M8 16q4-4 8 0M12 20h.1',
external:'M6 18 18 6M7 6h11v11',desk:'M2 4h20v13H2zM12 17v4M8 21h8'}
const icon=(k,s=19)=>`<svg width="${s}" height="${s}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${paths[k]}"/></svg>`
const esc=x=>String(x??'—').replace(/[<>"'&]/g,c=>`&#${c.charCodeAt(0)};`)
const flag=(text,cls='ok')=>`<span class="flag ${cls}">${esc(text)}</span>`
const time=(t,seconds=true)=>new Date(t*1000).toLocaleTimeString('en-GB',{hour:'2-digit',minute:'2-digit',...(seconds?{second:'2-digit'}:{})})
const stamp=t=>new Date(t*1000).toLocaleString('en-GB',{month:'short',day:'numeric',hour:'2-digit',minute:'2-digit'})
const row=(k,v)=>`<div class="entry"><span>${k}</span><strong>${esc(v)}</strong></div>`
const tile=(k,name,sub)=>`<div class="name"><span class="tile">${icon(k,22)}</span><div><h3>${esc(name)}</h3><small>${esc(sub)}</small></div></div>`
const link=(address,label)=>`<a class="link" href="${address}" rel="noreferrer" target="_blank">${label}${icon('external',15)}</a>`
const topRow=(t,aside='')=>`<div class="row"><h2>${t}</h2>${aside}</div>`
const local=location.hostname==='127.0.0.1'
const native=local&&!!window.chrome?.webview
const desktopButton=(op,label,style='')=>native?btn('desktop:'+op,label,style):''
if(!local && location.hash.length>24){sessionStorage.setItem('key',location.hash.slice(1));history.replaceState(null,'','/')}
const headers=local?{}:{Authorization:'Bearer '+sessionStorage.getItem('key')}
let d={},range=300,tab,stopped=false,loading=false
const ms=n=>n==null?'—':n+' ms'
const fmt=n=>n==null?'—':n>0&&n<0.01?'<0.01':n.toFixed(2)
const lastDay=()=>d.history||[]
function segments(){return `<div class="segments">${[[300,'5m'],[3600,'1h'],[86400,'24h']].map(([n,k])=>`<button data-range="${n}" class="${range===n?'on':''}" aria-pressed="${range===n}">${k}</button>`).join('')}</div>`}
function rate(k,n,t,c){return `<div><div class="metric"><span class="${c}">${icon(k,16)}</span>${t}</div><div class="num">${esc(fmt(n))}<em>Mbps</em></div></div>`}
function graph(){return `<div class="chart"><canvas aria-label="${['history','health'].includes(tab)?'Internet latency':'Download and upload rates'} by time"></canvas><div class="tip" hidden></div></div>`}
function traffic(){
return `<article>${topRow(d.scope==='laptop'?'Adapter traffic':'Internet traffic',segments())}
<div class="stats">${rate('down',d.down,'Download','lime')}${rate('up',d.up,'Upload','blue')}</div>
${graph()}<div class="row split"><span>Internet latency <b>${ms(d.ping)}</b></span><span>Router ping <b>${ms(d.gw)}</b></span>${flag(sourceName(),d.reporting?'ok':'muted')}</div></article>`}
function signal(){
let v=d.signal,w=d.wifi||{}
let marks=Array.from({length:50},(_,i)=>`<path d="M95 13v10" transform="rotate(${-141+i*282/49} 95 92)" stroke="${i*2<v?'#b9f574':'#303a40'}" stroke-linecap="round" stroke-width="3.6"/>`).join('')
return `<article>${topRow('Wi-Fi signal',`<span class="lime">${icon('wifi',22)}</span>`)}
<div class="ring"><svg viewBox="0 0 190 175" aria-hidden="true">${marks}</svg><div><b>${v==null?'—':v+'%'}</b><small>${v==null?'Unavailable':v>=80?'Excellent':v>=60?'Good':v>=40?'Fair':'Weak'}</small></div></div>
${row('Network',w.ssid)}${row('Band & channel',w.channel?(w.band||'Wi-Fi')+' · Ch '+w.channel:null)}${row('Link rate',w['receive rate (mbps)']?w['receive rate (mbps)']+' Mbps':null)}</article>`}
function device(k,name,sub,ip,state,cls='ok'){return `<div class="entry device">${tile(k,name,sub)}<span class="ip">${ip}</span>${flag(state,cls)}</div>`}
function printer(){
if(!d.printerIp)return `<article>${topRow('Printer')}<p>Optional HP LaserJet M125nw monitoring is off. See the README for router.txt and printer.txt setup.</p></article>`
let p=d.printer||{},status=!d.home?'TP-Link offline':p.status||'Checking'
let ok=d.home&&p.seen&&now()-p.seen<100&&!['No response','Checking','Identity mismatch'].includes(status)
return `<article>${topRow('Printer',flag(status,ok?'ok':'warn'))}
<div class="printer">${tile('printer','HP LaserJet Pro MFP M125nw',d.printerIp)}</div>
<div class="values"><div><small>Pages printed</small><b>${p.pages==null?'—':p.pages.toLocaleString('en-US')}</b></div><div><small>Black toner</small><b>${p.toner!=null?esc(p.toner)+'%':'—'}</b></div></div>
<p>${p.pages!=null?'Page count read '+stamp(p.seen):'Waiting for a reading.'} ${!ok?'Live data unavailable. Check printer power and Wi-Fi.':p.toner==null?'Toner level not reported.':''}</p>
</article>`}
function machines(detail=false){
 if(!d.home)return modemCard()
return `<article>${topRow('Home network',detail?'':`<a class="more" href="#devices">View devices →</a>`)}
${device('router','TP-Link TL-WR840N','Home router','192.168.1.1',d.reporting||d.gw!=null?'Online':'No response',d.reporting||d.gw!=null?'ok':'warn')}
${device('laptop','This computer',d.link?d.link+' · This PC':'This PC',d.ip||'—',d.home?'Connected':'Away',d.home?'ok':'warn')}
${device('wifi','Internet',d.ping!=null?(d.method||'ICMP')+' via '+d.target:'Connection check',ms(d.ping),d.online?'Online':'Unreachable',d.online?'ok':'bad')}
${detail?row('Wireless standard',d.wifi?.['radio type'])+row('Authentication',d.wifi?.authentication):''}
</article>`}
function plot(){
const canvas=view.querySelector('canvas')
if(!canvas||!d.t)return
let h=lastDay().filter(r=>r[0]>=d.t-range)
if(!h.length)return
let ctx=canvas.getContext('2d'),w=canvas.clientWidth,H=canvas.clientHeight,scale=devicePixelRatio||1
canvas.width=w*scale;canvas.height=H*scale;ctx.scale(scale,scale)
let l=44,r=w-6,b=H-24,t=9
let keys=['history','health'].includes(tab)?[2,3]:[4,5],max=Math.max(.01,...h.flatMap(row=>keys.map(k=>row[k]||0)))
let level=10**Math.floor(Math.log10(max)),roof=level*([1,1.5,2,3,4,5,6,8,10].find(n=>n*level>=max)||10)
let start=Math.min(h[0][0],d.t-30),end=d.t,x=n=>l+(r-l)*(n-start)/(end-start),y=n=>b-(b-t)*n/roof
ctx.font='11px Segoe UI';ctx.textBaseline='middle'
for(let i=0;i<5;i++){
 let n=roof*i/4
 ctx.fillStyle='#97a7b3';ctx.textAlign='right';ctx.fillText(String(+n.toPrecision(3)),l-9,y(n))
 ctx.strokeStyle='#30383e';ctx.setLineDash([3,5]);ctx.beginPath();ctx.moveTo(l,y(n));ctx.lineTo(r,y(n));ctx.stroke()
}
let steps=w<450?3:5
for(let i=0;i<=steps;i++){
 let at=start+i*(end-start)/steps
 ctx.textAlign=i===steps?'right':i===0?'left':'center';ctx.fillText(i===steps?'Now':time(at,end-start<300),x(at),H-6)
}
ctx.setLineDash([])
for(let k of keys){
 let color=k===keys[0]?'#b9f574':'#77b6ff',points=[]
 let fill=ctx.createLinearGradient(0,t,0,b);fill.addColorStop(0,color+'40');fill.addColorStop(1,color+'00')
 function draw(){
  if(!points.length)return
  ctx.beginPath();points.forEach(([a,b])=>ctx.lineTo(a,b))
  ctx.strokeStyle=color;ctx.lineWidth=1.85;ctx.lineJoin='round';ctx.stroke()
  let [a,z]=points.at(-1)
  ctx.lineTo(a,b);ctx.lineTo(points[0][0],b);ctx.closePath();ctx.fillStyle=fill;ctx.fill()
  ctx.beginPath();ctx.arc(a,z,3,0,Math.PI*2);ctx.fillStyle=color;ctx.fill();points=[]
 }
 h.forEach((v,i)=>{if(v[k]==null||i&&v[0]-h[i-1][0]>28)draw();if(v[k]!=null)points.push([x(v[0]),y(v[k])])});draw()
}
const tip=view.querySelector('.tip')
canvas.onpointermove=e=>{
 const at=start+(end-start)*(e.offsetX-l)/(r-l),a=h.reduce((best,n)=>Math.abs(n[0]-at)<Math.abs(best[0]-at)?n:best)
 tip.hidden=false;tip.style.left=Math.max(0,Math.min(w-165,e.offsetX+12))+'px'
 tip.innerHTML=`${time(a[0])}<br>${['history','health'].includes(tab)?`Internet ${ms(a[2])}<br>Router ${ms(a[3])}`:`↓ ${esc(fmt(a[4]))} Mbps<br>↑ ${esc(fmt(a[5]))} Mbps`}`
}
canvas.onpointerleave=()=>tip.hidden=true
}
function notice(msg=''){$('#notice').textContent=msg;$('#notice').hidden=!msg}

const titles={overview:'Overview',devices:'Devices',usage:'Data Usage',health:'Network Health',speed:'Speed Test',router:'Router',printer:'Printer',history:'History',reports:'Reports',alerts:'Alerts',settings:'Settings'}
Object.assign(paths,{overview:'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',devices:'M10 15H3V4h15v3M6 19h4m4-9h7v11h-7z',usage:'M4 20v-6m5 6V7m5 13V4m5 16v-9',health:'M2 12h5l3-9 4 18 3-9h5',speed:'M4 18a10 10 0 1 1 16 0M12 14l5-6M11 14a1 1 0 1 0 2 0a1 1 0 1 0-2 0',history:'M3 11a9 9 0 1 1 2 7M3 5v6h6M12 7v5l3 2',reports:'M5 2h10l4 4v16H5zM9 10h6m-6 4h6m-6 4h4',alerts:'M5 10a7 7 0 0 1 14 0v5l2 3H3l2-3zM10 21h4',settings:paths.options,tv:'M2 5h20v14H2zM9 22h6',other:'M4 4h16v16H4z',globe:'M2 12a10 10 0 1 1 20 0a10 10 0 1 1-20 0M2 12h20M12 2q-9 10 0 20q9-10 0-20'})
$('nav').innerHTML=Object.entries(titles).map(([k,v],i)=>([0,5,7].includes(i)?`<div class="group">${i===0?'Monitor':i===5?'Hardware':'Activity'}</div>`:'')+`<a href="#${k}">${icon(k,18)}${v}</a>`).join('')
$('#refresh').innerHTML=icon('refresh');$('#bell').innerHTML=icon('alerts')
const bytes=n=>n==null?'—':n>=1e9?(n/1e9).toFixed(2)+' GB':n>=1e6?(n/1e6).toFixed(1)+' MB':n>=1e3?Math.round(n/1e3)+' KB':n+' B'
const pct=n=>n==null?'—':n+'%'
const dur=n=>n>=3600?`${Math.floor(n/3600)}h ${Math.floor(n%3600/60)}m`:n>=60?`${Math.floor(n/60)}m ${Math.round(n%60)}s`:Math.round(n)+'s'
const total=a=>a[2]?bytes(a[0]+a[1]):'—'
const cards=items=>`<div class="cells full">${items.map(([i,k,v,s,c=''])=>`<article><div class="metric"><span class="${c||'blue'}">${icon(i,17)}</span>${k}</div><h3 class="${c}">${esc(v)}</h3><small>${esc(s)}</small></article>`).join('')}</div>`
const more=(k,t)=>`<a class="more" href="#${k}">${t} →</a>`
const btn=(k,t,c='')=>local?`<button class="btn ${c}" data-op="${k}">${t}</button>`:''
const table=(heads,lines,empty='No measurements yet.')=>lines.length?`<div class="scroller"><table><thead><tr>${heads.map(s=>`<th>${s}</th>`).join('')}</tr></thead><tbody>${lines.map(line=>`<tr>${line.map(v=>`<td>${v}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`:`<div class="empty">${empty}</div>`
const label=o=>o.alias||o.name||o.ip||'Unknown device'
function seen(o){return d.home&&now()-o.last<90}
function source(o){return !seen(o)?'Last seen':({'Lease':'DHCP lease','Windows':'Reachable','Wi-Fi':'On Wi-Fi','Traffic':'Counter','This PC':'This PC'})[o.src]||o.src}
function rated(kind){
 const h=d.health
 if(!d.online)return ['Offline','bad']
 if(!h.checks||h.checks<3||h.ping==null||h.jitter==null)return ['Measuring','muted']
 const [a,b,c]=kind==='gaming'?[70,20,1]:[150,30,3]
 return h.ping<=a&&h.jitter<=b&&h.loss<=c?['Good','ok']:h.ping<=a*1.6&&h.jitter<=b*2&&h.loss<=c*2?['Fair','warn']:['Poor','bad']
}
const sourceName=()=>d.scope==='laptop'?'This laptop':d.reporting?'Whole network':'Unavailable'
function autoModem(m,active,ok){
 if(!local||!m.canConnect||d.paused)return ''
 const saved=m.autoSignIn==='On',attention=m.autoSignIn==='Needs attention'||m.status==='Needs attention'
 return `${row('Irancell auto sign-in',attention?'Needs attention':m.autoSignIn||'Off')}
 <div class="actions">${!ok&&(!saved||attention)?btn('modem:configure',attention?'Update sign-in':'Set up auto sign-in','primary'):''}${saved||m.autoSignIn==='Needs attention'?btn('modem:forget','Forget Irancell sign-in','bad'):''}</div>
 <p>${attention?'Automatic attempts stopped. Check the modem login and update the saved sign-in.':saved?'Windows protects the saved sign-in for this modem. Disconnect stops sync until you reconnect or restart the app.':ok?'Disconnect to set up automatic sign-in.':"Only enable on your trusted network. This modem uses HTTP."}</p>`
}
const isArcher=()=>d.modem?.kind==='archer-c20'
function archerButton(menu,label,style=''){
 return !d.paused&&d.modem.canConnect?btn('modem:archer-'+menu,label,style):''
}
function archerCard(){
 const m=d.modem, active=m.status!=='Disconnected'
 return `<article>${topRow('TP-Link Archer C20',flag(active?m.status:'Detected',m.status==='Connected'?'ok':'muted'))}
 ${row('Gateway',m.gateway)}${row('Connection',d.link)}${row('Traffic source',sourceName())}
 ${row('UPnP model number',m.upnpModel)}${row('Hardware version',m.hardware)}${row('Firmware version',m.firmware)}
 <div class="actions">${archerButton('open',active?'Show router':'Open router','primary')+archerButton('status','Status')}
 ${active?btn('modem:hide','Hide')+btn('modem:stop','Disconnect','bad'):''}</div>
 <p>${!m.canConnect?'Waiting for Windows to identify the gateway.':d.paused?'Resume monitoring to open the router.':'Sign in on the router and open Status to read versions. The UPnP number alone cannot identify a hardware revision.'}</p></article>`
}
function archerRouter(){
 const m=d.modem
 const groups=[
  ['Wireless', [['bands','Dual band selection'],['wireless','Basic settings'],['guest','Guest network']]],
  ['DHCP and traffic', [['leases','DHCP clients'],['reserve','Address reservations'],['statistics','Traffic statistics']]],
  ['Administration', [['limits','Bandwidth control'],['access','Access control'],['logs','System log']]]
 ]
 return archerCard()+`<article>${topRow('WAN status',flag(d.reporting?'Reporting':d.scope==='laptop'?'PC rates':'Unavailable',d.reporting?'ok':'muted'))}
 ${row('UPnP gateway',m.upnp?'Available':'Not detected')}
 ${row('WAN common interface',m.wanCommon?'Advertised':'Not detected')}
 ${row('Connection service',m.wanService||'Not detected')}
 ${row('WAN connection',d.wan)}${row('Physical link',d.physical)}
 ${row('Last WAN error',d.wanError==='ERROR_NONE'?'None':d.wanError)}
 <p>${d.reporting?'Live rates cover the router’s WAN connection.':'The router did not return both byte counters. Check the traffic source before comparing rates.'}</p></article>
 <article class="full">${topRow('Router settings',more('devices','Device tables'))}
 <p>Use only on your trusted network. The router uses HTTP. Sign in directly in the private window. LinkGauge does not save Archer passwords. Review and apply any changes on the router itself.</p>
 ${groups.map(([title,items])=>`<div class="entry"><h3>${title}</h3><div class="actions">${items.map(([key,title])=>archerButton(key,title)).join('')}</div></div>`).join('')}
 <p>Shortcuts match English menus when available. If the layout differs, use Open router and select the page manually.</p></article>`
}
function archerDevices(){
 const m=d.modem
 return archerCard()+usageCard()+`<article class="full">${topRow('DHCP clients',archerButton('leases','Open DHCP clients','primary'))}
 ${table(['Device','Local address','Observation'],(m.leases||[]).map(o=>[esc(o.name||'Unnamed device'),esc(o.ip),flag(o.ip===d.ip?'This computer':'DHCP lease','muted')]),m.devicelistAt?'No active leases were listed.':'Open DHCP Clients List in the TP-Link window. Waiting for a supported table.')}
 <p>${m.devicelistAt?'Read at '+time(m.devicelistAt)+'. ':''}A lease can remain after the device disconnects.</p></article>
 <article class="full">${topRow('Per-device traffic',archerButton('statistics','Open statistics'))}
 ${table(['Local address','Total traffic'],(m.counters||[]).map(o=>[esc(o.ip),bytes(o.total)]),'Open System Tools → Statistics. Only recognized total byte columns are shown.')}
 <p>${m.statisticsAt?'Read at '+time(m.statisticsAt)+'. ':''}Totals depend on router statistics. Only the open table refreshes. Readings expire after 100 seconds or when disconnected.</p></article>`
}
function modemCard(){
 if(isArcher())return archerCard()
 const m=d.modem||{},active=m.status&&m.status!=='Disconnected',ir=m.kind==='irancell',ok=m.status==='Connected'
 return `<article>${topRow('Current gateway',flag(ir?m.status:m.gateway?'Detected':'Waiting',ok?'ok':'muted'))}
 <div class="entry">${tile('router',[m.brand,m.model].filter(Boolean).join(' ')||m.page||'Gateway',m.gateway||'No supported local gateway')}</div>
 ${row('Hardware',m.hardware)}${row('Firmware',m.firmware)}${row('Connection',d.link)}${row('Traffic source',sourceName())}
 ${ir?`<div class="actions">${m.canConnect&&!d.paused?btn('modem:connect',active?'Show modem':'Connect modem','primary'):''}${active?btn('modem:hide','Hide window')+btn('modem:stop','Disconnect','bad'):''}</div>
 ${autoModem(m,active,ok)}`:'<p>Model details depend on public gateway information or UPnP support.</p>'}</article>`
}
function usageCard(){
 const s=d.sessionTotals||[0,0,0]
 return `<article>${topRow('Current session',flag(sourceName(),'muted'))}
 <div class="big">${total(s)}</div>
 ${row('Download',bytes(s[0]))}${row('Upload',bytes(s[1]))}${row('Measured time',dur(s[2]))}
 <p>${d.scope==='laptop'?'Includes local traffic on this laptop’s active adapter. Other devices are excluded.':'Measured from gateway counters when available.'} Session totals reset when the network, source or monitor changes.</p></article>`
}
function cellularCard(){
 const m=d.modem||{},unit=(v,u)=>v==null?'—':v+' '+u
 return `<article>${topRow('Cellular signal',m.cellularAt?flag(time(m.cellularAt)):'')}
 ${row('Network',[m.carrier,m.network].filter(Boolean).join(' ')||null)}${row('LTE band',m.band)}
 ${row('Signal',pct(m.signal))}${row('RSRP',unit(m.rsrp,'dBm'))}${row('RSRQ',unit(m.rsrq,'dB'))}${row('SINR',unit(m.sinr,'dB'))}${row('RSSI',unit(m.rssi,'dBm'))}
 <p>${m.cellularAt?'These readings describe the mobile link between the modem and the cell tower.':'Waiting for the modem’s Cellular Network screen.'}</p></article>`
}
function modemPage(){
 if(isArcher())return archerRouter()
 const m=d.modem||{}
 if(m.kind!=='irancell')return modemCard()+usageCard()
 return modemCard()+cellularCard()+`<article>${topRow('Modem resources',m.overviewAt?flag(time(m.overviewAt)):'')}
 ${row('CPU',pct(m.cpu))}${row('Memory',pct(m.ram))}${row('Storage',pct(m.storage))}
 ${row('Received',m.received)}${row('Sent',m.sent)}${row('DHCP leases',m.unparsed?null:m.leases?.length)}
 <p>Traffic totals come from the modem dashboard. The operator’s billing period may differ.</p>${more('devices','View leases')}</article>
 <article>${topRow('Firmware',flag('Manual check','muted'))}
 ${row('Last observed version',m.firmware)}${row('Hardware revision',m.hardware)}${row('Last verified',m.verifiedAt?stamp(m.verifiedAt):null)}
 <p>${/tf[- ]?i60\s*e1/i.test(m.model||'')?'System → Maintenance accepts a local file. ':''}Confirm the exact model and hardware revision with Irancell before installing an update. This app never flashes firmware.</p></article>`
}
function leasePage(){
 if(isArcher())return archerDevices()
 const m=d.modem||{}
 return modemCard()+usageCard()+`<article class="full">${topRow('DHCP leases',m.devicelistAt?flag(time(m.devicelistAt)):'')}
 ${table(['Device name','Local address','Connection'],(m.leases||[]).map(o=>[esc(o.name||'Unnamed device'),esc(o.ip),o.ip===d.ip?flag('This laptop'):'DHCP lease']),m.unparsed?'The modem returned an unfamiliar table format.':m.devicelistAt?'No leases reported.':m.kind==='irancell'?'Waiting for the Irancell device list.':'The current gateway does not expose a supported device list.')}
 <p>A lease means an address was assigned. A device may have disconnected since then.</p></article>`
}
function qualityScore(){
 const h=d.health,p=d.ping,j=h.jitter,l=h.loss
 if(d.paused||d.error||!d.t||now()-d.t>38)return null
 if(!d.online)return 0
 if(p==null)return null
 const scale=(v,a,b,c,end)=>v<=a?100-10*v/a:v<=b?90-20*(v-a)/(b-a):v<=c?70-25*(v-b)/(c-b):Math.max(1,45-44*(v-c)/(end-c))
 const loss=l<=0?100:l<3?90-l*20/3:l<10?70-(l-3)*25/7:Math.max(1,45-44*(l-10)/40)
 return Math.round(Math.min(scale(p,50,100,180,450),j==null?100:scale(j,10,25,50,150),l==null?100:loss))
}
function qualityDial(){
 const v=qualityScore(),stops=[0,20,45,70,90,100],palette=['#ff6378','#ff8954','#ffc356','#b9f574','#73ebad']
 const ink=v==null?'#a1b0c2':palette[stops.slice(1).filter(n=>n<=v&&n<100).length]
 const at=(n,r)=>[140-Math.cos(n*Math.PI/100)*r,120-Math.sin(n*Math.PI/100)*r].join(' ')
 let arcs=palette.map((c,i)=>`<path d="M${at(stops[i]+.65,103)} A103 103 0 0 1 ${at(stops[i+1]-.65,103)}" fill="none" stroke="${v==null?'#394453':c}" stroke-width="12"/>`).join('')
 let ticks=Array.from({length:21},(_,i)=>`<path d="M${at(i*5,89)} L${at(i*5,i%2?85:81)}" stroke="#93a5b6" stroke-width="1.5"/>`).join('')
 return `<article>${topRow('Connection quality',more('health','Details'))}
 <svg viewBox="0 0 280 166" style="width:100%;max-height:178px;display:block;margin:10px auto 0" role="img" aria-label="Quality ${v==null?'unavailable':v+' of 100'}">
 ${arcs}${ticks}
 ${v==null?'':`<g transform="rotate(${v*1.8} 140 120)" fill="#f1f7fe"><path d="M48 120 L140 115 L140 125Z"/><circle cx="140" cy="120" r="8"/><circle cx="140" cy="120" r="4" fill="#19222a"/></g>`}
 <g fill="#a2b3c2" font-size="12" text-anchor="middle"><text x="37" y="144">0</text><text x="243" y="144">100</text></g>
 <text x="140" y="158" font-size="27" text-anchor="middle" font-weight="650" fill="${ink}">${v??'—'}</text></svg>
 ${row(d.method==='TCP'?'TCP latency':'Ping',ms(d.ping))}${row('Jitter · 5 min',ms(d.health.jitter))}${row('Failed checks · 5 min',pct(d.health.loss))}
 <p class="note">Higher is better. ${d.health.jitter==null?'Initial estimate. Jitter needs two comparable readings.':'Based on latency, jitter and failed connection checks.'}</p></article>`
}

function awayOverview(){
 const m=d.modem||{}
 return cards([['globe','Internet',d.online?'Online':'Offline',d.link||'No local link',d.online?'ok':'bad'],['health','Internet latency',ms(d.ping),'Jitter · '+ms(d.health.jitter)],['router','Gateway',m.model||m.brand||'—',m.gateway||'Waiting'],['devices','DHCP leases',m.unparsed?'—':m.leases?.length??'—',m.devicelistAt?'Read at '+time(m.devicelistAt):'See Router']])+traffic()+qualityDial()+modemCard()+(m.kind==='irancell'?cellularCard():signal())+usageCard()+(m.kind==='irancell'?signal():'')
}

function overview(){
 if(!d.home)return awayOverview()
 let h=d.health,s=d.summary
 return cards([['globe','Internet',d.online?'Online':'Offline',d.link||'Outside home',d.online?'ok':'bad'],['health','Internet latency',ms(d.ping),'Jitter · '+ms(h.jitter)],['devices','Devices seen',d.devices.filter(seen).length,'Last 90s · includes leases'],['usage','Today’s traffic',total(s.today),'Recorded · '+dur(s.today[2])]])+
 traffic()+qualityDial()+`
 <article>${topRow('Device activity',more('devices','View all'))}${d.devices.slice(0,4).map(o=>device(o.icon,label(o),o.ip||o.id,bytes(o.traffic),source(o),seen(o)&&!['Lease','Traffic'].includes(o.src)?'ok':'muted')).join('')||'<p>Waiting for device observations.</p>'}</article>
 <article>${topRow('Monthly usage',more('usage','Explore'))}${budget()}${row('Download',bytes(s.month[0]))}${row('Upload',bytes(s.month[1]))}${row('Measured time',dur(s.month[2]))}</article>`
}
function budget(){let cap=d.settings.cap,used=d.summary.month,q=cap?Math.round(1000*(used[0]+used[1])/1e9/cap)/10:null
 return `<div class="big">${total(used)}</div>${cap?`<div class="barline"><span style="width:${Math.min(q,100)}%;background:var(--${q>=d.settings.limit?'amber':'lime'})"></span></div><div class="row muted"><span>${pct(q)} of ${cap} GB</span><span>Alert at ${d.settings.limit}%</span></div>`:`<p>Monthly limit is off. ${more('settings','Set a limit')}</p>`}`}
function histogram(values){
 if(!values.length)return '<p>No observations yet.</p>'
 let max=Math.max(...values.map(v=>(v[1]||0)+(v[2]||0)),1)
 return `<div class="histo">${values.map(([k,a,b,desc])=>`<div tabindex="0"><span class="hint">${esc(k)} · ${esc(desc)}</span>${a==null?'<i class="none" style="height:3px"></i>':`<i class="blue" style="height:${(b||0)*100/max}%"></i><i style="height:${Math.max(1,a*100/max)}%"></i>`}</div>`).join('')}</div><div class="row muted"><span>${esc(values[0][0])}</span><span>${esc(values.at(-1)[0])}</span></div>`
}
const hours=(data,metric)=>Array.from({length:24},(_,i)=>{let r=data.find(a=>+a[0]===i);return [String(i).padStart(2,'0')+':00',r?.[metric],0,!r?'No data':metric===2?fmt(r[2])+' Mbps':ms(r[1])+' · '+pct(r[2])+' missed']})
function usage(){
 if(isArcher())return usageCard()+traffic()+`<article class="full">${topRow('Archer C20',more('devices','Per-device traffic'))}<p>Archer usage is measured for this session. Monthly quotas and saved WAN totals belong to the configured TL-WR840N.</p></article>`
 if(!d.home)return usageCard()+traffic()+'<article class="full">'+topRow('TP-Link history')+'<p>Monthly usage and quota alerts are limited to your TP-Link WAN counters. Your saved usage will be available when you reconnect. '+more('reports','Weekly report')+'</p></article>'
 let s=d.summary,t=s.month,peak=s.hours.filter(a=>a[3]>=60).sort((a,b)=>b[2]-a[2])[0]
 let days=Array.from({length:7},(_,i)=>{let dt=new Date();dt.setDate(dt.getDate()-6+i);let day=dt.toLocaleDateString('sv-SE'),v=s.days.find(r=>r[0]===day);return [dt.toLocaleDateString('en-GB',{weekday:'short'}),v?.[1],v?.[2],v?bytes(v[1]+v[2]):'No data']})
 return cards([['usage','Today',total(s.today),'Since midnight'],['history','Last 7 days',total(s.week),'Including today'],['down','This month',total(t),'Estimated from counters'],['speed','Month-end estimate',bytes(s.forecast),s.forecast?'At observed rates':'Needs 1 hour of readings']])+
 `<article>${topRow('Daily traffic','<span class="muted"><span class="lime">↓ Download</span> &nbsp; <span class="blue">↑ Upload</span></span>')}${histogram(days)}${row('Last 7 days · Download',bytes(s.week[0]))}${row('Last 7 days · Upload',bytes(s.week[1]))}</article>
 <article>${topRow('Data limit',more('settings','Edit'))}${budget()}${row('Observed this month',dur(t[2]))}${row('Time coverage',pct(Math.min(100,Math.round(t[2]*100/Math.max(1,s.monthSeconds)))))}<p class="note">Calendar month. Missed intervals are excluded. Your provider may report a different total.</p></article>
 <article class="full">${topRow('Average traffic by hour',`<span class="muted">Busiest · ${peak?peak[0]+':00':'Measuring'}</span>`)}${histogram(hours(s.hours,2))}<p>Combined Mbps by local hour over seven days. Gray bars indicate gaps. The forecast assumes future use continues at the average observed rate.</p></article>
 <article class="full">${topRow('Usage by day')}${table(['Day','Download','Upload','Total','Observed'],s.days.slice().reverse().map(v=>[v[0],bytes(v[1]),bytes(v[2]),bytes(v[1]+v[2]),dur(v[3])]))}</article>`
}
function signInOptions(){
 if(!local)return ''
 const active=d.autoRouter==='On',locked=d.autoRouter==='Needs attention'
 return '<div class="actions">'+(active||!d.home?'':btn('router:configure',locked?'Update sign-in':'Set up auto sign-in','primary'))+
 (active||locked?desktopButton('forget','Forget sign-in','bad'):'')+'</div>'
}
function devices(){
 if(!d.home)return leasePage()
 let r=d.routerTables,ds=[...d.devices].sort((a,b)=>(b.traffic||0)-(a.traffic||0))
 return `<article class="full">${topRow('Device manager',flag(d.bridge,d.bridge==='Connected'?'ok':'muted'))}
 <p>DHCP leases and counters can outlast a connection. Wi-Fi indicates an association. Reachable means Windows recently saw the device.</p>
 <div class="actions">${btn('router:sync','Show TP-Link & sync')}${btn('router:statistics','Traffic statistics')}${btn('router:leases','DHCP clients')}${btn('router:wireless','Wireless stations')}</div>
 ${table(['Device','Observation','Trust','Last seen','Total traffic','Latest rate',''],ds.map(o=>[tile(o.icon,label(o),o.ip||o.id),flag(source(o),seen(o)&&!['Lease','Traffic'].includes(o.src)?'ok':'muted'),o.known?'Known':'<span class="warn">Review</span>',stamp(o.last),bytes(o.traffic),now()-o.updated<70&&o.bps!=null?bytes(o.bps)+'/s':'—',`<button class="link slim" data-op="device:${esc(o.id)}">Details</button>`]),'No devices observed yet.')}
 <p class="note">${r.statistics?'Last statistics sync on '+stamp(r.statistics)+' · Counters '+(r.enabled?'enabled':'disabled')+'.':'No router statistics yet.'} Totals combine both directions since the last counter reset and may include local traffic. Your provider’s bill may differ.</p></article>
 <article>${topRow('Top traffic sources')}${ds.filter(o=>o.traffic>0).slice(0,6).map(o=>`${row(esc(label(o)),bytes(o.traffic))}<div class="barline"><span style="width:${o.traffic/ds[0].traffic*100}%"></span></div>`).join('')||'<p>Start device sync and enable Statistics on the router to see individual counters.</p>'}</article>
 <article>${topRow('Last table refresh')}${['leases','wireless','statistics'].map((k,i)=>row(['DHCP clients','Wi-Fi stations','Traffic counters'][i],r[k]?stamp(r[k]):'Not synced')).join('')}${row('Auto sign-in',d.autoRouter||'Off')}${signInOptions()}<p>Automatic sign-in starts sync in the background on your home network. Choose Hide to keep syncing without a visible window.</p></article>`
}
function health(){
 const h=d.health
 return cards([['health','Median latency',ms(h.ping),'Last 5 minutes'],['speed','Jitter',ms(h.jitter),'Mean change in ping'],['globe','Failed checks',pct(h.loss),(h.checks||0)+' checks · '+(d.method||'Waiting')],['router','Router ping',ms(h.gw),'5-minute median']])+
 `<article>${topRow('Latency',segments())}${graph()}<p><span class="lime">Internet</span> &nbsp; <span class="blue">Local gateway</span> · Round-trip time in milliseconds</p></article>
 <article>${topRow('Connection diagnosis')}<p>${!d.online?d.gw!=null?'The router answers, but internet checks failed. Check the upstream connection.':'Both checks failed. Check your local link first.':d.gw>25?'Delayed replies from the router suggest a local issue.':d.ping>100&&d.gw!=null?'Local replies are fast. The internet path shows higher latency.':d.ping==null?'Measuring latency.':'Internet checks are passing.'}</p>
 ${['Gaming','Video calls'].map(k=>`<div class="entry"><span>${k}</span>${flag(...rated(k.toLowerCase()))}</div>`).join('')}${row('Probe target',d.target)}<p class="note">A check fails only if no target responds. TCP connect time is used when ping is unavailable.</p></article>
 <article class="full">${topRow('Latency by hour','<span class="muted">7 days · average ms</span>')}${histogram(hours(d.summary.quality,1))}</article>`+signal()+machines()
}

function speed(){
 let r=d.test,old=d.tests[0],busy=!['Idle','Failed','Complete'].includes(r.stage),z=r.stage==='Idle'?old||{}:r
 return `<article>${topRow('Speed test',flag(r.stage,r.stage==='Failed'?'warn':'ok'))}<div class="speed dual">${rate('down',z.down,'Download','lime')}${rate('up',z.up,'Upload','blue')}</div>
 ${row('HTTPS latency',ms(z.latency))}<div class="actions">${busy?flag('Testing…'):btn('test','Run speed test','primary')}</div>
 <p>${r.stage==='Failed'?'The test endpoint did not finish. Check your connection and try again.':'A manual test transfers about 5.5 MB of synthetic data over HTTPS to Cloudflare. Results include request overhead.'}</p></article>
 <article>${topRow('Test conditions')}${row('Connection',d.link)}${row('Physical WAN',d.physical)}${row('Last successful test',old?stamp(old.t):'Not run')}<p>Pause large downloads for a clearer result. This short transfer estimates throughput to one endpoint. It does not measure your plan’s maximum speed.</p></article>
 <article class="full">${topRow('Recent results')}${table(['Time','Download','Upload','HTTPS ping'],d.tests.map(t=>[stamp(t.t),fmt(t.down)+' Mbps',fmt(t.up)+' Mbps',ms(t.latency)]),'Run a test to record your first result.')}</article>`
}
function router(){
 if(!d.home)return modemPage()
 let v=[['guest','Guest Wi-Fi','Name, schedule and isolation'],['limits','Bandwidth control','Set limits and priority by IP range'],['led','LED control','Manage indicator lights'],['reserve','Address reservation','Keep a device at the same IP'],['access','Access control','Review device access rules'],['statistics','Traffic statistics','Per-device counters and interval'],['logs','System log','Review TP-Link events'],['reboot','Reboot router','Interrupts all connections if confirmed']]
 return `<article>${topRow('TP-Link TL-WR840N',flag(d.reporting?'Reporting':'No data',d.reporting?'ok':'warn'))}
 ${row('Gateway','192.168.1.1')}${row('WAN connection',d.wan)}${row('Physical link',d.physical)}
 ${row('Packets per second',`↓ ${d.ppsIn??'—'}   ↑ ${d.ppsOut??'—'}`)}${row('Last WAN error',d.wanError==='ERROR_NONE'?'None':d.wanError)}
 <div class="actions">${btn('router:status','Open status','primary')}${d.home?link('http://192.168.1.1/','Router web page'):''}</div></article>
 <article>${topRow('Firmware',flag('Manual check','muted'))}<p>Check the installed version on your router. Match the region and hardware revision with TP-Link support before updating.</p></article>
 <article class="full">${topRow('Router controls',flag(d.bridge,d.bridge==='Connected'?'ok':'muted'))}<p>${local?'Choose a tool to open it in the local TP-Link window. This pauses table sync while you work. Review and apply changes there. Optional automatic sign-in uses Windows account protection.':'Phone view is read-only. Use the laptop to manage the router.'}</p>
 ${v.map(([k,a,b])=>`<div class="entry"><div><h3>${a}</h3><small>${b}</small></div>${btn('router:'+k,'Open '+icon('external',14),k==='reboot'?'bad':'')}</div>`).join('')}
 <div class="actions">${btn('router:sync','Resume device sync')}${btn('router:hide','Hide window')}${btn('router:disconnect','Stop sync')}</div></article>`
}
function printerPage(){
 if(!d.printerIp)return printer()
 return printer()+`<article>${topRow('Print connection')}${row('Last live response',d.printer?.seen?stamp(d.printer.seen):'No recent response')}<p>The page counter is retained when the printer is off. A dash means no toner estimate is available. If the printer changes IP address, check its network report.</p><div class="actions">${d.home?btn('router:reserve','Open address reservations'):''}</div></article>`
}
function historyPage(){
 let s=d.summary,h=lastDay(),buckets=Array.from({length:72},()=>[])
 for(let r of h){let i=71-Math.floor((d.t-r[0])/1200);if(buckets[i])buckets[i].push(r)}
 return `<article>${topRow('Connection latency',segments())}${graph()}<p>Internet in green and local gateway in blue, measured in ms.</p></article><article>${topRow('Last 24 hours')}<div class="values"><div><small>Passed</small><b>${h.length?pct(+(100*h.filter(r=>r[1]).length/h.length).toFixed(1)):'—'}</b></div><div><small>Failed</small><b>${h.filter(r=>!r[1]).length}</b></div></div><div class="bars">${buckets.map((b,i)=>`<span title="${time(d.t-(72-i)*1200,false)} · ${b.length} checks" class="${!b.length?'':b.some(r=>!r[1])?'miss':'good'}"></span>`).join('')}</div><div class="row muted"><span>24h ago</span><span>Now</span></div><p>Each bar covers 20 minutes. Red indicates a failed check. Gray marks unmonitored time.</p></article>
 <article class="full">${topRow('Interruptions · 7 days',more('reports','Weekly report'))}${table(['Start','Recovery','Duration','Failed','Likely location'],s.events.map(([a,b,n,k,end])=>[stamp(a),end?stamp(b):'Unconfirmed',end?dur(b-a):'≥ '+dur(b-a),n,k]),'No failed checks in the observed period.')}<p>Durations are estimated between checks. Monitoring gaps do not count as outages.</p></article>`
}
function weekRows(s){
 let start=new Date();start.setDate(start.getDate()-6)
 return s.reports.filter(r=>r[0]>=start.toLocaleDateString('sv-SE'))
}
function reports(){
 let s=d.summary
 return cards([['history','Checks',s.count.toLocaleString('en-US'),'Last 7 days'],['health','Pass rate',s.count?pct(+(100-100*s.failures/s.count).toFixed(2)):'—','Recorded checks'],['alerts','Interruptions',s.incidents,'Last 7 days'],['usage','Downtime',dur(s.downtime),'Observed estimate']])+
 `<article class="full">${topRow('Weekly network report','<span class="muted">Last seven calendar days</span>')}${table(['Date','Checks','Failed','Mean latency','Failed checks','Download','Upload','Measured'],weekRows(s).map(r=>[r[0],r[1],r[2],ms(r[3]),pct(r[4]),bytes(r[5]),bytes(r[6]),dur(r[7]||0)]))}<div class="actions"><button class="btn primary" data-op="weekly">Weekly CSV</button><button class="btn" data-op="csv">Raw samples · 7 days</button><button class="btn" data-op="print">Print / Save PDF</button></div><p>Traffic columns cover TL-WR840N WAN only. Connection checks include all networks. History covers periods when the monitor was running. From version 3.6, a failed check means all available probes failed. Earlier versions counted missed primary pings.</p></article>
 <article class="full">${topRow('Week by day')}${histogram(weekRows(s).reverse().map(v=>[v[0],v[5],v[6],v[5]!=null?bytes(v[5]+v[6]):'No data']))}<p>TL-WR840N download in green, upload in blue. ${more('usage','Detailed usage')}</p></article>`
}
function alerts(){return `<article class="full">${topRow('Notifications',btn('seen','Mark all read'))}${d.alerts.map(o=>`<div class="entry ${o.seen?'':'pending'}"><div><h3>${esc(o.kind)}</h3><small>${esc(o.msg)}</small></div><span class="muted nowrap">${stamp(o.t)}</span></div>`).join('')||'<p>No alerts yet.</p>'}<p class="note">Latest 100 events. Manage Windows notifications in Settings.</p></article>`}
function settings(){
 const p=d.settings,field=(k,t,min,max,step=1)=>`<label>${t}<input name="${k}" type="number" value="${p[k]}" min="${min}" max="${max}" step="${step}" required></label>`
 return `<article><form id="prefs"><fieldset style="border:0;padding:0;margin:0" ${!local?'disabled':''}>${topRow('Usage and thresholds')}${field('cap','Monthly limit · GB',0,1000000,.01)}${field('limit','Usage alert · %',1,100)}${field('warnPing','High ping · ms',5,5000)}
 <p>TL-WR840N WAN only. Set the monthly limit to zero to disable quota alerts. The limit applies to recorded network traffic and does not throttle devices.</p><h2>Windows notifications</h2>${[['alerts','Enable desktop notifications'],['outage','Outages and high latency'],['unknown','New devices'],['printer','Printer and toner alerts']].map(([k,t])=>`<label>${t}<input name="${k}" type="checkbox" ${p[k]?'checked':''}></label>`).join('')}
 <p>Events stay in Alerts even if desktop notifications are off.</p>${local?'<button class="btn primary" type="submit">Save settings</button>':''}</fieldset></form></article>
 <article>${topRow('Local monitor')}${row('At sign-in',d.startup.login?'Enabled':'Not registered')}${row('Running mode',d.startup.session)}${row('Sample interval','10 seconds')}${row('Network history','45 days')}${row('Device events','90 days')}
 <p>Close the dashboard to free memory while monitoring continues. Right-click the tray icon to show or hide the Internet widget. Enable automatic sign-in below to run device sync in the background.</p>
 <div class="actions">${desktopButton('widget','Toggle widget')}${desktopButton('startup',d.startup.login?'Turn off at sign-in':'Run at sign-in')}${desktopButton(d.paused?'resume':'pause',d.paused?'Resume monitoring':'Pause monitoring')}${btn('stop','Exit app','bad')}</div></article>
 <article class="full">${topRow('TL-WR840N sign-in',flag(d.autoRouter||'Off',d.autoRouter==='On'?'ok':'muted'))}<p>${d.autoRouter==='Needs attention'?'Sign-in was not confirmed. Automatic retries are paused. ':''}On your home network, the desktop app can sign in to your TL-WR840N and keep device tables updated without showing a window. The router uses HTTP. Windows protects the saved password for this account. Use only on a trusted network.</p>${signInOptions()}${d.home?`<div class="actions">${btn('router:sync','Show TP-Link & sync')}${btn('router:hide','Hide window')}${btn('router:disconnect','Stop sync')}</div>`:'<p>TL-WR840N sign-in is suspended on this network.</p>'}</article>
 <article class="full">${topRow('Phone access')}<p>Open a private, read-only view for 30 minutes from the desktop app. Use only on trusted home Wi-Fi. Traffic uses unencrypted HTTP.</p><div class="actions">${d.home?desktopButton('phone','Phone access','primary'):'TL-WR840N only'}${desktopButton('browser','Open in Chrome')}</div></article>`
}
function toast(t){$('#toast').textContent=t;$('#toast').hidden=false;clearTimeout(toast.timer);toast.timer=setTimeout(()=>$('#toast').hidden=true,4200)}
function deviceTrend(id){
 const rates=(d.rates||[]).filter(v=>v.id===id)
 if(!rates.length)return '<p>Waiting for traffic samples from device sync.</p>'
 let t=Math.floor(d.t/300)*300
 return '<p>Traffic rate · 2 hours · 5-minute averages</p>'+histogram(Array.from({length:24},(_,i)=>{let b=t-(23-i)*300,a=rates.find(q=>q.bucket===b);return [time(b,false),a?.bps,0,a?bytes(a.bps)+'/s':'Not monitored']}))
}
function edit(id){
 let o=d.devices.find(v=>v.id===id);if(!o)return
 $('#body').innerHTML=`<form id="edit"><button class="close" type="button" data-op="close" aria-label="Close dialog">×</button><h2>${esc(label(o))}</h2><p>${esc(o.id)} · ${esc(o.ip)}</p>
 ${local?`<label>Custom name<input name="alias" maxlength="40" value="${esc(o.alias)}" placeholder="${esc(o.name)}"></label><label>Icon<select name="icon">${['phone','laptop','desk','router','printer','tv','other'].map(k=>`<option value="${k}" ${k===o.icon?'selected':''}>${({desk:'Desktop',tv:'TV'})[k]||k[0].toUpperCase()+k.slice(1)}</option>`).join('')}</select></label><label>Mark as known<input type="checkbox" name="known" ${o.known?'checked':''}></label><button class="primary btn">Save device</button>`:''}
 ${row('First observation',stamp(o.first))}${row('Last observation',stamp(o.last))}${row('Traffic read',o.updated?stamp(o.updated):null)}${deviceTrend(id)}<p>Observation history · timestamps reflect sightings, not exact session boundaries.</p>${table(['Source','First','Last'],d.presence.filter(a=>a.id===id).slice(0,10).map(a=>[esc(a.source),stamp(a.started),stamp(a.ended)]))}</form>`
 $('#edit').onsubmit=async e=>{e.preventDefault();let f=e.target.elements;if(await post({op:'edit',id,alias:f.alias.value,known:f.known.checked,icon:f.icon.value})){$('#modal').close();toast('Device saved')}}
 $('#modal').showModal()
}
async function post(data){
 if(!local)return false
 try{
 const r=await fetch('/action',{method:'POST',headers:{'X-LinkGauge':'action','Content-Type':'application/json'},body:JSON.stringify(data)})
 const res=await r.json();if(!r.ok)throw Error(res.error)
 await refresh(true);return true
 }catch(e){toast(e.message);return false}
}
function download(blob,name){let a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download='LinkGauge-'+name+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),3000)}
document.addEventListener('click',async e=>{
 const el=e.target.closest('[data-op]');if(!el)return
 e.preventDefault();let [op,page]=el.dataset.op.split(':')
 if(op==='desktop'){if(native)window.chrome.webview.postMessage(page);return}
 if(op==='close')$('#modal').close()
 if(op==='device')edit(page)
 if(op==='print')print()
 if(op==='modem'&&(page!=='forget'||confirm('Disconnect and remove the saved Irancell sign-in for this modem?')))await post({op,page})
 if(op==='router'){
  if(page==='reboot'&&!confirm('Open the router’s reboot screen? Restarting there will disconnect all devices.'))return
  if(await post({op,page}))toast(page==='disconnect'?'Sync stopped until you restart or reconnect.':page==='hide'?'Window hidden.':'Check the TP-Link window on your laptop.')
 }
 if(op==='test'||op==='seen')await post({op})
 if(op==='weekly')download(new Blob([['Date,Checks,Failed,Mean latency ms,Failed checks percent,Download bytes,Upload bytes,Observed seconds',...weekRows(d.summary).map(r=>r.join(','))].join('\r\n')],{type:'text/csv'}),'weekly')
 if(op==='csv'){try{let r=await fetch('/history.csv',{headers});if(!r.ok)throw Error();download(await r.blob(),'network')}catch{toast('Export unavailable')}}
 if(op==='stop'&&confirm('Exit LinkGauge and stop monitoring and phone access?')){
  try{const r=await fetch('/stop',{method:'POST',headers:{'X-LinkGauge':'stop'}});if(!r.ok)throw Error()
  stopped=true;$('#live').textContent='Stopped';$('#live').className='warn';view.innerHTML='';d={};notice('Monitor stopped. Open LinkGauge from the Start menu to restart it.')}catch{toast('Unable to stop monitor')}
 }
})
function render(){
 tab=Object.hasOwn(titles,location.hash.slice(1))?location.hash.slice(1):'overview'
 document.querySelectorAll('nav a').forEach(a=>a.classList.toggle('active',a.hash==='#'+tab))
 $('h1').textContent=tab==='overview'?'Network overview':titles[tab]
 $('#date').textContent=new Date().toLocaleDateString('en-GB',{weekday:'long',day:'numeric',month:'long'})
 if(!d.t)return
 let old=now()-d.t>38||d.error,alerting=!d.online&&lastDay().at(-2)?.[1]===0
 $('#live').className=d.paused?'warn':old?'warn':'ok'
 $('#live').textContent=d.paused?'Paused':(old?'Last sample ':'Updated ')+time(d.t)
 notice(d.paused?'Monitoring paused. These are the last recorded readings. Resume from the system tray or desktop settings.':old?'Readings are stale. Check the local monitor.':alerting?'Internet unreachable on consecutive checks. Verify your network and upstream connection.':!d.home?(d.modem?.gateway?'':'Internet monitoring works without a supported gateway.'):'')
 document.title=(alerting?'Offline · ':'')+'LinkGauge 3.9'
 $('#bell').classList.toggle('u',d.alerts.some(a=>!a.seen))
 $('#footer').textContent=local?'Local only · 10s checks':'Read-only phone view'
 if(tab==='settings'&&$('#prefs')&&$('#prefs').dataset.mode===String(d.home)+String(d.paused)+d.startup.login+d.autoRouter)return
 const active=document.activeElement?.dataset.range
 const areas=[...view.querySelectorAll('.scroller')].map(e=>e.scrollLeft)
 view.innerHTML='<div class="grid">'+({overview,devices,usage,health,speed,printer:printerPage,router,history:historyPage,alerts,reports,settings}[tab]())+'</div>'
 view.querySelectorAll('.scroller').forEach((e,i)=>e.scrollLeft=areas[i]||0)
 view.querySelectorAll('[data-range]').forEach(btn=>{btn.onclick=()=>{range=+btn.dataset.range;render()};if(btn.dataset.range===active)btn.focus({preventScroll:true})})
 if($('#prefs'))$('#prefs').dataset.mode=String(d.home)+String(d.paused)+d.startup.login+d.autoRouter
 if($('#prefs'))$('#prefs').onsubmit=async e=>{e.preventDefault();let f=e.target.elements,obj={op:'settings'};for(let k in d.settings)obj[k]=f[k].type==='checkbox'?f[k].checked:+f[k].value;if(await post(obj))toast('Settings saved')}
 plot()
}
async function refresh(force=false){
 if(stopped&&!force||loading&&!force)return
 loading=true
 try{
 const res=await fetch('/api',{headers,signal:AbortSignal.timeout(9000)})
 if(!res.ok)throw Error()
 const next=await res.json();if(stopped&&!force)return;stopped=false
 if(next.v!==3)throw Error()
 let diff=force||next.modem?.autoSignIn!==d.modem?.autoSignIn||next.modem?.status!==d.modem?.status||next.home!==d.home||next.routerAt!==d.routerAt||next.t!==d.t||next.paused!==d.paused||next.startup.login!==d.startup?.login||next.autoRouter!==d.autoRouter||next.bridge!==d.bridge||next.test?.stage!==d.test?.stage||next.error||now()-next.t>35||$('#live').classList.contains('bad')
 d=next;if(diff)render()
 }catch{
 $('#live').className='bad';$('#live').textContent='Monitor unavailable'
 notice(local?'Monitor unavailable. Open LinkGauge from the Start menu to reconnect.':'Phone access unavailable. Open a new private link from the laptop.')
 }finally{loading=false}
}
$('#refresh').onclick=()=>{$('#refresh svg').animate([{transform:'rotate(0)'},{transform:'rotate(360deg)'}],{duration:500});refresh(true)}
window.onhashchange=()=>{render();scrollTo(0,0)}
window.onresize=plot
if(native)window.chrome.webview.addEventListener('message',e=>{if(e.data==='update')refresh(true)})
document.addEventListener('visibilitychange',()=>{if(!document.hidden&&!stopped)refresh(true)})
render();refresh();setInterval(()=>{if(!document.hidden)refresh()},10000)
