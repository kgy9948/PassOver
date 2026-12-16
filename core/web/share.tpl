<!DOCTYPE html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>ShareNow · {{NAME}}</title><style>/*CSS*/</style><script>/*JS*/</script></head><body><main>
<header><div class="logo">⇄</div><div><h1><span lang-ko>{{NAME}} 에서 공유함</span><span lang-en>Shared from {{NAME}}</span></h1>
<div class="sub" id="exp"></div></div><div class="top"><button class="ghost" onclick="themeToggle(this)">◐</button></div></header>
<div class="card" id="tcard" hidden><b lang-ko>텍스트</b><b lang-en>Text</b><textarea id="txt" readonly></textarea>
<div class="row" style="margin-top:8px"><span class="grow"></span><button onclick="copyT()"><span lang-ko>복사</span><span lang-en>Copy</span></button></div><div class="msg" id="tmsg"></div></div>
<div class="card" id="fcard" hidden><div class="row"><b class="grow" id="ftitle"></b><button id="all" onclick="getAll()"><span lang-ko>모두 받기</span><span lang-en>Download all</span></button></div><div id="files" style="margin-top:8px"></div></div>
<div class="msg" id="msg"></div>
<footer>ShareNow · <a href="https://kgy9948.github.io/ShareNow/" target="_blank" rel="noopener">kgy9948.github.io/ShareNow</a></footer>
</main><script>
var base=location.pathname.replace(/\/+$/,''),info;
fetch(base+'/info').then(r=>{if(!r.ok)throw new Error(r.status);return r.json()}).then(j=>{info=j;
 if(j.text){document.getElementById('tcard').hidden=false;document.getElementById('txt').value=j.text}
 if(j.files.length){document.getElementById('fcard').hidden=false;var tot=j.files.reduce((a,f)=>a+Math.max(0,f.size),0);
  document.getElementById('ftitle').textContent=j.files.length+L('개 파일 · ',' files · ')+size(tot);
  document.getElementById('files').innerHTML=j.files.map(f=>'<div class="file"><span class="n">'+esc(f.name)+'</span><span class="s">'+size(f.size)+'</span><a class="btn ghost" href="'+base+'/'+f.i+'" download>'+L('받기','Get')+'</a></div>').join('')}
 var left=()=>{var m=Math.round((new Date(j.expires)-new Date())/60000);document.getElementById('exp').textContent=m>0?L(m+'분 뒤 링크가 끝납니다','Link ends in '+m+' min'):L('곧 끝납니다','Ending soon')};left();setInterval(left,30000);
}).catch(e=>{document.getElementById('msg').textContent=L('이 공유는 끝났거나 찾을 수 없습니다.','This share has ended or was not found.');document.getElementById('msg').className='msg bad'});
async function getAll(){for(var f of info.files){var a=document.createElement('a');a.href=base+'/'+f.i;a.download=f.name;document.body.appendChild(a);a.click();a.remove();await new Promise(r=>setTimeout(r,900))}}
async function copyT(){var t=document.getElementById('txt');try{await navigator.clipboard.writeText(t.value)}catch(e){t.select();document.execCommand('copy')}var m=document.getElementById('tmsg');m.textContent=L('복사했습니다 ✓','Copied ✓');m.className='msg ok'}
</script></body></html>
