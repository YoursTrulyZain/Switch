const $=id=>document.getElementById(id), send=(type,data={})=>chrome.webview.postMessage({type,...data})
window.onerror=(msg,file,line)=>send('log',{text:msg+' '+line})
const dialog=document.querySelector('dialog'), sources=['Twitch','YouTube','Kick']
let links=JSON.parse(localStorage.links||'{}'), favorites=JSON.parse(localStorage.saved||'[]')
let active='', ids={Twitch:'',YouTube:'',Kick:''},paused=false,testing=false,offline=false
let session=0,playing=[],found={}
function lights(){
 for(const p of sources){
  const b=$(p), r=found[p], candidate=r?.origin==='candidate'
  let state=playing.includes(p)?'live':r?.state
  if(!state && active && ids.Twitch && p!=='Twitch')state='checking'
  if(state==='live' && candidate)state='match'
  const label={live:'Live',match:'Live · matching name only. Click to review',offline:'Offline',missing:'No channel found',unknown:'Could not check',checking:'Checking…'}[state]
  const origin={candidate:'Matching name',profile:'Twitch profile',saved:'Linked'}[r?.origin]
  const detail=[label,r?.name,r?.id||ids[p],origin].filter(Boolean).join(' · ')
  b.dataset.state=state||''
  b.title=detail||'Link '+p
  b.setAttribute('aria-label',p+' '+b.title)
  if(testing && r)send('log',{text:p+' indicator '+state+' '+r.id})
 }
}
const key=()=>ids.Twitch|| (ids.Kick?'https://kick.com/'+ids.Kick:'https://youtube.com/'+(ids.YouTube.startsWith('@')||ids.YouTube.includes('/')?ids.YouTube.replace(/^legacy\//,''):'watch?v='+ids.YouTube))
function parse(input,source='Twitch'){
 let id=input.trim()
 if(/^(https?:\/\/|www\.|(?:twitch\.tv|kick\.com|youtube\.com|youtu\.be)\/)/i.test(id)){
  const u=new URL(id.match(/^https?:/i)?id:'https://'+id), host=u.hostname.replace(/^(www|m)\./,''),parts=u.pathname.split('/')
  source=({'twitch.tv':'Twitch','kick.com':'Kick','youtube.com':'YouTube','youtu.be':'YouTube'})[host]
  id=parts[1]=='watch'?u.searchParams.get('v'):parts[1]=='live'?parts[2]:parts[1]
  if(source==='YouTube' && host!=='youtu.be' && !['watch','live'].includes(parts[1]) && !parts[1].startsWith('@'))
   id=['channel','user','c'].includes(parts[1])?parts.slice(1,3).join('/'):'legacy/'+parts[1]
 }
 if(!id||id.includes('..')||!({Twitch:/^[a-zA-Z0-9_]{1,25}$/,Kick:/^[a-zA-Z0-9_-]{1,50}$/,YouTube:/^(@[\w.-]{1,60}|[a-zA-Z0-9_-]{11}|channel\/UC[\w-]{22}|(user|c|legacy)\/[\w.-]{1,80})$/})[source]?.test(id))throw Error('Invalid channel or stream link')
 return [source,source=='YouTube'?id:id.toLowerCase()]
}
const strip=$('favorites'),tiles=new Map(),requested=new Set()
const savedStates=new Map()
function refreshFavorites(onlyNew=false){
 for(const name of favorites){
  if(requested.has(name)||(onlyNew&&savedStates.has(name)))continue
  try{
   const [platform,id]=parse(name)
   requested.add(name)
   send('savedStatus',{name,platform,id})
  }catch{requested.delete(name)}
 }
}
function orderFavorites(){
 const sorted=[...favorites].sort((a,b)=>Number(savedStates.get(b)==='live')-Number(savedStates.get(a)==='live'))
 for(const [i,name] of sorted.entries()){
  const b=tiles.get(name)
  if(strip.children[i]!==b)strip.insertBefore(b,strip.children[i])
 }
}
function showStatus(name,b){
 const state=savedStates.get(name)||'checking'
 const label={live:'Live',offline:'Offline',missing:'Channel unavailable',unknown:'Status unavailable',checking:'Checking…'}[state]
 b.dataset.presence=state
 b.title=name+' · '+label
 b.setAttribute('aria-label','Watch '+name+' · '+label)
}
function setPortrait(b,url){
 if(!url || !url.startsWith('https://static-cdn.jtvnw.net/'))return
 const img=new Image()
 img.alt=''
 img.onload=()=>{b.querySelector('img')?.remove();b.append(img)}
 img.onerror=()=>localStorage.removeItem('portrait:'+b.dataset.login)
 img.src=url
}
const portraits=new IntersectionObserver(entries=>{
 for(const e of entries){
  if(!e.isIntersecting)continue
  const b=e.target,login=b.dataset.login
  portraits.unobserve(b)
  b.dataset.exposed='true'
  const cached=JSON.parse(localStorage.getItem('portrait:'+login)||'null')
  if(cached)setPortrait(b,cached.url)
 }
},{root:strip,rootMargin:'0px 60px'})
function arrows(){
 const overflow=strip.scrollWidth>$('rail').clientWidth+1
 $('back').hidden=$('forward').hidden=!overflow
 $('back').disabled=strip.scrollLeft<=1
 $('forward').disabled=strip.scrollLeft+strip.clientWidth>=strip.scrollWidth-1
}
new ResizeObserver(arrows).observe($('rail'))
strip.onscroll=arrows
strip.onwheel=e=>{
 if(e.ctrlKey||Math.abs(e.deltaX)>=Math.abs(e.deltaY)||strip.scrollWidth<=strip.clientWidth)return
 e.preventDefault()
 strip.scrollLeft+=e.deltaY*(e.deltaMode?16:1)
}
for(const [id,dir] of [['back',-1],['forward',1]]){
 $(id).onclick=()=>strip.scrollBy({left:dir*Math.max(48,strip.clientWidth-48),behavior:'smooth'})
}
function rebuildFavorites(){
 const left=strip.scrollLeft
 portraits.disconnect();tiles.clear()
 $('saved').replaceChildren();strip.replaceChildren()
 for(const name of favorites){
  const b=document.createElement('button')
  const twitch=/^[a-zA-Z0-9_]{1,25}$/.test(name)
  b.textContent=twitch?name.slice(0,2).toUpperCase():name.includes('kick.com/')?'K':'YT'
  showStatus(name,b)
  b.onclick=()=>openChannel(name)
  strip.append(b);tiles.set(name,b);$('saved').append(new Option(name,name))
  if(twitch){b.dataset.login=name;portraits.observe(b)}
 }
 orderFavorites();strip.scrollLeft=left;arrows()
 for(const name of savedStates.keys())if(!tiles.has(name))savedStates.delete(name)
 refreshFavorites(true)
}
function render(){
 for(const [name,b] of tiles){
  const selected=!!active&&name===key()
  b.setAttribute('aria-current',String(selected))
  if(selected)b.scrollIntoView({inline:'nearest',block:'nearest'})
 }
 $('save').textContent=active&&favorites.includes(key())?'★ Saved':'☆ Save'
 for(const p of sources){
  $(p).classList.toggle('on',p===active)
 }
 lights()
}
function openChannel(value){
 try{
  const [p,id]=parse(value)
  found={}
  ids={Twitch:'',YouTube:'',Kick:'',[p]:id}
  if(p==='Twitch' && Object.hasOwn(links,id))Object.assign(ids,links[id])
  play(p)
 }catch(e){$('status').textContent=e.message}
}
function play(p){
 playing=[];session++
 active=p;paused=false;updatePause()
 $('retry').hidden=true
 window.syncSubtitles?.(true)
 $('channel').textContent=ids[p];$('query').value=key()
 $('headline').textContent='Opening '+ids[p];$('hint').textContent='Preparing video…'
 $('quality').disabled=p==='YouTube'
 const playback={...ids}
 if(p==='Twitch')for(const k of ['Kick','YouTube'])if(found[k]?.origin==='profile')playback[k]=''
 send('play',{...playback,session,source:p,warm:$('warm').checked,quality:$('quality').value})
 chat(ids.Twitch);render();bounds()
}
$('search').onsubmit=e=>{e.preventDefault();openChannel($('query').value);$('query').blur()}
let undoTimer
function offerUndo(text,restore){
 clearTimeout(undoTimer)
 $('undoMessage').textContent=text
 $('undoBar').hidden=false
 const dismiss=()=>{$('undoBar').hidden=true;$('undo').onclick=null}
 $('undo').onclick=()=>{clearTimeout(undoTimer);dismiss();restore()}
 undoTimer=setTimeout(dismiss,10000)
}
function saveFavorites(){
 localStorage.saved=JSON.stringify(favorites);rebuildFavorites();render()
}
$('save').onclick=()=>{
 if(!active)return $('query').focus()
 const name=key(),index=favorites.indexOf(name)
 if(index<0)favorites.unshift(name)
 else{
  favorites.splice(index,1)
  offerUndo('Removed '+name+' from saved channels.',()=>{
   if(favorites.includes(name))return
   favorites.splice(index,0,name);saveFavorites()
  })
 }
 saveFavorites()
}
$('links').onclick=()=>{
 $('tw').value=ids.Twitch;$('yt').value=ids.YouTube;$('ki').value=ids.Kick
 $('error').textContent='';dialog.showModal();bounds()
}
$('cancel').onclick=()=>dialog.close()
dialog.onclose=()=>bounds()
$('warm').checked=localStorage.warm!=='false'
$('edit').onsubmit=e=>{
 e.preventDefault()
 try{
  const read=(field,p)=>{
   if(!$(field).value.trim())return ''
   const [type,id]=parse($(field).value,p);if(type!==p)throw Error('Expected '+p)
   return id
  }
  const tw=read('tw','Twitch')
  if(!tw)throw Error('Enter a Twitch channel')
  links={...links,[tw]:{YouTube:read('yt','YouTube'),Kick:read('ki','Kick')}}
  localStorage.links=JSON.stringify(links);localStorage.warm=$('warm').checked
  dialog.close();openChannel(tw)
 }catch(e){$('error').textContent=e.message}
}
sources.forEach(p=>$(p).onclick=()=>{
 const r=found[p]
 if(r?.origin==='candidate' && r.state!=='missing'){
  $('links').click()
  $(p==='Kick'?'ki':'yt').value=r.id
  $('error').textContent='Name match only. Confirm that '+(r.name||r.id)+' on '+p+' is the same creator before saving.'
 }else if(ids[p] && r?.state!=='offline' && r?.state!=='missing')play(p)
 else $('links').click()
})
$('quality').onchange=()=>{if(active)play(active)}
$('pin').onclick=()=>send('pin',{value:$('pin').classList.toggle('on')})
$('toggle').onclick=()=>{
 if(! $('settings').hidden){window.closeSettings?.();return}
 const chatPane=document.querySelector('aside');chatPane.hidden=!chatPane.hidden;bounds()
}
function updatePause(){
 $('pause').textContent=paused?'▶':'Ⅱ'
 $('pause').setAttribute('aria-label',paused?'Resume':'Pause')
}
function resetPlayer(){
 session++;playing=[];found={};paused=false;active=''
 chat('');updatePause();window.syncSubtitles?.(false)
 $('status').className='';$('retry').hidden=true
 $('quality').disabled=false
 render()
}
function ended(text){
 const p=active
 if(!p)return
 resetPlayer()
 $('headline').textContent=ids[p]
 $('status').textContent='Stopped'
 $('hint').textContent=text
 $('retry').hidden=false
 $('retry').onclick=()=>play(p)
}
$('stop').onclick=()=>{
 send('stop');resetPlayer();$('status').textContent='Ready'
 $('headline').textContent='What’s on?';$('hint').textContent='Enter a channel above or choose a saved stream.'
 $('channel').textContent='Player'
}
$('pause').onclick=()=>{if(active){paused=!paused;send('pause');updatePause()}}
$('volume').value=localStorage.volume||65
let last=65
$('volume').oninput=()=>{
 let value=+$('volume').value
 if(value)last=value
 $('mute').textContent=value?'Mute':'Unmute'
 $('volume').title='Volume '+value+'%'
 if(!testing)localStorage.volume=value
 send('volume',{value})
}
$('mute').onclick=()=>{$('volume').value=+$('volume').value?0:last;$('volume').oninput()}
$('full').onclick=()=>{
 const full=document.body.classList.toggle('full')
 $('full').setAttribute('aria-pressed',String(full))
 $('full').title=full?'Exit fullscreen (Esc)':'Fullscreen (F)'
 $('full').setAttribute('aria-label',full?'Exit fullscreen':'Fullscreen')
 $('full').textContent=full?'⤡':'⛶'
 $('full').blur()
 send('full');bounds()
}
document.onkeydown=e=>{
 if(dialog.open||$('updates').open||$('twitchPanel').open)return
 const k=e.key.toLowerCase()
 if(k==='escape'){
  if(!$('settings').hidden)window.closeSettings?.()
  else if(document.body.classList.contains('full'))$('full').click()
  else e.target.blur()
  return
 }
 if(e.ctrlKey&&k==='k'){
  e.preventDefault()
  if(document.body.classList.contains('full'))$('full').click()
  $('query').focus();$('query').select();return
 }
 if(e.altKey&&e.shiftKey&&window.audioShortcut?.(k)){e.preventDefault();return}
 if(e.altKey||e.ctrlKey||e.metaKey||e.target.matches('select,input:not([type=range])'))return
 if(k==='arrowup'||k==='arrowdown'){
  if(e.target.matches('input[type=range]'))return
  e.preventDefault()
  $('volume').value=+$('volume').value+(k==='arrowup'?5:-5)
  $('volume').oninput();return
 }
 if(e.key===' '&&e.target.tagName==='BUTTON')return
 const id={' ':'pause',k:'pause',m:'mute',f:'full',c:'toggle'}[k]
 if(id){e.preventDefault();$(id).click()}
}
function bounds(){
 const r=$('screen').getBoundingClientRect(),d=devicePixelRatio
 send('bounds',{x:r.x*d,y:r.y*d,w:(dialog.open||$('updates').open||$('twitchPanel').open)?0:r.width*d,h:r.height*d})
}
new ResizeObserver(bounds).observe($('screen'))
window.onresize=bounds
chrome.webview.addEventListener('message',({data:m})=>{
 if(m.type==='companion')return window.twitchState?.(m)
 if(m.type==='windowState')return window.syncFrame?.(m)
 if(m.type==='update')return window.syncUpdates?.(m)
 if(m.type==='savedStatus'){
  requested.delete(m.name)
  const b=tiles.get(m.name)
  if(!b)return
  savedStates.set(m.name,m.state)
  showStatus(m.name,b);orderFavorites()
  if(m.url){
   localStorage.setItem('portrait:'+m.name,JSON.stringify({url:m.url,time:Date.now()}))
   if(b.dataset.exposed && b.querySelector('img')?.src!==m.url)setPortrait(b,m.url)
  }
  return
 }
 if(m.session!==undefined && m.session!==session)return
 if(m.type==='ended')return ended(m.text||'Stream ended.')
 if(m.type==='status'&&m.live&&active&&!testing)window.rememberChannel?.(key(),session)
 if(m.type==='shield'||m.type==='subtitle')return window.settingsMessage?.(m)
 if(m.type==='available'){playing=m.sources;return lights()}
 if(m.type==='source'){
  found[m.platform]=m
  if(m.origin!=='candidate')ids[m.platform]=m.id
  else ids[m.platform]=''
  return lights()
 }
 if(m.type==='test'){testing=true;offline=m.offline;links={};$('volume').value=0;$('volume').oninput();$('warm').checked=true;openChannel(m.channel)}
 else{
  $('status').textContent=m.text;$('status').classList.toggle('live',!!m.live)
  $('hint').textContent=m.text
 }
})
rebuildFavorites();render();$('volume').oninput();send('ready')
setInterval(refreshFavorites,60000)
