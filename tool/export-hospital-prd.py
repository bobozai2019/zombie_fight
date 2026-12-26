"""Build the local, searchable reading copy from docs/design/游戏PRD.md. Requires markdown-it-py."""
from pathlib import Path
from urllib.parse import unquote
from base64 import b64encode
from html import escape
import re

from markdown_it import MarkdownIt

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "docs/design/游戏PRD.md"
raw = SRC.read_text(encoding="utf-8")
# Keep authored section IDs, presentation order and local links in both editions.
version = re.search(r"玩法 v([\d.]+)\s*｜\s*文档 (R\d+)", raw)
assert version, "Missing gameplay and document versions"
chapters = re.split(r'<a id="(s\d+)"></a>\s*', raw)
intro = chapters[0].split("## 目录")[0]
md = MarkdownIt("commonmark", {"html": False}).enable("table")
nav, blocks = [], []
for sid, source in zip(chapters[1::2], chapters[2::2]):
    heading = source.splitlines()[0].removeprefix("## ")
    number, title = heading.split("　", 1)
    assert sid == "s" + number
    nav.append(f'<a href="#{sid}"><b>{number}</b>{escape(title)}</a>')
    blocks.append(f'<section id="{sid}">{md.render(source)}</section>')
assert len(blocks) == 16
body = md.render(intro) + "\n".join(blocks)
body = body.replace("<table>", '<div class="table" tabindex="0"><table>').replace("</table>", "</table></div>")

def inline_png(m):
    path = (SRC.parent / unquote(m[1])).resolve()
    assert path.is_relative_to(ROOT / "docs/archive") and path.suffix == ".png"
    data = b64encode(path.read_bytes()).decode("ascii")
    return ('<figure><button class="preview" aria-label="放大查看实机截图">'
            f'<img src="data:image/png;base64,{data}" alt="{m[2]}" width="1280" height="720">'
            f'</button><figcaption>{m[2]}</figcaption></figure>')

body = re.sub(r'<p><img src="([^"]+)" alt="([^"]*)" /></p>', inline_png, body)
assert body.count("data:image/png;base64,") == raw.count("![")
template = """<!doctype html>
<html lang="zh-CN"><head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>医院行动 · 游戏产品需求文档</title>
<style>
*{box-sizing:border-box}html{scroll-padding-top:25px}body{margin:0;color:#222b32;background:#f7f6f0;font:16px/1.84 "Microsoft YaHei",system-ui,sans-serif}
aside{height:100dvh;overflow:auto;position:fixed;width:282px;background:#17272d;color:white;padding:27px 18px 30px}
.title{display:flex;gap:12px;align-items:center;font-size:21px;font-weight:700;color:#ffca57;padding:0 10px}
.title:before{content:"";width:21px;height:21px;background:linear-gradient(#ffc451,#ffc451) center/100% 33% no-repeat,linear-gradient(#ffc451,#ffc451) center/33% 100% no-repeat}
aside small{padding-left:43px;color:#b9d0cd;letter-spacing:2px;font-size:12px}
nav a{font-size:14px;display:flex;align-items:center;gap:12px;padding:7px 10px;border-radius:4px;line-height:1.6;color:#e6eeec;text-decoration:none}
nav b{font:13px monospace;color:#96bfbd}nav a:hover,nav a[data-active]{background:#33464a;color:#ffda7c}nav a[data-active] b{color:inherit}
nav{margin-top:19px}main{margin-left:282px}article{max-width:1100px;margin:auto;padding:48px clamp(24px,5vw,80px) 80px;overflow-wrap:anywhere}
h1,h2,h3{letter-spacing:.02em;line-height:1.4;color:#17272d}
h1{font-size:clamp(26px,3vw,37px);margin:8px 0}h1+p{font-size:14px;color:#536465;margin:6px 0 28px}
h2{border-top:2px solid #2c484d;padding-top:26px;margin:42px 0 15px;font-size:25px}
h3{font-size:19px;margin:1.8em 0 .6em}strong{font-weight:700}p{margin:13px 0}li{margin:.42em 0}ol,ul{padding-left:1.55em}
a{color:#106763;text-underline-offset:4px}a:hover{color:#985008}
blockquote{border-left:4px solid #d89621;margin:18px 0 22px;padding:12px 22px;background:#f6eccc}
blockquote p{margin:4px 0}figure{margin:20px auto 28px}img{display:block;width:100%;height:auto}
figcaption{font-size:13px;color:#526663;margin:7px 0}code{font-family:monospace;word-break:break-all}
.table{overflow:auto;margin:19px 0 24px}table{font-size:14.5px;line-height:1.65;border-spacing:0;width:100%;border-bottom:1px solid #afc3c0}
td,th{padding:11px 13px;vertical-align:top;text-align:left;min-width:6em}th{color:#fff;background:#284147;font-weight:600}
tr{background:#fff}tr:nth-child(even){background:#eaf0ee}tr:hover td{background:#fff0cc}td:first-child{color:#174446;font-weight:600}
#s05 td:first-child,#s05 th:first-child{min-width:4em}#s15 td:first-child{min-width:9em}
#s09 td:last-child,#s10 td:nth-child(5),#s10 td:nth-child(6){min-width:8em}#s09 .table:first-of-type td:last-child{min-width:16em}
button,input{font:inherit}button{border:none;cursor:pointer;color:inherit}button.preview{background:none;display:block;width:100%;padding:0;cursor:zoom-in}
dialog{padding:0;background:#17272d;border:0;max-width:96vw;max-height:96vh;color:white}dialog img{max-height:85vh;object-fit:contain}dialog::backdrop{background:#0b161bd9}
dialog button,#open{background:#ffca57;color:#192e33;padding:5px 15px;border-radius:4px}
.actions{margin:22px 0 4px;display:flex;gap:5px}.actions button{background:#385257;border-radius:3px;width:39px}
.actions input{width:0;flex:1;font-size:14px;padding:6px 8px;border-radius:3px;background:#f7f6f0;color:#12262b;border:0}
#info{color:#adcac7;font-size:12px;min-height:1.5em}mark{background:#ffe398}mark.hit{background:#e58041;color:#10181b}
#open{display:none}#print{background:transparent;color:#a6d9d2;font-size:13px;margin:15px 5px;text-decoration:underline}
:focus-visible{outline:3px solid #e0aa35;outline-offset:2px}
@media(max-width:930px){aside{display:none;z-index:3;top:0;width:min(330px,85vw);box-shadow:0 0 0 100vmax #11242966}aside.shown{display:block}
main{margin:0}article{padding:36px 18px 76px}#open{display:block;position:fixed;right:12px;bottom:14px;z-index:2;box-shadow:0 2px 10px #12262b44}h2{font-size:22px}table{min-width:630px}td,th{padding:9px}}
@media print{aside,#open,dialog{display:none!important}main{margin:0}body{font-size:10pt;background:white}article{padding:0;max-width:none}
h2,h3{break-after:avoid}h2{font-size:16pt}table{font-size:9pt;min-width:0;line-height:1.4}.table{overflow:visible}tr,figure{break-inside:avoid}
td,th,#s09 td:last-child,#s10 td:nth-child(5),#s10 td:nth-child(6),#s09 .table:first-of-type td:last-child{padding:5px;min-width:0!important;border:1px solid #ddd}
th{color:black;background:white}mark,mark.hit{background:none}figure{max-width:76%}a{color:inherit}}
@media screen and (min-width:931px) and (max-height:870px){
 aside{padding-block:14px}.actions,nav{margin-top:10px}nav a{padding-block:4px}#print{margin:8px 5px}
}
@media screen and (max-width:930px){
 .table{border-right:2px solid #adc6c2;scroll-padding-left:100px}
 .table th:first-child,.table td:first-child{position:sticky;left:0;box-shadow:1px 0 #b0c7c3}
 .table td:first-child{background:inherit}
 .table:before{display:block;position:sticky;left:0;content:"左右滑动查看表格";font-size:12px;color:#526663;padding-bottom:5px}
 .table td:first-child,.table th:first-child{width:6.7em;max-width:8em}
 #s15 td:first-child{min-width:6em}
}
</style></head>
<body><button id="open" aria-expanded="false" aria-controls="side">目录与检索</button>
<aside id="side"><div class="title">医院行动</div><small>产品需求文档　__VERSION__</small>
<div class="actions"><input id="query" type="search" placeholder="检索正文" aria-label="检索正文"><button id="prev" aria-label="上一处">↑</button><button id="next" aria-label="下一处">↓</button></div>
<div id="info" aria-live="polite">回车查找下一处</div><nav>__NAV__</nav><button id="print">打印或另存为 PDF</button></aside>
<main><article>__BODY__</article></main>
<dialog><button>关闭大图</button><img alt="实机截图"></dialog>
<script>
const find=s=>document.querySelector(s), doc=find('article'), query=find('#query'), info=find('#info'), side=find('aside'), dialog=find('dialog');
function sidebar(on){side.classList.toggle('shown',on);find('#open').setAttribute('aria-expanded',on)}
find('#open').onclick=()=>sidebar(!side.classList.contains('shown'));
find('nav').onclick=()=>sidebar(false);find('main').addEventListener('click',()=>sidebar(false));
find('#print').onclick=()=>window.print();
const sections=[...document.querySelectorAll('section')], links=[...document.querySelectorAll('nav a')];
let current;
function update(){
 const idx=sections.filter(s=>s.getBoundingClientRect().top<130).length-1;
 if(current===idx)return;current=idx;
 links.forEach((a,i)=>a.toggleAttribute('data-active',idx===i));
 if(idx>=0&&innerWidth>930){
  const r=links[idx].getBoundingClientRect();
  if(r.bottom>innerHeight||r.top<0)side.scrollTop+=r.top-innerHeight/2;
 }
}
window.addEventListener('scroll',update,{passive:true});update();
let hits=[],pos=-1;
function focusHit(delta=1){
 if(!hits.length)return;
 if(pos>=0)hits[pos].className='';
 pos=pos<0?(delta<0?hits.length-1:0):(pos+delta+hits.length)%hits.length;
 const el=hits[pos];el.className='hit';el.scrollIntoView({block:'center',inline:'center'});
 info.textContent='第 '+(pos+1)+' 处 / 共 '+hits.length+' 处';
}
function search(){
 hits.forEach(e=>e.replaceWith(e.textContent));doc.normalize();hits=[];pos=-1;
 const term=query.value.trim().toLowerCase();info.textContent=term?'没有匹配内容':'回车查找下一处';
 if(!term)return;
 const walker=document.createTreeWalker(doc,NodeFilter.SHOW_TEXT), list=[];
 while(walker.nextNode())list.push(walker.currentNode);
 for(const original of list){
  let node=original,at;
  while((at=node.data.toLowerCase().indexOf(term))!==-1){
   let found=node.splitText(at);node=found.splitText(term.length);
   const tag=document.createElement('mark');tag.textContent=found.data;found.replaceWith(tag);hits.push(tag);
  }
 }
 focusHit();
}
query.oninput=search;
query.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing){focusHit(e.shiftKey?-1:1);sidebar(false)}};
find('#prev').onclick=()=>{focusHit(-1);sidebar(false)};find('#next').onclick=()=>{focusHit();sidebar(false)};
document.addEventListener('keydown',e=>{if(e.key==='Escape')sidebar(false)});
document.querySelectorAll('.preview').forEach(b=>b.onclick=()=>{
 const photo=b.querySelector('img');find('dialog img').src=photo.src;find('dialog img').alt=photo.alt;dialog.showModal();
});
dialog.onclick=()=>dialog.close();
</script></body></html>"""
output = SRC.with_suffix(".html")
output.write_text(template.replace("__VERSION__", f"V{version[1]} · {version[2]}").replace("__BODY__", body).replace("__NAV__", "\n".join(nav)), encoding="utf-8")
print(f"{output.name}: {len(blocks)} sections, {body.count('<table>')} tables, {body.count('<figure>')} images")
