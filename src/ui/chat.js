let disconnect=()=>{}
function chat(channel){
 disconnect()
 disconnect=()=>{}
 const area=$('messages'),state=$('chatstate'),meta=$('meta')
 area.replaceChildren()
 state.textContent=channel?'Joining #'+channel+'…':'Open a Twitch channel to read chat.'
 meta.textContent='Read only · 7TV / BTTV / FFZ'
 if(!channel || offline)return
 let ws,closed=false,retry,room='',first=true
 const catalogue=new Map(),pending=[],abort=new AbortController()
 // Coalesce busy rooms into a single layout pass. Keep only recent messages
 // while the pane is hidden, without decoding offscreen emotes.
 const flush=setInterval(()=>{
  if(!pending.length||document.hidden||!area.clientHeight)return
  const bottom=area.scrollHeight-area.scrollTop-area.clientHeight<70
  const batch=document.createDocumentFragment()
  for(const args of pending.splice(0,40))batch.append(message(...args))
  area.append(batch)
  while(area.childElementCount>300)area.firstChild.remove()
  if(bottom)area.scrollTop=area.scrollHeight
 },100)
 disconnect=()=>{closed=true;clearInterval(flush);clearTimeout(retry);abort.abort();ws?.close()}
 function report(text){if(testing)send('log',{text})}
 async function load(provider,url,channelSet=false){
  try{
   const res=await fetch(url,{signal:abort.signal})
   if(!res.ok)return
   const data=await res.json()
   const add=(name,url,overlay=false)=>{
    if(!catalogue.get(name)?.channelSet || channelSet)catalogue.set(name,{url,provider,overlay,channelSet})
   }
   if(provider==='7TV'){
    for(const e of (data.emote_set||data).emotes||[])add(e.name,'https://cdn.7tv.app/emote/'+e.id+'/2x.webp',!!(e.flags&1)||!!(e.data?.flags&256))
   }else if(provider==='BTTV'){
    for(const e of Array.isArray(data)?data:[...data.channelEmotes,...data.sharedEmotes])
     add(e.code,'https://cdn.betterttv.net/emote/'+e.id+'/2x',!!e.modifier)
   }else{
    for(const set of Object.values(data.sets))for(const e of set.emoticons)
     add(e.name,'https://cdn.frankerfacez.com/emote/'+e.id+(e.animated?'/animated':'')+'/2')
   }
   if(!closed)meta.textContent='Read only · '+catalogue.size+' custom emotes'
   report(provider+' '+channelSet+' '+catalogue.size)
  }catch{report(provider+' unavailable')}
 }
 load('7TV','https://7tv.io/v3/emote-sets/global')
 load('BTTV','https://api.betterttv.net/3/cached/emotes/global')
 load('FFZ','https://api.frankerfacez.com/v1/set/global')
 function message(tags,login,text){
  if(first){first=false;report('Chat received')}
  const row=document.createElement('div'),name=document.createElement('b')
  row.dataset.user=login;row.dataset.id=tags.id
  if($('time').classList.contains('on')){
   const stamp=document.createElement('time')
   stamp.textContent=new Date().toLocaleTimeString([],{hour:'2-digit',minute:'2-digit'})
   row.append(stamp)
  }
  name.textContent=(tags['display-name']||login)+': '
  name.style.color=/^#[\da-f]{6}$/i.test(tags.color)?tags.color:'#c8aaff'
  row.append(name)
  const native=new Map(),chars=Array.from(text)
  for(const group of (tags.emotes||'').split('/')){
   const [id,ranges]=group.split(':')
   if(!ranges)continue
   const [a,b]=ranges.split(',')[0].split('-').map(Number)
   native.set(chars.slice(a,b+1).join(''),{provider:'Twitch',url:'https://static-cdn.jtvnw.net/emoticons/v2/'+id+'/default/dark/2.0'})
  }
  let last=null
  for(const token of text.split(/(\s+)/)){
   const em=native.get(token)||catalogue.get(token)
   if(!em){row.append(token);if(token.trim())last=null;continue}
   const img=new Image()
   img.loading='lazy';img.decoding='async';img.src=em.url;img.alt=token;img.title=token+' · '+em.provider
   img.onerror=()=>img.replaceWith(token)
   if(em.overlay&&last){img.style.cssText='position:absolute;inset:0;margin:auto;max-width:100%';last.append(img)}
   else{last=document.createElement('span');last.style.cssText='display:inline-block;position:relative';last.append(img);row.append(last)}
  }
  return row
 }
 function line(raw){
  if(raw.startsWith('PING'))return ws.send(raw.replace('PING','PONG'))
  const tags={}
  if(raw.startsWith('@')){
   const end=raw.indexOf(' ')
   for(const t of raw.slice(1,end).split(';')){const [k,v]=t.split('=');tags[k]=v}
   raw=raw.slice(end+1)
  }
  const [,nick,cmd,,text]=raw.match(/^:([^! ]+)\S* (\w+) (\S+)(?: :(.*))?/)||[]
  if(cmd==='ROOMSTATE' && !room && /^\d+$/.test(tags['room-id'])){
   room=tags['room-id']
   load('7TV','https://7tv.io/v3/users/twitch/'+room,true)
   load('BTTV','https://api.betterttv.net/3/cached/users/twitch/'+room,true)
   load('FFZ','https://api.frankerfacez.com/v1/room/id/'+room,true)
  }
  if(cmd==='JOIN'||cmd==='ROOMSTATE'){state.textContent='#'+channel;report('Joined '+channel)}
  if(cmd==='PRIVMSG'&&text){
   pending.push([tags,nick,text])
   if(pending.length>120)pending.shift()
  }
  if(cmd==='CLEARMSG'||cmd==='CLEARCHAT'){
   for(let i=pending.length-1;i>=0;i--){
    if(cmd==='CLEARMSG'?pending[i][0].id===tags['target-msg-id']:!text||pending[i][1]===text)pending.splice(i,1)
   }
  }
  if(cmd==='CLEARMSG'||cmd==='CLEARCHAT')for(const row of [...area.children]){
   if(cmd==='CLEARMSG'?row.dataset.id===tags['target-msg-id']:!text||row.dataset.user===text)row.remove()
  }
  if(cmd==='RECONNECT')ws.close()
 }
 function connect(){
  ws=new WebSocket('wss://irc-ws.chat.twitch.tv:443')
  ws.onopen=()=>{
   for(const s of ['CAP REQ :twitch.tv/tags twitch.tv/commands','PASS SCHMOOPIIE','NICK justinfan'+Math.floor(10000+Math.random()*80000),'JOIN #'+channel])ws.send(s+'\r\n')
  }
  ws.onmessage=e=>{if(!closed)e.data.split('\r\n').forEach(line)}
  ws.onclose=()=>{if(!closed){state.textContent='Reconnecting…';retry=setTimeout(connect,5000)}}
 }
 connect()
}
document.getElementById('size').onclick=()=>{const a=$('messages');a.style.fontSize=a.style.fontSize==='17px'?'14px':'17px'}
document.getElementById('time').onclick=()=>$('time').classList.toggle('on')
