<!DOCTYPE html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>ShareNow · {{NAME}}</title><style>/*CSS*/</style><script>/*JS*/</script></head><body><main>
<header><div class="logo">⇄</div><div><h1><span lang-ko>{{NAME}} 로 보내기</span><span lang-en>Send to {{NAME}}</span></h1>
<div class="sub"><span lang-ko>설치 없이 브라우저에서 · 같은 Wi-Fi</span><span lang-en>Right from your browser · same Wi-Fi</span></div></div>
<div class="top"><button class="ghost" onclick="themeToggle(this)">◐</button></div></header>

<div class="card"><div class="drop" id="drop"><div style="font-size:30px">📤</div>
<b lang-ko>파일을 끌어다 놓거나 눌러서 고르세요</b><b lang-en>Drop files here or tap to choose</b>
<div class="sub" lang-ko>사진 · 동영상 · 문서, 여러 개도 됩니다</div><div class="sub" lang-en>Photos, videos, documents, several at once</div></div>
<input type="file" id="pick" multiple hidden>
<div id="list"></div><div class="bar" id="barw" hidden><i id="bar"></i></div><div class="msg" id="msg"></div></div>

<div class="card"><b lang-ko>글 · 링크 보내기</b><b lang-en>Send text or a link</b>
<textarea id="txt" placeholder="…"></textarea><div class="row" style="margin-top:8px"><span class="grow"></span>
<button class="ghost" onclick="pasteIn()"><span lang-ko>붙여넣기</span><span lang-en>Paste</span></button>
<button onclick="sendText()"><span lang-ko>보내기</span><span lang-en>Send</span></button></div><div class="msg" id="tmsg"></div></div>

<footer><span lang-ko>인터넷 너머로 보내려면</span><span lang-en>Sending over the internet?</span> <a href="https://kgy9948.github.io/ShareNow/app/" target="_blank" rel="noopener">ShareNow Web</a> · ShareNow</footer>
</main><script>
var dev=(function(){var u=navigator.userAgent;return /iPhone/.test(u)?'iPhone':/iPad/.test(u)?'iPad':/Android/.test(u)?'Android':/Mac/.test(u)?'Mac':/Windows/.test(u)?'Windows PC':/Linux/.test(u)?'Linux':'Browser'})();
var from={name:dev+' (browser)',browser:true};
var drop=document.getElementById('drop'),pick=document.getElementById('pick'),msg=document.getElementById('msg'),bar=document.getElementById('bar');
drop.onclick=()=>pick.click();pick.onchange=()=>send([...pick.files]);
drop.ondragover=e=>{e.preventDefault();drop.classList.add('on')};drop.ondragleave=()=>drop.classList.remove('on');
drop.ondrop=e=>{e.preventDefault();drop.classList.remove('on');send([...e.dataTransfer.files])};
function setMsg(t,c){msg.textContent=t;msg.className='msg '+(c||'')}
async function send(files){if(!files.length)return;
 document.getElementById('list').innerHTML=files.map(f=>'<div class="file"><span class="n">'+esc(f.name)+'</span><span class="s">'+size(f.size)+'</span></div>').join('');
 setMsg(L('받는 쪽의 수락을 기다리는 중…','Waiting for the other side to accept…'));document.getElementById('barw').hidden=false;bar.style.width='0';
 try{var r=await fetch('/api/ask',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({from:from,files:files.map(f=>({name:f.name,size:f.size}))})});
  var j=await r.json();if(!j.ok)throw new Error(j.error||r.status);
  var total=files.reduce((a,f)=>a+f.size,0),done=0;
  for(var i=0;i<files.length;i++){await put(j.token,i,files[i],n=>{bar.style.width=(total?(done+n)/total*100:100)+'%';setMsg(L('보내는 중','Sending')+' '+files[i].name+' · '+size(done+n)+' / '+size(total))});done+=files[i].size}
  bar.style.width='100%';setMsg(L('다 보냈습니다 ✓','All sent ✓'),'ok');pick.value='';
 }catch(e){setMsg(L('보내지 못했습니다: ','Could not send: ')+e.message,'bad')}}
function put(t,i,f,p){return new Promise((ok,no)=>{var x=new XMLHttpRequest();x.open('PUT','/api/upload?t='+encodeURIComponent(t)+'&i='+i);
 x.upload.onprogress=e=>p(e.loaded);x.onload=()=>{try{var j=JSON.parse(x.responseText);j.ok?ok():no(new Error(j.error))}catch(e){no(new Error(x.status))}};
 x.onerror=()=>no(new Error(L('연결이 끊겼습니다','Connection lost')));x.send(f)})}
async function pasteIn(){try{document.getElementById('txt').value=await navigator.clipboard.readText()}catch(e){document.getElementById('txt').focus()}}
async function sendText(){var t=document.getElementById('txt').value,m=document.getElementById('tmsg');if(!t.trim())return;
 try{var r=await fetch('/api/text',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({from:from,text:t})});var j=await r.json();if(!j.ok)throw new Error(r.status);
 m.textContent=L('보냈습니다 ✓','Sent ✓');m.className='msg ok';document.getElementById('txt').value=''}catch(e){m.textContent=L('보내지 못했습니다','Could not send');m.className='msg bad'}}
</script></body></html>
