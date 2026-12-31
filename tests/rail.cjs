// Run after collecting public test URLs in cache/portraits.txt with Discovery --portraits.
const assert=require('node:assert/strict')
const {chromium}=require('playwright')
const fs=require('node:fs')
const path=require('node:path')
const urls=Object.fromEntries(fs.readFileSync('cache/portraits.txt','utf8').trim().split(/\r?\n/).filter(x=>x.includes('https://')).map(x=>x.split(' ')))
;(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true})
 try{
  const page=await browser.newPage({viewport:{width:1350,height:760}})
  const errors=[]
  page.on('pageerror',e=>errors.push(e.message))
  await page.route('https://switch.invalid/**',r=>r.fulfill({path:path.join('src/ui',new URL(r.request().url()).pathname.slice(1))}))
  await page.addInitScript(urls=>{
   const names=['shroud','lofigirl','eslcs',...Array.from({length:22},(_,i)=>'channel'+i)]
   if(!localStorage.saved)localStorage.saved=JSON.stringify(names)
   let listener
   window.chat=()=>{}
   window.chrome.webview={addEventListener:(_,fn)=>listener=fn,postMessage:m=>{
    if(m.type==='savedStatus')setTimeout(()=>window.presence(m.name,['eslcs','lofigirl'].includes(m.name)?'live':'offline'),1)
   }}
   window.presence=(name,state)=>listener({data:{type:'savedStatus',name,state,url:urls[name]||''}})
  },urls)
  await page.goto('https://switch.invalid/index.html')
  await page.evaluate(()=>{window.chat=()=>{}})
  await page.waitForSelector('#favorites button')
  if(Object.keys(urls).length)await page.waitForSelector('#favorites img',{timeout:12000})
  console.log('Portrait count',await page.locator('#favorites img').count())
  const order=()=>page.locator('#favorites button').evaluateAll(bs=>bs.map(b=>b.title.split(' · ')[0]))
  assert.deepEqual((await order()).slice(0,3),['lofigirl','eslcs','shroud'])
  await page.evaluate(()=>{presence('channel21','live');presence('eslcs','offline');presence('shroud','unknown')})
  assert.deepEqual((await order()).slice(0,4),['lofigirl','channel21','shroud','eslcs'])
  assert.equal(await page.locator('#favorites button').nth(2).getAttribute('data-presence'),'unknown')
  assert.equal(await page.evaluate(()=>JSON.parse(localStorage.saved)[0]),'shroud')
  await page.evaluate(()=>{presence('channel21','offline');presence('eslcs','live');presence('shroud','offline')})
  const colors=await page.locator('#favorites button').evaluateAll(bs=>bs.slice(0,3).map(b=>getComputedStyle(b,'::after').backgroundColor))
  assert.deepEqual(colors,['rgb(84, 230, 165)','rgb(84, 230, 165)','rgb(255, 99, 116)'])
  for(const width of [1350,834]){
   await page.setViewportSize({width,height:700})
   await page.waitForTimeout(250)
   await page.locator('header').screenshot({path:'cache/header'+width+'.png'})
   assert(await page.evaluate(()=>{
    const close=$('closeApp').getBoundingClientRect()
    return close.right<=innerWidth && close.left>=innerWidth-50 && $('favorites').clientWidth>=44 &&
     getComputedStyle(document.querySelector('header')).webkitAppRegion==='drag'
   }))
   assert(await page.locator('#forward').isVisible())
   assert(await page.evaluate(()=>document.querySelector('#toggle').getBoundingClientRect().right<=innerWidth))
  }
  await page.click('#forward')
  await page.waitForTimeout(450)
  assert(await page.locator('#favorites').evaluate(e=>e.scrollLeft>0))
  await page.locator('#favorites').hover()
  await page.mouse.wheel(0,1000)
  await page.waitForTimeout(200)
  assert(await page.locator('#favorites').evaluate(e=>e.scrollLeft>500))
  await page.locator('#favorites button').last().click()
  assert.equal(await page.inputValue('#query'),'channel21')
  await page.click('#save')
  assert.equal(await page.locator('#favorites button').count(),24)
  await page.click('#save')
  assert.equal((await order())[2],'channel21')
  await page.reload()
  await page.waitForSelector('#favorites button[data-presence=live]')
  assert.equal((await order())[2],'channel21')
  assert.deepEqual(errors,[])
  console.log('PASS overflow, wheel, selection, unsave, save, reload')
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
