# web/*.tpl + _style.css + _common.js → web/*.html (코어에 넣는 페이지)
import os,glob
d=os.path.dirname(os.path.abspath(__file__))
css=open(os.path.join(d,'_style.css'),encoding='utf-8').read(); js=open(os.path.join(d,'_common.js'),encoding='utf-8').read()
for t in glob.glob(os.path.join(d,'*.tpl')):
    open(t[:-4]+'.html','w',encoding='utf-8').write(open(t,encoding='utf-8').read().replace('/*CSS*/',css).replace('/*JS*/',js))
