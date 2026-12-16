(function(){var t=localStorage.getItem('sn-theme')||'auto';if(t!='auto')document.documentElement.dataset.theme=t;
document.documentElement.lang=(navigator.language||'ko').startsWith('ko')?'ko':'en'})();
function themeToggle(b){var o=['auto','light','dark'],t=localStorage.getItem('sn-theme')||'auto';t=o[(o.indexOf(t)+1)%3];localStorage.setItem('sn-theme',t);
if(t=='auto')delete document.documentElement.dataset.theme;else document.documentElement.dataset.theme=t;b.textContent={auto:'◐',light:'☀',dark:'☾'}[t]}
function size(b){return b<1024?b+' B':b<1048576?(b/1024).toFixed(1)+' KB':b<1073741824?(b/1048576).toFixed(1)+' MB':(b/1073741824).toFixed(2)+' GB'}
function esc(s){return String(s).replace(/[&<>"]/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]))}
var KO=document.documentElement.lang=='ko';function L(k,e){return KO?k:e}
