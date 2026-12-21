(async function(){
  try{
    if(location.hash.length>24){
      sessionStorage.setItem('key',location.hash.slice(1))
      history.replaceState(null,'','/')
    }
    const r=await fetch('/panel.js',{headers:{Authorization:'Bearer '+sessionStorage.getItem('key')}})
    if(!r.ok)throw Error()
    const url=URL.createObjectURL(await r.blob())
    try{await import(url)}finally{URL.revokeObjectURL(url)}
  }catch{
    document.querySelector('#live').textContent='Access unavailable'
    document.querySelector('#view').textContent='Open the latest private link from the laptop on the same home Wi-Fi.'
  }
})()
