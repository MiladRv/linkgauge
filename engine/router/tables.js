function inspectRouter(request) {
  const docs=[document]
  for(const doc of docs) for(const frame of doc.querySelectorAll('frame,iframe')){
    try{if(frame.contentDocument&&docs.length<12)docs.push(frame.contentDocument)}catch{}
  }
  const menu=docs.find(doc=>doc.querySelector('#menu_status'))
  if(!menu)return {state:'Sign in'}
  const opts={status:['Status'],guest:['Guest Network'],limits:['Bandwidth Control'],led:['System Tools','LED Control'],reboot:['System Tools','Reboot'],statistics:['System Tools','Statistics'],leases:['DHCP','DHCP Clients List'],reserve:['DHCP','Address Reservation'],wireless:['Wireless','Wireless Statistics'],access:['Access Control'],logs:['System Tools','System Log']}
  const norm=s=>s.replace(/^\s*[-–]\s*/,'').trim().toLowerCase()
  const lookup=s=>Array.from(menu.querySelectorAll('a')).find(el=>norm(el.textContent)===norm(s))
  if(request&&opts[request]){
    let [parent,child]=opts[request],link=lookup(child||parent)
    if(child&&(!link||!link.getClientRects().length)){
      let head=lookup(parent)
      if(!head)return {state:'Unavailable'}
      head.click()
      return {state:'Opening'}
    }
    if(!link)return {state:'Unavailable'}
    link.click()
    return {state:'Ready'}
  }
  const output={state:'Connected'}
  for(const doc of docs){
    if(doc===menu||!doc.body)continue
    const text=doc.body.innerText.trim()
    const table=doc.querySelector('#hostTbl,#stat_table')||Array.from(doc.querySelectorAll('table')).find(t=>/([a-f0-9]{2}[:-]){5}/i.test(t.innerText))
    if(!table||!table.getClientRects().length)continue
    const type=doc.querySelector('#stat_table')?'statistics':doc.querySelector('#hostTbl')?'leases':/Wireless Stations Currently Connected/i.test(text)?'wireless':null
    if(!type)continue
    output.type=type
    output.rows=[]
    if(type==='statistics')output.enabled=!!doc.querySelector('#stat_en:checked')
    for(const tr of table.rows){
      let cells=Array.from(tr.cells).map(c=>c.innerText.trim().slice(0,120)),line=cells.join(' ')
      let mac=line.match(/\b(?:[a-f0-9]{2}[:-]){5}[a-f0-9]{2}\b/i),ip=line.match(/\b192\.168\.1\.\d{1,3}\b/)
      if(!mac||!tr.getClientRects().length)continue
      const row={mac:mac[0],ip:ip?ip[0]:''}
      if(type==='leases')row.name=cells[1]||''
      if(type==='statistics'){
        let pos=cells.findIndex(c=>c.includes(mac[0]))
        let nums=cells.slice(pos+1).map(c=>c.replace(/[, ]/g,'')).filter(c=>/^\d+$/.test(c))
        if(nums.length>=2){row.total=Number(nums[1]);row.bps=nums.length>=4?Number(nums[3]):null}
      }
      output.rows.push(row)
    }
    break
  }
  return output
}
