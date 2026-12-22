const fs=require('fs'),vm=require('vm'),assert=require('node:assert')
const script=fs.readFileSync(require('node:path').join(__dirname,'../engine/app.js'),'utf8')
function quality(ping,jitter,loss,online=true,paused=false,t=120){
 return vm.runInNewContext(script.slice(script.indexOf('function qualityScore'),script.indexOf('function qualityDial'))+'qualityScore()',{d:{ping,health:{jitter,loss},online,paused,t},now:()=>120})
}
for(const [p,j,l,want] of [[42,4,0,92],[60,12.5,0,86],[107,21,3.3,68],[205,52,10,41],[null,1,1,null],[3,null,1,83],[84,null,0,76],[50,null,null,90],[0,0,0,100]])assert.equal(quality(p,j,l),want)
assert.equal(quality(10,5,0,false),0)
assert.equal(quality(10,5,0,true,true),null)
assert.equal(quality(10,5,0,true,false,5),null)
console.log('Quality dial on dashboard matches widget fixtures including missing and stale readings')

const sample = JSON.parse(fs.readFileSync('mock.json', 'utf8'))
const context = vm.createContext({
  document: {querySelector: () => ({}), addEventListener() {}},
  location: {hostname: '127.0.0.1', hash: ''},
  window: {}, sample
})
vm.runInContext(script.slice(0, script.lastIndexOf('render();refresh();')), context)
for (const home of [false, true]) {
  sample.home = home
  sample.printerIp = home ? '192.168.1.2' : ''
  for (const page of ['overview','devices','usage','health','speed','router','printerPage','historyPage','reports','alerts','settings']) {
    const html = vm.runInContext('d=sample; ' + page + '()', context)
    assert.ok(html.length > 20, page)
    if (page === 'printerPage') assert.ok(html.includes(home ? sample.printerIp : 'monitoring is off'))
  }
}
console.log('Dashboard templates passed for both generic and home profiles')

const routerScript=fs.readFileSync(require('node:path').join(__dirname,'../engine/router/archer.js'),'utf8')
const visible=()=>[{}]
const rows=data=>({getClientRects:visible,rows:data.map(row=>({
  getClientRects:visible,cells:row.map(innerText=>({innerText,querySelector:()=>null}))
}))})
const tables=[
  rows([['Hardware Version:', 'Demo v3'],['Firmware Version:', '1.2.3']]),
  rows([['ID','Client Name','MAC Address','Assigned IP'],['1','Demo','Unavailable','192.168.50.2']]),
  rows([['IP Address / MAC Address','Total','Current'],['Packets','Bytes','Packets','Bytes'],
        ['192.168.50.2','54','3,200','3','100']])
]
const clicks=[]
const links=['Status','DHCP','Guest Network','Save'].map(innerText=>({
  innerText, getClientRects:visible, click:()=>clicks.push(innerText)
}))
const doc={querySelectorAll:s=>s==='a'?links:s==='table'?tables:[]}
const inspect=vm.runInNewContext('('+routerScript+')',{document:doc})
const data=inspect('')
assert.equal(data.fields.hardware,'Demo v3')
assert.equal(data.leases[0].name,'Demo')
assert.equal(data.counters[0].total,3200)
assert.equal(inspect('leases').state,'Expand')
assert.equal(inspect('leases',true).state,'Unavailable')
inspect('guest')
inspect('save')
assert.deepEqual(clicks,['DHCP','Guest Network'])
sample.home=false
sample.reporting=true
sample.scope='wan'
sample.modem={...data,...data.fields,kind:'archer-c20',brand:'TP-Link',model:'Archer C20',upnpModel:'5.0',
  upnp:true,wanService:'IP',wanCommon:true,gateway:'192.168.50.1',canConnect:true}
const render=name=>vm.runInContext('d=sample; '+name+'()',context)
const panel=render('router')
for (const label of ['Archer C20','192.168.50.1','WAN common interface','5.0','1.2.3','archer-guest','archer-bands'])
  assert.ok(panel.includes(label),label)
assert.ok(!panel.includes('router:sync')&&!panel.includes('modem:configure'))
assert.ok(render('devices').includes('192.168.50.2'))
assert.ok(render('overview').includes('Whole network'))
sample.scope='laptop'
sample.reporting=false
assert.ok(render('router').includes('This laptop'))
sample.paused=true
assert.ok(!render('router').includes('modem:archer-'))
console.log('Archer settings, menu shortcuts and client table rendering passed')
