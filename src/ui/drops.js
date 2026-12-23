// The account UI never receives Twitch credentials, cookies or watch-time events.
;(()=>{
 const panel=$('twitchPanel'),browser=$('useBrowser')
 const auto=$('autoDrops'),status=$('companionStatus')
 let open=false
 auto.checked=localStorage.autoDrops!=='false'
 browser.checked=localStorage.dropsBrowser==='true'
 function update(){
  const channel=active && ids.Twitch
  $('dropsContext').textContent=channel?'Twitch channel · '+channel:'Open a Twitch channel in Switch to watch alongside or use chat.'
  $('twitchChat').disabled=$('watchTwitch').disabled=!channel
  $('watchTwitch').textContent=browser.checked?'Watch in my browser':open?'Show Twitch companion':'Watch alongside Switch'
  $('stopTwitch').hidden=!open
  $('drops').classList.toggle('on',open)
  $('backgroundOption').hidden=browser.checked
  $('dropsHint').textContent=browser.checked?
    'Use the same browser account for sign-in, viewing and inventory. Start playback there and mute that tab if needed. Close it manually when done.':
    auto.checked?'Switch mutes the browser and selects the lowest video quality. A blue dot means video is advancing. ↑ means Twitch reported more watch minutes since the last check.':
    'Open the Twitch window manually. A blue dot means playback is advancing. ↑ means Twitch reported more watch minutes.'
  $('dropsScope').textContent=browser.checked?
    'A separate Twitch player uses extra bandwidth and may show ads. Switch keeps playing as usual.':
    'Twitch may show ads in its player and use extra data. Background viewing may not earn Drops. If progress stalls, try your browser.'
 }
 $('drops').onclick=()=>{update();panel.showModal();bounds()}
 $('closeTwitch').onclick=()=>panel.close()
 panel.onclose=bounds
 function mode(){send('dropsMode',{enabled:auto.checked&&!browser.checked})}
 browser.onchange=auto.onchange=()=>{
  localStorage.dropsBrowser=browser.checked
  localStorage.autoDrops=auto.checked
  mode();update()
 }
 mode()
 for(const [id,action] of Object.entries({signInTwitch:'login',watchTwitch:'watch',stopTwitch:'close',twitchChat:'chat',inventory:'inventory',campaigns:'campaigns'})){
  $(id).onclick=()=>{
   const channel=active?ids.Twitch:''
   if(!channel && (action==='watch'||action==='chat')){update();return}
   panel.close()
   send('twitch',{channel,action,browser:action!=='close'&&browser.checked})
  }
 }
 function indicate(m){
  const button=$('drops'),badge=$('dropsCredit')
  const playing=m.open&&m.playing,progress=playing?m.progress:null
  const state=progress?.State||'checking',percent=progress?.Percent
  const symbol={gain:'↑',complete:'✓',flat:'',none:'–',unknown:'?',checking:'…'}[state]??'?'
  button.dataset.player=playing?'playing':m.open?'waiting':'off'
  badge.dataset.credit=state
  badge.hidden=!playing
  badge.textContent=playing?symbol+(Number.isInteger(percent)?percent+'%':''):''
  const line=[m.text,progress?.Detail].filter(Boolean).join(' · ')
  status.textContent=line
  status.hidden=!line
  button.title=line||'Companion off · Twitch sign-in, Drops and chat'
  button.setAttribute('aria-label','Drops · '+button.title)
 }
 indicate({open:false})
 window.twitchState=m=>{
  open=m.open
  indicate(m)
  update()
 }
})()
