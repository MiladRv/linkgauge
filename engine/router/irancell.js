function irancellStatus(){
 const page=location.pathname.split('/').pop()
 const val=id=>(document.getElementById(id)?.innerText||'').trim().slice(0,72)
 const progress=el=>el?.getAttribute('aria-valuenow')||el?.getAttribute('value')||el?.style.width||''
 if(document.getElementById('tbarouter_username')||document.getElementById('tbarouter_password'))return {state:'Sign in'}
 if(document.readyState!=='complete')return {state:'Loading'}
 let fields={}
 if(page==='overview'){
  for(const [key,id] of Object.entries({model:'model',hardware:'hardv',firmware:'softv',carrier:'operat',network:'typeover',received:'rectrafic',sent:'senttrafic'}))fields[key]=val(id)
  if(!fields.model||!fields.firmware)return {state:'Loading'}
  for(const [key,id] of Object.entries({signal:'rssiprogress',cpu:'cpu',ram:'ram'}))fields[key]=progress(document.getElementById(id))
  for(const tr of document.querySelectorAll('tr')){
   const name=tr.cells[0]?.innerText.trim().toLowerCase()
   if(['cpu','ram','storage'].includes(name))fields[name]=progress(tr.querySelector('[aria-valuenow],progress'))||tr.cells[1]?.innerText.trim().slice(0,10)
  }
 }else if(page==='cellular'){
  for(const [key,id] of Object.entries({band:'band',rssi:'rssii',rsrp:'rsrpp',rsrq:'rsrqq',sinr:'sinrr'}))fields[key]=val(id)
  if(!fields.band&&!fields.rssi&&!fields.rsrp)return {state:'Loading'}
 }else if(page==='devicelist'){
  const leases=[],seen=new Set()
  let rows=0
  for(const tr of document.querySelectorAll('table tr')){
   const cells=Array.from(tr.cells).map(c=>c.innerText.trim().slice(0,60))
   if(cells.length<3||cells.some(v=>/^MAC( address)?$/i.test(v)))continue
   rows++
   const mac=cells.findIndex(v=>/^([a-f0-9]{2}[:-]){5}[a-f0-9]{2}$/i.test(v))
   const ip=cells.find(v=>/^\d{1,3}(\.\d{1,3}){3}$/.test(v))
   if(mac<0||!ip||seen.has(ip))continue
   seen.add(ip)
   const name=mac>0&&cells[mac-1]!==ip?cells[mac-1]:''
   leases.push({name,ip})
  }
  if(!document.querySelector('table')||(!rows&&!/no (data|entries|devices|leases)/i.test(document.body.innerText)))return {state:'Loading'}
  return {state:'Connected',page,leases:leases.slice(0,128),unparsed:rows>0&&!leases.length}
 }else return {state:'Open dashboard'}
 return {state:'Connected',page,fields}
}
