(() => {
"use strict";
const $=id=>document.getElementById(id);
const bridge=window.chrome?.webview;
const tell=msg=>bridge?.postMessage(msg);
const node=(tag,cls,text)=>{let el=document.createElement(tag);if(cls)el.className=cls;if(text!=null)el.textContent=text;return el};
const icon=id=>{let el=document.createElementNS("http://www.w3.org/2000/svg","svg");el.setAttribute("class","icon");el.setAttribute("aria-hidden","true");let ref=document.createElementNS(el.namespaceURI,"use");ref.setAttribute("href","#i-"+id);el.append(ref);return el};
function btn(label,ic,fn,cls){let b=node("button",cls);b.type="button";b.title=label;b.setAttribute("aria-label",label);if(ic)b.append(icon(ic));b.onclick=fn;return b}
const md=window.markdownit({html:false,linkify:false,breaks:true,typographer:false});
md.disable(["image","link","autolink"]);
// Math tokens stay separate from HTML, code spans and Markdown emphasis.
const math=(s,display)=>{try{return window.katex.renderToString(s,{displayMode:display,throwOnError:false,strict:"ignore",trust:false,maxSize:12,maxExpand:650,output:"htmlAndMathml"})}catch{return md.utils.escapeHtml(s)}};
md.inline.ruler.before("escape","math",(state,silent)=>{
 const src=state.src,p=state.pos;
 let start=["$$","\\[","\\(","$"].find(d=>src.startsWith(d,p));
 if(!start)return false;
 const end=start==="\\["?"\\]":start==="\\("?"\\)":start;
 let n=src.indexOf(end,p+start.length);
 while(n>0 && src[n-1]==="\\")n=src.indexOf(end,n+end.length);
 if(n<=p+start.length || n>=state.posMax)return false;
 const text=src.slice(p+start.length,n);
 if(start==="$" && (/^\s|\s$/.test(text)||text.includes("\n")))return false;
 if(!silent){let tok=state.push("math","math",0);tok.content=text;tok.block=start==="$$"||start==="\\["}
 state.pos=n+end.length;return true;
});
md.renderer.rules.math=(t,i)=>math(t[i].content,t[i].block);
function typeset(el,text){
 try{el.innerHTML=md.render(text)}catch{el.textContent=text}
}
const docs=new Map(), input=$("prompt"), sc=$("scroll"), menu=$("menu");
const settings={theme:"reader",size:15,model:"",effort:"medium"};
const depths={low:"Low",medium:"Medium",high:"High",xhigh:"Extra high"};
const match=window.matchMedia("(prefers-color-scheme: dark)");
let cur,models=[],noticeId,trigger,composing=false,palette="";
try{
 const saved=JSON.parse(localStorage.getItem("margin-prefs")||"{}");
 if(["reader","auto","light","dark"].includes(saved.theme))settings.theme=saved.theme;
 if([14,15,16,18].includes(saved.size))settings.size=saved.size;
 if(typeof saved.model==="string")settings.model=saved.model;
 if(Object.hasOwn(depths,saved.effort))settings.effort=saved.effort;
}catch{}
function apply(){
 const system=match.matches?"dark":"light";
 document.documentElement.dataset.theme=settings.theme==="reader"?(palette||system):settings.theme==="auto"?system:settings.theme;
 document.documentElement.style.setProperty("--sz",settings.size+"px");
 if(cur){resize();bottom()}
}
function save(){try{localStorage.setItem("margin-prefs",JSON.stringify(settings))}catch{}apply()}
match.addEventListener("change",apply);apply();
function toast(s){clearTimeout(noticeId);$("notice").hidden=false;$("notice").textContent=s;noticeId=setTimeout(()=>$("notice").hidden=true,2100)}
function resize(){input.style.height="auto";input.style.height=Math.min(input.scrollHeight+1,Math.floor(innerHeight*.19))+"px"}
function fresh(msg){return {id:msg.id,file:msg.file,page:msg.page,quotes:[],turns:[],draft:"",busy:false,scroll:null}}
function focus(){input.focus({preventScroll:true});resize()}
function scrollEnd(){sc.scrollTop=sc.scrollHeight}
function source(msg){
 closeMenu();
 if(cur){cur.draft=input.value;cur.scroll=sc.scrollTop}
 if(msg.type==="source"&&!docs.has(msg.id))docs.set(msg.id,fresh(msg));
 if(!docs.has(msg.id))return;
 cur=docs.get(msg.id);
 if(msg.type==="source"){
   cur.page=msg.page;
   let raw=(msg.quote||"").replace(/\r\n?/g,"\n").trim();
   if(msg.oversized)toast("Select a shorter passage to add it to chat.");
   if(raw){
     const start=msg.first||msg.page,end=msg.last||start;
     if(cur.quotes.some(q=>q.text===raw&&q.page===start&&q.end===end))toast("Already added to chat");
     else cur.quotes.push({text:raw,page:start,end,exact:Boolean(msg.first)});
   }
 }
 $("filename").textContent=cur.file.replace(/\.pdf$/i,"");$("filename").title=cur.file;
 input.value=cur.draft;
 renderThread();renderQuotes();bottom();resize();
 if(cur.scroll!=null)sc.scrollTop=cur.scroll;else scrollEnd();
 $("quotes").scrollTop=$("quotes").scrollHeight;
}
function cite(q,num,remove){
 let b=node("div","cited"), h=node("div","citehead"),p=node("p","",q.text);
 const tag=(q.end>q.page?"Pages ":"Page ")+q.page+(q.end>q.page?"–"+q.end:"")+(num?" · Quote "+num:"");
 let sum=btn("Expand quote","quote",()=>{
   const isOpen=b.classList.toggle("open");sum.setAttribute("aria-expanded",String(isOpen));
   sum.title=isOpen?"Collapse quote":"Expand quote";sum.setAttribute("aria-label",sum.title+", "+tag);
 },"summary");
 sum.setAttribute("aria-expanded","false");sum.setAttribute("aria-label","Expand quote, "+tag);
 sum.append(document.createTextNode(tag),icon("down"));h.append(sum);
 if(remove)h.append(btn("Remove quote","close",remove,"remove"));
 b.append(h,p);return b;
}
function renderQuotes(){
 const qs=cur.quotes,el=$("quotes");
 el.replaceChildren(...qs.map((q,i)=>cite(q,qs.length>1?i+1:0,()=>{
   qs.splice(i,1);renderQuotes();bottom();focus();
 })));
 input.placeholder=qs.length?"Ask about the selection…":cur.turns.length?"Ask a follow-up…":"Ask about this PDF…";
 $("greeting").textContent=qs.length?"Ask about your selection":"Ask about this PDF";
 $("more").textContent=qs.length?"Add more text with":"Select text and press";
}
function bottom(){
 if(!cur)return;
 const attachment=$("attachment");
 attachment.replaceChildren(icon("page"),node("span","","PDF"));
 attachment.title=cur.file+" · Page "+cur.page+"\nThe original file is referenced in this Codex chat.";
 let selected=models.find(m=>m.id===settings.model);
 $("model").replaceChildren(node("span","",selected?.label||"Codex default"),icon("down"));
 $("model").title=(selected?.id||"Codex")+" · "+depths[settings.effort]+" reasoning";
 $("depth").replaceChildren(node("span","",depths[settings.effort]),icon("down"));
 $("depth").title="Reasoning effort · "+depths[settings.effort];
 const send=$("send");send.disabled=!cur.busy&&!input.value.trim();
 send.replaceChildren(icon(cur.busy?"stop":"send"));send.title=cur.busy?"Stop":"Send (Enter)";
 send.setAttribute("aria-label",cur.busy?"Stop":"Send");
 $("fresh").disabled=cur.busy;
}
function renderThread(){
 const thread=$("thread"),empty=!cur.turns.length;
 $("welcome").hidden=!empty;thread.hidden=empty;thread.replaceChildren();
 cur.turns.forEach((t,i)=>{
  let turn=node("article","turn"),ask=node("div","me",t.question);
  if(t.quotes.length){
   let refs=node("div","sentrefs");
   t.quotes.forEach((q,j)=>refs.append(cite(q,t.quotes.length>1?j+1:0)));
   turn.append(refs);
  }
  turn.append(ask);
  let reply=node("div","reply"+(t.error?" error":""));
  let head=node("div","author");head.append(icon("mark"),document.createTextNode("Codex"));
  let badge=node("span","modelstamp",t.modelLabel);badge.title=t.model+" · Reasoning effort "+depths[t.effort];head.append(badge);reply.append(head);
  if(t.answer||t.error){
    let out=node("div","md");if(t.error)out.textContent=t.error;else typeset(out,t.answer);reply.append(out);
    const act=node("div","act");
    if(t.answer)act.append(btn("Copy reply","copy",async()=>{
       try{await navigator.clipboard.writeText(t.answer);toast("Copied")}
       catch{
          let x=node("textarea");x.value=t.answer;x.style.position="fixed";x.style.left="-9000px";document.body.append(x);x.select();
          let ok=false;try{ok=document.execCommand("copy")}catch{}x.remove();toast(ok?"Copied":"Select the reply and press Ctrl+C");focus()
       }
    }));
    const edit=btn("Edit message and quotes","again",()=>{
       if(cur.draft.trim()||cur.quotes.length){toast("Finish your current draft first");return}
       input.value=t.question;cur.draft=t.question;cur.quotes=t.quotes.slice();
       renderQuotes();bottom();focus();
    });
    if(t.error)edit.append(document.createTextNode("Edit message"));act.append(edit);reply.append(act)
  }else{
    const hold=node("div","waiting",t.progress||"Working");hold.append(node("i"),node("i"),node("i"));reply.append(hold);
  }
  turn.append(reply);thread.append(turn)
 })
}
function submit(){
 if(!cur || cur.busy)return;
 const text=input.value.trim();if(!text)return;
 // Add only the new quotation(s) and the message exactly as entered.
 const refs=cur.quotes.map(q=>"> **"+(q.end>q.page?"pp. ":"p. ")+q.page+(q.end>q.page?"–"+q.end:"")+"**\n"+q.text.split("\n").map(line=>"> "+line).join("\n"));
 const prompt=[...refs,input.value].join("\n\n");
 if(prompt.length>100000){toast("Shorten the message or remove a quote.");return}
 const t={question:input.value,quotes:cur.quotes,answer:"",error:"",model:settings.model,effort:settings.effort,modelLabel:models.find(m=>m.id===settings.model)?.label||"Codex default"};
 cur.turns.push(t);cur.busy=true;cur.draft="";input.value="";cur.quotes=[];
 renderThread();renderQuotes();bottom();focus();scrollEnd();
 tell({op:"send",id:cur.id,prompt,model:t.model,effort:t.effort})
}
function receive(msg){
 if(msg.type==="config"){
   models=(msg.models||[]).map(m=>({...m,label:m.label.replace(/^(GPT-[0-9.]+)-/i,"$1 ")}));
   settings.model=[settings.model,msg.preferred,models[0]?.id].find(id=>models.some(m=>m.id===id))||"";palette=msg.palette||"";apply()
 }else if(msg.type==="source"||msg.type==="switch")source(msg);
 else if(msg.type==="palette"){palette=msg.value||"";apply()}
 else if(msg.type==="restyle"){
   const link=document.querySelector('link[rel=stylesheet][href^="margin.css"]'),newLink=link.cloneNode();
   newLink.href="margin.css?v="+encodeURIComponent(msg.v);
   newLink.onload=()=>{link.remove();apply()};
   newLink.onerror=()=>{newLink.remove();toast("Could not load the new stylesheet.")};
   link.after(newLink)
 }
 else if(msg.type==="saveState"&&cur){
    cur.draft=input.value;cur.scroll=sc.scrollTop;
    const data=JSON.stringify({id:cur.id,docs:Array.from(docs.entries()),focus:input===document.activeElement,start:input.selectionStart,end:input.selectionEnd});
    if(data.length>1500000 || composing){
       tell({op:"reload",state:null,context:msg.idle?"idle":"edit"});if(!msg.idle)toast("Live reload paused while the editor is busy.");return;
    }
    tell({op:"reload",state:data,context:msg.idle?"idle":"edit"})
 }
 else if(msg.type==="restore"){
    const saved=JSON.parse(msg.state);
    for(const [id,doc] of saved.docs)docs.set(id,doc);
    source({type:"switch",id:saved.id});
    if(saved.focus){focus();input.setSelectionRange(saved.start,saved.end)}
 }
 else if(msg.type==="page"&&docs.has(msg.id)){
    const doc=docs.get(msg.id);doc.page=msg.page;
    if(doc===cur)bottom()
 }
 else if(msg.type==="focus"&&cur)focus();
 else if(msg.type==="progress"){
   const doc=docs.get(msg.id);if(!doc?.busy)return;
   const t=doc.turns.at(-1);t.progress=msg.text;
   if(doc===cur){
     const hold=$("thread").lastElementChild.querySelector(".waiting");
     if(hold)hold.firstChild.textContent=msg.text;
   }
 }
 else if(msg.type==="answer"||msg.type==="error"){
   const doc=docs.get(msg.id);if(!doc||!doc.busy)return;
   let t=doc.turns[doc.turns.length-1];doc.busy=false;t[msg.type]=msg.text||"No answer received.";
   if(doc===cur){
     const nearEnd=sc.scrollHeight-sc.clientHeight-sc.scrollTop<90;
     renderThread();bottom();if(nearEnd){const el=$("thread").lastElementChild.querySelector(".reply");if(el.offsetHeight>sc.clientHeight-48)sc.scrollTop+=el.getBoundingClientRect().top-sc.getBoundingClientRect().top-18;else scrollEnd()}
   }
 }
}
function closeMenu(){menu.hidden=true;if(trigger)trigger.setAttribute("aria-expanded","false");trigger=null}
function section(text){menu.append(node("h2","",text))}
function choice(label,active,fn,desc,sym){
 const b=btn(label,sym,()=>{closeMenu();fn()},active?"selected":"");const t=node("span","",label);
 if(desc)t.append(node("small","",desc));b.append(t);if(active)b.append(icon("check"));menu.append(b);return b;
}
function popup(el,fill){
 if(!cur)return;
 if(trigger===el){closeMenu();return}
 closeMenu();menu.replaceChildren();trigger=el;el.setAttribute("aria-expanded","true");fill();menu.hidden=false;
 const box=el.getBoundingClientRect(),topEdge=box.top<innerHeight*.45;
 menu.style.maxHeight=Math.max(110,topEdge?innerHeight-box.bottom-16:box.top-16)+"px";
 menu.style.left=Math.max(8,Math.min(box.left,innerWidth-menu.offsetWidth-10))+"px";
 menu.style.top=Math.max(8,Math.min(topEdge?box.bottom+6:box.top-menu.offsetHeight-6,innerHeight-menu.offsetHeight-8))+"px";
 menu.scrollTop=0;
}
function efforts(){
 section("Reasoning effort");
 for(const [k,txt] of Object.entries(depths))choice(txt,settings.effort===k,()=>{settings.effort=k;save();focus()});
}
$("settings").onclick=()=>popup($("settings"),()=>{
 section("Appearance");
 for(const [id,txt] of [["reader","Match SumatraPDF"],["auto","Match system"],["light","Light"],["dark","Dark"]])choice(txt,settings.theme===id,()=>{settings.theme=id;save()});
 menu.append(node("hr"));section("Text size");
 for(const size of [14,15,16,18])choice(size+" px",size===settings.size,()=>{settings.size=size;save()});
 menu.append(node("hr"));efforts();
 menu.append(node("hr"),node("p","","Codex receives a reference to the original PDF when you send your first message. Codex manages session history."))
});
$("model").onclick=()=>popup($("model"),()=>{
 section("Model");
 for(const m of models)choice(m.label,m.id===settings.model,()=>{settings.model=m.id;save();focus()}).title=m.id;
 if(!models.length)menu.append(node("p","","Using the default model from Codex CLI."))
});
$("depth").onclick=()=>popup($("depth"),efforts);
$("fresh").onclick=()=>{
 if(!cur||cur.busy)return;
 if(!cur.turns.length&&!cur.draft&&!cur.quotes.length){focus();return}
 popup($("fresh"),()=>{
   section("Start a new chat?");
   menu.append(node("p","","This clears the chat and draft from this panel. The old session stays in Codex."));
   choice("New chat",false,()=>{
     tell({op:"reset",id:cur.id});
     const d=fresh(cur);docs.set(d.id,d);cur=d;input.value="";renderThread();renderQuotes();bottom();focus()
   }).classList.add("danger");
   choice("Cancel",false,focus);
 })
};
$("close").onclick=()=>tell({op:"close"});
input.oninput=()=>{if(cur)cur.draft=input.value;resize();bottom()};
input.oncompositionstart=()=>composing=true;input.oncompositionend=()=>composing=false;
input.onkeydown=e=>{
 if(e.isComposing||composing||e.keyCode===229)return;
 if(e.key==="Enter"&&!e.shiftKey&&!e.ctrlKey&&!e.altKey){e.preventDefault();submit()}
};
$("send").onclick=()=>{if(cur?.busy)tell({op:"stop",id:cur.id});else submit()};
document.addEventListener("pointerdown",e=>{if(!menu.hidden&&!menu.contains(e.target)&&!trigger?.contains(e.target))closeMenu()});
document.addEventListener("keydown",e=>{if(e.isComposing||composing)return;if(e.key==="Escape"){if(!menu.hidden)closeMenu();else tell({op:"close"})}});
window.addEventListener("resize",()=>{closeMenu();resize()});
bridge?.addEventListener("message",e=>receive(e.data));
tell({op:"ready"});
})();
