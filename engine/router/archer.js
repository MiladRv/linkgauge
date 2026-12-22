function inspectArcher(request, expanded) {
  // Only navigate visible menu links on explicit request. Never submit forms.
  const menus = {
    status: ['Status'], bands: ['Dual Band Selection'], wireless: ['Wireless', 'Basic Settings'],
    guest: ['Guest Network'], leases: ['DHCP', 'DHCP Clients List'],
    reserve: ['DHCP', 'Address Reservation'], statistics: ['System Tools', 'Statistics'],
    limits: ['Bandwidth Control'], access: ['Access Control'], logs: ['System Tools', 'System Log']
  }
  const visible = e => e.getClientRects().length > 0
  const text = e => String(e.innerText || '').trim().replace(/\s+/g,' ')
  const docs = [document]
  for (const doc of docs) {
    for (const frame of doc.querySelectorAll('iframe,frame')) {
      try {
        if (docs.length < 10 && visible(frame) && frame.contentDocument && !docs.includes(frame.contentDocument))
          docs.push(frame.contentDocument)
      } catch {}
    }
  }
  if (docs.some(doc => Array.from(doc.querySelectorAll('input[type=password]')).some(visible)))
    return {state:'Sign in'}
  const links = docs.flatMap(doc => Array.from(doc.querySelectorAll('a')).filter(visible))
  const find = label => links.find(a => text(a).replace(/^[-–•]\s*/, '').toLowerCase() === label.toLowerCase())
  const menu = find('Status') || find('DHCP') || find('System Tools')
  if (request && Object.hasOwn(menus, request) && menu) {
    const [parent, child] = menus[request]
    const match = find(child || parent)
    if (match) {
      match.click()
      return {state:'Opening'}
    }
    if (!expanded && child && find(parent)) {
      find(parent).click()
      return {state:'Expand'}
    }
    return {state:'Unavailable'}
  }

  const fields = {}
  let leases, counters
  const ipPattern = /^(?:\d{1,3}\.){3}\d{1,3}$/
  for (const doc of docs) {
    for (const table of doc.querySelectorAll('table')) {
      if (!visible(table)) continue
      const rows = Array.from(table.rows).slice(0,260).filter(visible)
        .map(tr => Array.from(tr.cells).filter(td => !td.querySelector('table,input,textarea,select'))
          .map(td => text(td).slice(0,96)))
      for (const row of rows) {
        const key = (row[0] || '').replace(/:$/,'').trim()
        if (row.length !== 2 || !row[1] || !/\d/.test(row[1])) continue
        if (/^Hardware (Version|Revision)$/i.test(key)) fields.hardware = row[1]
        if (/^(Firmware|Software) Version$/i.test(key)) fields.firmware = row[1]
      }
      const header = rows.findIndex(r => r.some(s => /^(Assigned )?IP( Address)?$/i.test(s)) &&
        r.some(s => /^(Client|Device|Host) Name$/i.test(s)))
      if (header >= 0) {
        const ip = rows[header].findIndex(s => /^(Assigned )?IP( Address)?$/i.test(s))
        const name = rows[header].findIndex(s => /^(Client|Device|Host) Name$/i.test(s))
        leases = rows.slice(header+1).filter(r => ipPattern.test(r[ip])).map(r=>({ip:r[ip],name:r[name]||''}))
      }
      // Only report bytes when the unit and total column can be identified.
      const head = rows.findIndex(r => r.some(s => /IP Address/i.test(s)) &&
        r.some(s => /^(Total|Total Bytes)$/i.test(s)))
      if (head < 0) continue
      let col = rows[head].findIndex(v => /^Total Bytes$/i.test(v))
      if (col < 0) {
        const sub = rows[head+1] || []
        if (!/^Packets$/i.test(sub[0]) || !/^Bytes$/i.test(sub[1])) continue
        col = rows[head].findIndex(v=>/^Total$/i.test(v)) + 1
      }
      counters = []
      for (const row of rows.slice(head+1)) {
        const ip = row.join(' ').split(' ').find(s => ipPattern.test(s))
        const value = (row[col] || '').replace(/[, ]/g,'')
        if (ip && /^\d{1,15}$/.test(value)) counters.push({ip,total:Number(value)})
      }
    }
  }
  if (!menu && !Object.keys(fields).length && !leases && !counters) return {state:'Open dashboard'}
  return {state:'Connected',page:'archer',fields,leases,counters}
}
