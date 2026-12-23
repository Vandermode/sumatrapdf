// Run after build.ps1 with Playwright available. Uses a private, headless browser.
// All messages are synthetic. No login, shell links, clipboard or model calls.
const {chromium}=require("playwright");
const assert=require("node:assert/strict");
const path=require("node:path"),{pathToFileURL}=require("node:url");
const url=pathToFileURL(path.resolve(__dirname,"../ui/index.html")).href;
const sid="00000000-0000-4000-8000-000000000001";
const a={type:"source",id:"a",page:3,file:"Optical resonators.pdf",quote:""};
const ref={page:3,end:3,text:"A narrower linewidth corresponds to a higher quality factor."};
const turns=[
 {key:"one",question:"What does the quality factor tell us?",quotes:[ref],answer:"The quality factor relates the resonance frequency to the linewidth.\n\n$$Q = \\frac{\\nu_0}{\\Delta\\nu}$$\n\nA larger **Q** means a narrower resonance.",error:""},
 {key:"two",question:"What changes if the linewidth doubles?",quotes:[{page:5,end:6,text:"Assume a fixed central frequency."}],answer:"The quality factor halves, assuming a fixed resonance frequency.",error:""},
 {key:"three",question:"How would I measure this?",quotes:[],answer:"Sweep the laser frequency and measure the full width at half maximum.",error:""}
];
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROME_EXE||undefined,headless:true,args:["--disable-background-networking","--disable-sync","--no-first-run","--disable-extensions"]});
 try{
  const p=await browser.newPage({viewport:{width:410,height:810},deviceScaleFactor:1,colorScheme:"light"});
  const errors=[];p.setDefaultTimeout(3500);
  p.on("pageerror",e=>errors.push(e.message));
  p.on("console",m=>{if(m.type()==="error")errors.push(m.text().slice(0,120))});
  await p.addInitScript(()=>{
    window.sent=[];window.chrome=window.chrome||{};
    window.chrome.webview={postMessage:m=>window.sent.push(m),addEventListener:(t,f)=>window.deliver=x=>f({data:x})};
  });
  const msg=data=>p.evaluate(d=>window.deliver(d),data);
  const last=()=>p.evaluate(()=>window.sent.at(-1));
  const click=id=>p.locator("#"+id).click();
  const snap=async name=>{
    if(!process.env.MARGIN_SHOTS)return;
    await p.evaluate(()=>document.fonts.ready);
    await p.screenshot({path:path.join(process.env.MARGIN_SHOTS,name+".png"),animations:"disabled"});
  };
  const bind=(thread=sid,id="a",links=[{id:sid,touched:"2026-01-30T09:10:00Z"}])=>msg({type:"binding",id,fingerprint:id,thread,links});
  const history=(items=turns,op="bind",more=false,id="a")=>msg({type:"history",id,op,turns:items,more});
  await p.goto(url);assert.equal((await last()).op,"ready");
  await msg({type:"config",models:[{id:"sample",label:"Sample model"}],preferred:"sample"});
  await msg(a);assert.equal((await last()).op,"bind");await bind("",a.id,[]);await history([]);
  await snap("empty");
  await msg({...a,quote:ref.text,first:3,last:3});
  await msg({...a,quote:ref.text,first:3,last:3});
  assert.equal(await p.locator("#quotes .cited").count(),1);
  if(process.env.MARGIN_SHOTS)await p.waitForSelector("#notice",{state:"hidden"});
  await p.fill("#prompt",turns[0].question);await click("send");
  assert.equal((await last()).prompt,"> **p. 3**\n> "+ref.text+"\n\n"+turns[0].question);
  assert.equal((await last()).thread,"");
  await bind();await msg({type:"answer",id:"a",text:turns[0].answer,thread:sid});
  assert.equal(await p.locator(".turn").count(),1);
  await p.fill("#prompt","Preserve this draft");
  await msg({...a,reopen:true});assert.equal((await last()).op,"bind");
  await bind();await history();
  assert.equal(await p.inputValue("#prompt"),"Preserve this draft");
  assert.equal(await p.locator(".turn").count(),3);
  assert.equal(await p.locator(".katex").count(),1);
  await p.fill("#prompt","");await p.evaluate(()=>document.getElementById("scroll").scrollTop=0);
  await snap("chat");
  await p.getByLabel("Next question").first().click();
  assert.equal(await p.locator(".reveal .me").innerText(),turns[1].question);
  await p.locator(".reveal").getByLabel("Previous question").click();
  assert.equal(await p.locator(".reveal .me").innerText(),turns[0].question);
  await p.locator(".sentrefs .jump").first().click();
  assert.deepEqual(await last(),{op:"jump",id:"a",page:3,prompt:ref.text});
  await click("notesTab");
  assert.deepEqual(await p.locator(".group h2").allTextContents(),["Page 3","Page 5","General"]);
  await snap("notes");
  await p.locator(".noteRow").nth(1).click();
  assert.equal((await last()).page,5);
  assert.equal(await p.locator(".reveal .me").innerText(),turns[1].question);
  await msg({type:"note",id:"a",page:3});
  assert.equal(await p.locator(".reveal .me").innerText(),turns[0].question);
  const pos=await p.locator("#scroll").evaluate(e=>e.scrollTop);
  await msg({type:"page",id:"a",page:6});
  assert.equal(await p.locator("#scroll").evaluate(e=>e.scrollTop),pos);
  await click("openApp");assert.equal((await last()).op,"open");assert.equal((await last()).thread,sid);
  await msg({type:"done",id:"a"});
  await click("threads");await snap("menu");
  await p.getByText("Export Markdown…").click();assert.equal((await last()).op,"export");
  await msg({type:"done",id:"a"});
  await click("fresh");await p.locator("#menu button").first().click();
  assert.equal((await last()).op,"reset");await bind("");await history([],"reset");
  await click("openApp");await snap("link");
  await p.fill("#menu input","codex://threads/"+sid);await p.locator("#menu .connect").click();
  assert.equal((await last()).target,"codex://threads/"+sid);await bind();await history(turns.slice(2),"link",true);
  await click("notesTab");assert.equal((await last()).op,"all");
  await history(turns.slice(0,2),"all");
  assert.equal(await p.locator(".noteRow").count(),3);
  await msg({type:"palette",value:"dark"});await snap("dark");
  await click("chatTab");await p.fill("#prompt","Keep me");
  await msg({...a,id:"b",file:"A different paper.pdf"});
  await bind("","b",[]);await history([],"bind",false,"b");
  assert.equal(await p.inputValue("#prompt"),"");assert.equal(await p.locator(".turn").count(),0);
  await msg({type:"switch",id:"a"});
  assert.equal(await p.inputValue("#prompt"),"Keep me");
  await msg({type:"saveState"});const saved=await last();assert.equal(saved.op,"reload");
  await p.reload();await msg({type:"restore",state:saved.state});
  assert.equal(await p.inputValue("#prompt"),"Keep me");
  await msg({...a,reopen:true});await msg({type:"readError",id:"a",op:"bind",text:"Unavailable"});
  assert.ok(await p.isDisabled("#send"));
  await click("retry");await bind();await history(turns);
  assert.ok(!await p.isDisabled("#send"));
  for(const width of [260,320,335,364,480]){
    await p.setViewportSize({width,height:570});
    for(const tab of ["notesTab","chatTab"]){
      await click(tab);
      const excess=await p.evaluate(()=>Math.max(...["body","#scroll",".views"].map(s=>{const e=document.querySelector(s);return e.scrollWidth-e.clientWidth})));
      assert.ok(excess<=1,"Horizontal overflow "+width+" "+tab+": "+excess);
    }
  }
  await p.setViewportSize({width:320,height:620});await snap("narrow");
  await msg({type:"refresh",id:"a"});await bind();
  const many=Array.from({length:47},(_,i)=>({...turns[0],key:"t"+i,question:"Question "+i,
    quotes:[{page:i===0?3:2,end:i===0?3:2,text:"Reference number "+i}]}));
  await msg({type:"historyChunk",id:"a",turns:many.slice(31,43)});
  await history(many.slice(43),"bind",true);
  assert.equal(await p.locator(".turn").count(),16);
  await click("older");assert.equal((await last()).op,"more");
  await history(many.slice(15,31),"more",true);
  assert.equal(await p.locator(".turn").count(),32);
  await msg({type:"note",id:"a",page:3});assert.equal((await last()).op,"all");
  await history(many.slice(0,15),"all");
  assert.equal(await p.locator(".reveal .me").innerText(),"Question 0");
  await msg({type:"note",id:"a",page:2});
  assert.equal(await p.locator(".noteRow").count(),47);
  await msg({type:"note",id:"a",page:2,text:"Reference number 28"});
  assert.equal(await p.locator(".reveal .me").innerText(),"Question 28");
  const bad={key:"unsafe",question:"<input autofocus>",quotes:[],answer:'<img src="https://example.invalid" onerror="alert(1)"> [click](file:///C:/secret)'};
  await msg({type:"refresh",id:"a"});await bind();await history([bad]);
  assert.equal(await p.locator("#thread img,#thread a,#thread input").count(),0);
  await msg({type:"page",id:"a",page:2});
  await p.locator("#prompt").fill("private draft");
  await msg({...a,reopen:true});await msg({type:"binding",id:"a",fingerprint:"different",thread:"",links:[]});await history([]);
  assert.equal(await p.inputValue("#prompt"),"");
  assert.equal(await p.locator(".turn").count(),0);
  assert.deepEqual(errors,[]);
  console.log("PASS  Thread restore, drafts, citations, math, notes, page marks, options, pagination, switching, resilience and layout");
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
