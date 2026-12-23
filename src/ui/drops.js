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
  $('drops').title=open?'Twitch companion open · Check Inventory for credit':'Twitch sign-in, Drops and chat'
  $('backgroundOption').hidden=browser.checked
  $('dropsHint').textContent=browser.checked?
    'Use the same browser account for sign-in, viewing and inventory. Start playback there and mute that tab if needed. Close it manually when done.':
    auto.checked?'The muted player starts at the lowest available video quality during Twitch playback. Use Check inventory to confirm Drops progress.':
    'Open the muted Twitch window manually. Check inventory for progress.'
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
 window.twitchState=m=>{
  open=m.open
  status.textContent=m.text||''
  status.hidden=!m.text
  update()
 }
})()
