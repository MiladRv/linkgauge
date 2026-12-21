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
