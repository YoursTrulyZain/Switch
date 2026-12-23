// The account UI never receives Twitch credentials, cookies or watch-time events.
;(()=>{
 const panel=$('twitchPanel'),browser=$('useBrowser')
 let open=false
 browser.checked=localStorage.dropsBrowser==='true'
 function update(){
  const channel=active && ids.Twitch
  $('dropsContext').textContent=channel?'Twitch channel · '+channel:'Open a Twitch channel in Switch to watch alongside or use chat.'
  $('twitchChat').disabled=$('watchTwitch').disabled=!channel
  $('watchTwitch').textContent=browser.checked?'Watch in my browser':open?'Show Twitch companion':'Watch alongside Switch'
  $('stopTwitch').hidden=!open
  $('drops').classList.toggle('on',open)
  $('drops').title=open?'Twitch companion open · Check Inventory for credit':'Twitch sign-in, Drops and chat'
  $('dropsHint').textContent=browser.checked?
    'Use the same browser account for sign-in, viewing and inventory. Start playback there and mute that tab if needed. Close it manually when done.':
    'Sign in, then play the same eligible channel in the muted Twitch window. Check Inventory for progress. Switch playback alone does not report watch time.'
  $('dropsScope').textContent=browser.checked?
    'A separate Twitch player uses extra bandwidth and may show ads. Switch keeps playing as usual.':
    'Experimental Twitch window. Uses a separate sign-in and extra bandwidth. Twitch may show ads there. If login or progress fails, try your browser.'
 }
 $('drops').onclick=()=>{update();panel.showModal();bounds()}
 $('closeTwitch').onclick=()=>panel.close()
 panel.onclose=bounds
 browser.onchange=()=>{localStorage.dropsBrowser=browser.checked;update()}
 for(const [id,action] of Object.entries({signInTwitch:'login',watchTwitch:'watch',stopTwitch:'close',twitchChat:'chat',inventory:'inventory',campaigns:'campaigns'})){
  $(id).onclick=()=>{
   const channel=active?ids.Twitch:''
   if(!channel && (action==='watch'||action==='chat')){update();return}
   panel.close()
   send('twitch',{channel,action,browser:action!=='close'&&browser.checked})
  }
 }
 window.twitchState=m=>{open=m.open;update()}
})()
