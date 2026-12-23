const assert=require('node:assert/strict')
const vm=require('node:vm')
const fs=require('node:fs')
let socket,flush,stopped=false,visible=false
const nodes=new Map()
function element(){
 return {dataset:{},style:{},classList:{contains:()=>false},children:[],
  get clientHeight(){return visible?250:0},
  get childElementCount(){return this.children.length},
  get firstChild(){return this.children[0]},
  append(...items){
   for(const item of items){
    if(item.fragment){this.append(...item.children);continue}
    this.children.push(item)
    if(typeof item==='object')item.remove=()=>this.children.splice(this.children.indexOf(item),1)
   }
  },replaceChildren(){this.children=[]}}
}
const $=id=>{if(!nodes.has(id))nodes.set(id,element());return nodes.get(id)}
const ctx={document:{getElementById:$,createElement:element,createDocumentFragment:()=>Object.assign(element(),{fragment:true})},
 $,offline:false,testing:false,AbortController,clearTimeout,fetch:async()=>({ok:false}),
 WebSocket:class{constructor(){socket=this}close(){this.closed=true}},
 setInterval:fn=>{flush=fn;return 1},clearInterval:()=>{stopped=true}}
vm.runInNewContext(fs.readFileSync('src/ui/chat.js','utf8'),ctx)
ctx.chat('test')
function post(i){socket.onmessage({data:'@id='+i+' :user!user PRIVMSG #test :message '+i+'\r\n'})}
for(let i=0;i<1000;i++)post(i)
flush()
assert.equal($('messages').children.length,0)
visible=true
for(let i=0;i<4;i++)flush()
assert.equal($('messages').children.length,120)
for(let i=0;i<500;i++){post(i);if(i%40===0)flush()}
flush()
assert.equal($('messages').children.length,300)
post(7000)
socket.onmessage({data:'@target-msg-id=7000 :server CLEARMSG #test :deleted\r\n'})
flush()
assert(!$('messages').children.some(row=>row.dataset.id==='7000'))
ctx.chat('')
assert(socket.closed&&stopped)
assert.equal($('messages').children.length,0)
console.log('PASS hidden chat, bounded backlog, visible row limit, deletion and disconnect')
