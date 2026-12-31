// This panel shares the player's layout so native video can't cover the controls.
;(()=>{
 const settings=$('settings')
 const tabs=['Audio','Theme','More']
 let tab=''
 function selectTab(next){
  if(tab==='Theme' && next!=='Theme')restore()
  if(next==='Theme')restore()
  tab=next
  for(const name of tabs){
   $('tab'+name).setAttribute('aria-pressed',String(name===tab))
   $('pane'+name).hidden=name!==tab
  }
  settings.hidden=false
  document.body.classList.add('prefs')
  $('preferences').setAttribute('aria-expanded','true')
  $('audio').setAttribute('aria-expanded',String(tab==='Audio'))
  settings.scrollTop=0
  bounds()
 }
 window.closeSettings=()=>{
  if(tab==='Theme')restore()
  settings.hidden=true;tab=''
  document.body.classList.remove('prefs')
  $('preferences').setAttribute('aria-expanded','false')
  $('audio').setAttribute('aria-expanded','false')
  bounds()
 }
 for(const name of tabs)$('tab'+name).onclick=()=>selectTab(name)
 $('closePrefs').onclick=window.closeSettings
 $('preferences').onclick=()=>settings.hidden?selectTab('Theme'):window.closeSettings()
 $('audio').onclick=()=>tab==='Audio'?window.closeSettings():selectTab('Audio')

 // Gain is independent of the ordinary volume slider and is reset on launch.
 let gain=0,mono=false,normalize=false,queued
 function updateAudio(defer=false){
  const label=(gain>0?'+':'')+gain+' dB'
  $('gain').value=gain
  $('gain').setAttribute('aria-valuetext',label)
  $('level').value=label
  $('audio').textContent=gain?label:'Audio'
  $('audio').classList.toggle('on',!!gain||mono||normalize)
  $('mono').setAttribute('aria-pressed',String(mono))
  $('normalize').setAttribute('aria-pressed',String(normalize))
  $('audioHint').textContent=gain>=6?'High boost can distort loud sounds. Increase gradually.':
   normalize?'Normalize evens out changes in loudness.':'Audio effects last until you quit Switch.'
  clearTimeout(queued)
  const apply=()=>send('audio',{gain,mono,normalize})
  if(defer)queued=setTimeout(apply,110)
  else apply()
 }
 $('gain').oninput=()=>{gain=$('gain').valueAsNumber;updateAudio(true)}
 $('gain').onchange=()=>{gain=$('gain').valueAsNumber;updateAudio()}
 $('mono').onclick=()=>{mono=!mono;updateAudio()}
 $('normalize').onclick=()=>{normalize=!normalize;updateAudio()}
 $('resetAudio').onclick=()=>{gain=0;mono=normalize=false;updateAudio()}
 window.audioShortcut=k=>{
  if(k==='arrowup'||k==='arrowdown'){
   gain=Math.min(32,Math.max(-32,gain+(k==='arrowup'?1:-1)));updateAudio(true)
  }else if(k==='m')$('mono').click()
  else if(k==='u')$('mute').click()
  else if(k==='0'||k===')')$('resetAudio').click()
  else return false
  return true
 }

 // FRAME's palette and contrast adjustment. Keep the user's exact hex value.
 const presets={Lime:'#c3ff53',Violet:'#a78bfa',Pink:'#ff509d',Coral:'#ff7968',Amber:'#ffbd55',Mint:'#4ee6b4',Sky:'#59caff',Blue:'#779bff'}
 const valid=s=>/^#[0-9a-f]{6}$/i.test(s)
 const root=document.documentElement
 let saved=valid(localStorage.accent)?localStorage.accent:presets.Violet
 let black=localStorage.amoled==='true'
 function readable(hex){
  const channels=hex.slice(1).match(/../g).map(c=>parseInt(c,16))
  for(let step=0;step<=100;step++){
   const values=channels.map(n=>Math.round(n+(255-n)*step/100))
   const [r,g,b]=values.map(n=>n<11?n/3294.6:((n/255+.055)/1.055)**2.4)
   if(.2126*r+.7152*g+.0722*b>=.245)return '#'+values.map(n=>n.toString(16).padStart(2,'0')).join('')
  }
 }
 const palette=Object.entries(presets).map(([name,color])=>{
  const button=document.createElement('button')
  button.title=name;button.setAttribute('aria-label',name)
  button.style.backgroundColor=color;button.onclick=()=>choose(color)
  $('palette').append(button)
  return {button,color,name}
 })
 function choose(color,editing=false){
  const ok=valid(color)
  $('saveTheme').disabled=!ok
  $('accentHex').setAttribute('aria-invalid',String(!ok))
  if(!ok){$('colorHint').textContent='Enter six hexadecimal digits.';return}
  color=color.toLowerCase()
  const accent=readable(color)
  root.style.setProperty('--accent',accent)
  $('accentPicker').value=color
  if(!editing)$('accentHex').value=color.toUpperCase()
  for(const item of palette)item.button.setAttribute('aria-pressed',String(item.color===color))
  $('accentName').value=palette.find(item=>item.color===color)?.name||'Custom'
  $('colorHint').textContent=accent===color?'Save to keep this look on this PC.':'This shade is lightened for contrast.'
 }
 function preview(color,amoled){
  $('amoled').checked=amoled
  root.classList.toggle('amoled',amoled)
  send('frameColor',{black:amoled})
  choose(color)
 }
 function restore(){preview(saved,black)}
 $('amoled').onchange=()=>preview($('accentPicker').value,$('amoled').checked)
 $('accentPicker').oninput=()=>choose($('accentPicker').value)
 $('accentHex').oninput=()=>choose('#'+$('accentHex').value.trim().replace(/^#/,''),true)
 $('resetTheme').onclick=()=>preview(presets.Violet,false)
 $('cancelTheme').onclick=window.closeSettings
 $('saveTheme').onclick=()=>{
  saved=$('accentPicker').value;black=$('amoled').checked
  localStorage.accent=saved;localStorage.amoled=black
  window.closeSettings()
 }
 restore()

 let delay=0,visible=true,opening=false
 function showDelay(){$('delay').value=(delay>0?'+':'')+delay.toFixed(2)+' s'}
 function showSubs(){
  $('showSubs').textContent=visible?'Hide':'Show'
  $('showSubs').setAttribute('aria-pressed',String(visible))
 }
 window.syncSubtitles=enabled=>{
  for(const id of ['openSubs','showSubs','earlier','later'])$(id).disabled=!enabled
  $('subState').textContent=enabled?'Adjust timing in quarter-second steps.':'Open a stream to add subtitles.'
  delay=0;visible=true;opening=false;showDelay();showSubs()
 }
 window.syncSubtitles(!!active)
 $('openSubs').onclick=()=>{opening=true;send('subtitle',{action:'open'})}
 $('showSubs').onclick=()=>{
  visible=!visible;showSubs()
  send('subtitle',{action:visible?'show':'hide'})
 }
 for(const [id,amount] of [['earlier',-.25],['later',.25]]){
  $(id).onclick=()=>{delay+=amount;showDelay();send('subtitle',{action:'delay',delay})}
 }
 $('shield').onchange=()=>{
  $('shield').disabled=true
  send('shield',{action:$('shield').checked?'on':'off'})
 }
 window.settingsMessage=m=>{
  if(m.type==='shield'){
   $('shield').disabled=!m.available
   $('shield').checked=!!m.enabled
   $('shieldState').textContent=!m.available?'Extension unavailable.':m.enabled?'Web filtering is on.':'Web filtering is off.'
  }else if(m.type==='subtitle'){
   $('subState').textContent=m.text
   if(m.opened ?? ((m.action?m.action==='open':opening)&&/\.(srt|vtt)$/i.test(m.text))){
    visible=true;delay=0;showDelay();showSubs()
   }
   if(!m.action||m.action==='open')opening=false
  }
 }
 send('shield',{action:'get'})

 const limit=20
 let recent=[],recordedSession=-1
 try{
  const stored=JSON.parse(localStorage.recentChannels||'[]')
  if(Array.isArray(stored))recent=stored.filter(name=>typeof name==='string').slice(0,limit)
 }catch{/* Ignore a malformed list without interrupting playback. */}
 function showRecent(){
  const list=$('recentChannels')
  list.replaceChildren()
  $('clearHistory').disabled=!recent.length
  if(!recent.length){
   const note=document.createElement('p')
   note.textContent='Channels you watch appear here on this PC.'
   list.append(note)
  }
  for(const name of recent){
   const row=document.createElement('div'),watch=document.createElement('button'),remove=document.createElement('button')
   row.className='entry'
   watch.className='watch';watch.textContent=name;watch.title=name
   watch.onclick=()=>{window.closeSettings();openChannel(name)}
   remove.className='remove';remove.textContent='✕';remove.setAttribute('aria-label','Remove '+name+' from recent channels')
   remove.onclick=()=>{
    const index=recent.indexOf(name)
    saveRecent(recent.filter(x=>x!==name))
    offerUndo('Removed '+name+' from recent channels.',()=>{
     if(recent.includes(name))return
     recent.splice(index,0,name);saveRecent(recent)
    })
   }
   row.append(watch,remove);list.append(row)
  }
 }
 function saveRecent(items){
  if(testing)return
  recent=[...new Set(items)].slice(0,limit)
  localStorage.recentChannels=JSON.stringify(recent)
  showRecent()
 }
 window.rememberChannel=(name,id)=>{
  if(testing||recordedSession===id)return
  recordedSession=id
  saveRecent([name,...recent])
 }
 $('clearHistory').onclick=()=>{
  const previous=recent
  saveRecent([])
  offerUndo('Cleared recent channels.',()=>saveRecent([...recent,...previous]))
 }
 showRecent()
})()
