// State comes from Windows, including changes made by the native drag region.
;(()=>{
 const maximize=$('maximize')
 for(const [id,action] of Object.entries({minimize:'minimize',maximize:'maximize',closeApp:'close'})){
  $(id).onclick=()=>{ $(id).blur();send('window',{action}) }
 }
 $('windowFull').onclick=()=>{ $('windowFull').blur();$('full').click() }
 window.syncFrame=({maximized})=>{
  maximize.classList.toggle('restored',maximized)
  maximize.title=maximized?'Restore down':'Maximize'
  maximize.setAttribute('aria-label',maximize.title)
  bounds()
 }
 const panel=$('updates'),button=$('updateButton'),action=$('updateAction')
 button.onclick=()=>{panel.showModal();bounds()}
 $('dismissUpdate').onclick=()=>panel.close()
 panel.onclose=bounds
 action.onclick=()=>send('update',{action:action.dataset.action})
 let shown
 window.syncUpdates=({state,current,latest,changes=[],percent=0,message,busy})=>{
  const available=state==='available'||state==='ready'
  button.classList.toggle('available',available)
  button.title=available?'Update available · v'+latest:'Updates · v'+current
  button.setAttribute('aria-label',button.title)
  $('updateTitle').textContent=$('drops')?'Drops Lab updates':'Switch updates'
  $('version').textContent='Installed  ·  v'+current
  $('updateText').textContent=message||({
   checking:'Checking GitHub…',current:'You’re up to date.',
   available:'Version '+latest+' is available.',
   downloading:percent===100?'Verifying update…':'Downloading v'+latest+' · '+percent+'%',
   ready:'Version '+latest+' is verified. Restart Switch to install it.',
   installing:'Restarting Switch…'
  })[state]||'Could not check for updates.'
  $('download').hidden=state!=='downloading'
  $('download').value=percent
  $('notes').hidden=!changes.length||!latest
  if(shown!==latest){
   shown=latest
   $('notesTitle').textContent='What’s new in v'+latest
   $('changes').replaceChildren(...changes.map(change=>{
    const item=document.createElement('li')
    item.textContent=change
    return item
   }))
  }
  action.disabled=!!busy||state==='installing'
  action.dataset.action=state==='ready'?'install':state==='available'?'download':'check'
  action.textContent={install:'Restart & install',download:'Download update',check:'Check now'}[action.dataset.action]
 }
 send('update',{action:'init'})
})()
