const assert=require('node:assert/strict')
const vm=require('node:vm')
const fs=require('node:fs')
const controls={},sent=[]
function element(id){
 return controls[id]??={click(){this.onclick()},dataset:{},value:'',classList:{toggle(){},remove(){}},setAttribute(){},replaceChildren(){},getBoundingClientRect(){return {x:0,y:0,width:100,height:100}},showModal(){this.open=true}}
}
let receive
const context={window:{},document:{getElementById:element,querySelector:element},devicePixelRatio:1,URL,setInterval(){},
 localStorage:{links:JSON.stringify({creator:{YouTube:'@Saved',Kick:''}})},
 IntersectionObserver:class{disconnect(){}},ResizeObserver:class{observe(){}},chat(){},chrome:{webview:{postMessage:m=>sent.push(m),addEventListener:(_,fn)=>receive=fn}}}
vm.runInNewContext(fs.readFileSync('src/ui/app.js','utf8'),context)
context.openChannel('creator')
const first=sent.find(m=>m.type==='play')
assert.equal(first.YouTube,'@Saved')
function source(platform,id,origin,state,session=first.session){
 receive({data:{type:'source',session,platform,id,origin,state}})
}
source('YouTube','@Saved','saved','offline')
source('Kick','creator','candidate','live')
assert.equal(controls.YouTube.dataset.state,'offline')
assert.equal(controls.Kick.dataset.state,'match')
controls.Kick.onclick()
assert.equal(controls.dialog.open,true)
assert.equal(sent.filter(m=>m.type==='play').length,1)
context.openChannel('next')
source('Kick','creator','candidate','live')
assert.equal(controls.Kick.dataset.state,'checking')
source('YouTube','@Other','profile','live',first.session+1)
assert.equal(controls.YouTube.dataset.state,'live')
controls.YouTube.onclick()
assert.equal(sent.filter(m=>m.type==='play').at(-1).YouTube,'@Other')
console.log('PASS saved link, offline indicator, review prompt, stale result, discovered source playback request')

