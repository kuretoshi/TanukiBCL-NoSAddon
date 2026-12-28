'use strict';
const $=s=>document.querySelector(s), $$=s=>Array.from(document.querySelectorAll(s));
const actions={
  Main:['立ち',0,'頭頂はY=118、足元はY=334。胴幅128px、バイザー98×69pxです。右向きで描き、透明な余白も残します。'],
  Move:['歩行',24,'2・8コマ目で脚を大きく伸ばし、5〜6・11〜12コマ目で接地。顔は胴体と一緒に動かします。'],
  Climb:['上り',24,'背面の13コマ。手と反対側の足で支えます。左右の握り位置は橙のマークに合わせます。'],
  ClimbDown:['下り',12,'背面の6コマ。両手と足を固定して、マントなどの布だけをなびかせます。'],
  EnterVent:['ベント',0,'頭と胴を低くして収めます。出るときも同じ1コマを使います。'],
  Zipline:['ジップライン',12,'手はゲーム本体が描画します。(220, 55) は空けて、頭頂から靴底まで216pxを保ちます。']
};
const labels={Skin:'スキン',Hat:'ハット',Visor:'バイザー'};
const poses=Object.keys(actions), slots=Object.keys(labels), refs={}, work={Super:{},Evil:{}}, names={Super:'',Evil:''};
const total=poses.reduce((n,p)=>n+(p.startsWith('Climb')?2:3),0);
const blank=()=>document.createElement('canvas');
function sheet(p) {const c=blank();c.width=300*kit.counts[p];c.height=375;return c;}
const key=(part,p)=>part+'_'+p;
const rear=p=>p==='Climb'||p==='ClimbDown';
const slotsFor=p=>rear(p)?['Skin','Hat']:slots;
const countFor=entries=>poses.reduce((sum,p)=>sum+slotsFor(p).filter(s=>entries[key(s,p)]).length,0);
const two=n=>String(n).padStart(2,'0');
let role='Super',pose='Move',playing=!matchMedia('(prefers-reduced-motion: reduce)').matches;
let frame=0,time=0,clock=0,raf=0,target=null,busy=false;
const visible={Skin:true,Hat:true,Visor:true};
const guideCache={};
function imageFrom(src){
  return new Promise((resolve,reject)=>{
    const img=new Image();
    img.onload=()=>resolve(img);img.onerror=()=>reject(Error('画像を開けません。RGBの透過PNGで保存し直してください。'));img.src=src;
  });
}
function motion(p,i){
  if(p==='Move'){
    const [dx,dy,,x1,y1,,,x2,y2]=kit.run[i];
    return {head:[166+dx,118+dy],feet:[[x1,y1],[x2,y2]],hands:[]};
  }
  if(p==='Climb'){
    const [dx,dy,lx,ly,rx,ry,left,right]=kit.climb[i];
    return {head:[158+dx,90+dy],hands:[[lx,ly],[rx,ry]],feet:[left,right].map((v,j)=>
      [158+dx+(j?1:-1)*(27+Math.floor(v/5)),301-Math.round(.8*v)])};
  }
  if(p==='ClimbDown')return {head:[165,127],hands:kit.descentHands,feet:[[138,338],[192,338]]};
  if(p==='Zipline'){
    const [[dx,dy],[,x1],[,x2,y2]]=kit.ride[i];
    return {head:[166+dx,118+dy],hands:[[220,55]],feet:[[x1,334+dy],[x2,y2]]};
  }
  if(p==='Main')return {head:[166,118],hands:[],feet:[[136,334],[201,334]]};
  return {head:[158,164],hands:[],feet:[[133,302],[188,302]]};
}
function drawGuides(p){
  if(guideCache[p])return guideCache[p];
  const c=sheet(p),g=c.getContext('2d');
  function line(x,y,x2,y2,color,width=1.5,dash=[]){
    g.strokeStyle=color;g.lineWidth=width;g.setLineDash(dash);
    g.beginPath();g.moveTo(x,y);g.lineTo(x2,y2);g.stroke();
  }
  function mark(x,y,r,color){
    g.setLineDash([]);g.strokeStyle=color;g.lineWidth=2;g.beginPath();g.arc(x,y,r,0,Math.PI*2);g.stroke();
    line(x-r-4,y,x+r+4,y,color);line(x,y-r-4,x,y+r+4,color);
  }
  for(let i=0;i<kit.counts[p];i++){
    g.save();g.translate(300*i,0);
    const {head,hands,feet}=motion(p,i);
    const x=300*kit.pivot[0],y=375*(1-kit.pivot[1]);
    g.setLineDash([]);g.lineWidth=2;g.strokeStyle='#32627798';g.strokeRect(1,1,298,373);
    g.fillStyle='#243d54';g.fillRect(8,8,35,21);g.fillStyle='white';g.font='bold 14px monospace';g.fillText(two(i+1),17,23);
    line(x,4,x,371,'#008f91a0',1,[5,5]);line(4,y,296,y,'#008f91a0',1,[5,5]);
    mark(x,y,5,'#00b9a3');
    if(head)line(head[0]-34,head[1],head[0]+34,head[1],'#047269',2);
    for(const [u,v] of feet)line(u-17,v,u+17,v,'#2678fd',3);
    for(const [u,v] of hands)mark(u,v,12,'#fc881c');
    g.restore();
  }
  return guideCache[p]=c;
}
function referenceSheet(p,r,part){
  const c=sheet(p);
  c.getContext('2d').drawImage(refs[r][key(part,p)],0,0);
  return c;
}
// Keep reference pixels out of the paint layers. Select Skin on open and
// protect the guide and reference layers from accidental brush strokes.
function psdFile(p,r){
  const c=sheet(p),ctx=c.getContext('2d'),children=[];
  for(const kind of [r==='Super'?'Evil':'Super',r]){
    for(const part of slotsFor(p)){
      const canvas=referenceSheet(p,kind,part);
      children.push({name:'REF '+kind+' '+part,canvas,opacity:.4,hidden:kind!==r,protected:{all:true}});
      if(kind===r){ctx.globalAlpha=.4;ctx.drawImage(canvas,0,0);}
    }
  }
  const active=children.length;
  for(const part of slotsFor(p))children.push({name:part,canvas:sheet(p)});
  const guide=drawGuides(p);
  children.push({name:'GUIDE',canvas:guide,protected:{all:true}});
  children.forEach((l,i)=>l.id=i+1);
  ctx.globalAlpha=1;ctx.drawImage(guide,0,0);
  const guides=Array.from({length:kit.counts[p]-1},(_,i)=>({direction:'vertical',location:300*(i+1)}));
  const psd={width:c.width,height:c.height,canvas:c,children,
    imageResources:{gridAndGuidesInformation:{guides},layerState:active,layerSelectionIds:[children[active].id]}};
  return new Uint8Array(agPsd.writePsd(psd,{noBackground:true,trimImageData:false}));
}
async function pngBytes(canvas){
  const blob=await new Promise(resolve=>canvas.toBlob(resolve,'image/png'));
  if(!blob)throw Error('PNGを書き出せません。');
  return new Uint8Array(await blob.arrayBuffer());
}
function base64(bytes){
  let s='';
  for(let i=0;i<bytes.length;i+=16384)s+=String.fromCharCode(...bytes.subarray(i,i+16384));
  return btoa(s);
}
async function exportTemplates(p){
  const guide=sheet(p),g=guide.getContext('2d');
  g.globalAlpha=.4;
  for(const part of slotsFor(p))g.drawImage(refs.Super[key(part,p)],0,0);
  g.globalAlpha=1;g.drawImage(drawGuides(p),0,0);
  const files={['PSD/'+p+'.psd']:base64(psdFile(p,'Super')),['Guide/'+p+'.png']:base64(await pngBytes(guide))};
  const empty=base64(await pngBytes(sheet(p)));
  for(const part of slotsFor(p))files['PNG/'+key(part,p)+'.png']=empty;
  return files;
}
function download(name,data,type){
  const url=URL.createObjectURL(new Blob([data],{type}));
  const a=document.createElement('a');a.href=url;a.download=name;a.click();setTimeout(()=>URL.revokeObjectURL(url),30000);
}
function report(text,warn=false){$('#report').textContent=text;$('#report').classList.toggle('warn',warn);}
function pressed(selector,on){$(selector).setAttribute('aria-pressed',String(on));}
const on=selector=>$(selector).getAttribute('aria-pressed')==='true';
function draw(c,index,guides=false){
  const g=c.getContext('2d');g.save();g.clearRect(0,0,c.width,c.height);
  g.scale(c.width/300,c.height/375);
  if(on('#flip')){g.translate(300,0);g.scale(-1,1);}
  function tile(src){g.drawImage(src,index*300,0,300,375,0,0,300,375);}
  for(const part of slotsFor(pose)){
    if(!visible[part])continue;
    const k=key(part,pose),own=work[role][k];
    if(own)tile(own.image);
    else if($('#sample').checked)tile(refs[role][k]);
  }
  if(guides)tile(drawGuides(pose));
  g.restore();
}
function paint(){
  draw($('#preview'),frame,on('#guides'));
  $('output').textContent=two(frame+1)+' / '+two(kit.counts[pose]);
  $('#seek').value=frame;
  $$('#frames button').forEach((el,i)=>el.setAttribute('aria-pressed',String(i===frame)));
}
function run(now){
  if(!playing||kit.counts[pose]<2)return;
  if(clock)time=(time+(now-clock)*actions[pose][1]*Number($('#speed').value)/1000)%kit.counts[pose];
  clock=now;
  if(frame!==Math.floor(time)){frame=Math.floor(time);paint();}
  raf=requestAnimationFrame(run);
}
function playback(){
  cancelAnimationFrame(raf);clock=0;
  const single=kit.counts[pose]===1;
  for(const id of ['play','prev','next','speed','seek'])$('#'+id).disabled=single;
  $('#play').textContent=(!single&&playing)?'一時停止':'再生';
  if(!single&&playing)raf=requestAnimationFrame(run);
}
function seek(i){
  playing=false;time=frame=(i+kit.counts[pose])%kit.counts[pose];paint();playback();
}
function changePose(p){pose=p;time=frame=0;refresh();playback();}
function refresh(){
  const n=kit.counts[pose],entries=work[role];
  for(const b of $$('[data-pose]'))b.setAttribute('aria-pressed',String(b.dataset.pose===pose));
  for(const b of $$('[data-role]'))b.setAttribute('aria-pressed',String(b.dataset.role===role));
  $('#seek').max=n-1;
  $('#size').textContent=n*300+' × 375 px'+(n>1?'  /  '+actions[pose][1]+' fps':'');
  $('#hint').textContent=actions[pose][2];
  let sample=false,custom=false;
  for(const s of slots){
    const data=entries[key(s,pose)],applicable=slotsFor(pose).includes(s);
    const parent=$('#layer'+s);
    const info=parent.querySelector('span');
    info.classList.toggle('user',!!data);
    info.textContent=!applicable?'背面のため不要':data?'読込済み · '+data.file:$('#sample').checked?'標準見本':'未作成';
    parent.querySelector('input').disabled=!applicable;
    parent.querySelector('button').disabled=!applicable;
    parent.querySelector('button:last-child').disabled=!data;
    if(applicable&&visible[s]){if(data)custom=true;else if($('#sample').checked)sample=true;}
  }
  $('#status').textContent=custom?(sample?'作画 ＋ 標準見本':'作画のみ'):(sample?'標準見本':'表示なし');
  $('#frames').replaceChildren();
  for(let i=0;i<n;i++){
    const c=blank();c.width=108;c.height=135;draw(c,i);
    const b=document.createElement('button');b.append(c);b.ariaLabel=(i+1)+'コマ目';b.onclick=()=>seek(i);
    $('#frames').append(b);
  }
  const count=countFor(entries);
  $('#progress').textContent=count+' / '+total+' 枚';
  $('#save').disabled=!count||busy;
  $('#checklist').replaceChildren();
  for(const p of poses){
    const parts=slotsFor(p);
    const present=parts.filter(s=>entries[key(s,p)]).length;
    const item=document.createElement('button');
    const short=['立ち','歩行','上り','下り','ベント','滑走'][poses.indexOf(p)];
    item.textContent=short+'\n'+present+'/'+parts.length;
    item.setAttribute('aria-current',String(pose===p));item.title=actions[p][0];
    item.onclick=()=>changePose(p);
    if(present===parts.length)item.className='done';
    $('#checklist').append(item);
  }
  $('#summary').textContent=count===total?'全動作の素材が揃いました。ZIPには見本とガイドは入りません。':
    '1部位から保存できます。見本とガイドは入りません。';
  paint();
}
function verify(c,part,p,file){
  const g=c.getContext('2d',{willReadFrequently:true});
  const {data}=g.getImageData(0,0,c.width,c.height);
  const warnings=[];
  let empty=[],touch=false,filled=false;
  function ink(x,y){return data[(y*c.width+x)*4+3]>0;}
  for(let i=0;i<kit.counts[p];i++){
    const x0=i*300;
    let count=0;
    for(let y=0;y<375;y++)for(let x=0;x<300;x++){
      if(!ink(x0+x,y))continue;
      count++;if((!x||!y||x===299||y===374)&&data[(y*c.width+x0+x)*4+3]>32)touch=true;
    }
    if(!count)empty.push(i+1);
    if(count===300*375)filled=true;
  }
  if(empty.length===kit.counts[p])return null;
  if(filled)throw Error(file+' は背景が不透明です。背景を非表示にしてください。');
  if(empty.length)warnings.push('空のコマ '+empty.join('・'));
  if(touch)warnings.push('輪郭が枠に接しています');
  if(p==='Zipline'){
    const overlaps=[];
    for(let i=0;i<kit.counts[p];i++){
      let grip=false;
      for(let x=210;x<=230;x++)for(let y=45;y<=65;y++)if(ink(i*300+x,y))grip=true;
      if(grip)overlaps.push(i+1);
    }
    if(overlaps.length)warnings.push('ゲーム本体の握り手と重なっています '+overlaps.join('・')+'コマ目');
  }
  return {file,image:c,warnings};
}
function checkSize(p,w,h,file){
  if(w!==kit.counts[p]*300||h!==375)
    throw Error(file+' は '+w+' × '+h+' px です。'+p+' は '+(kit.counts[p]*300)+' × 375 px で保存してください。');
}
async function decode(file,forced){
  if(file.size>96*1024*1024)throw Error('大きなファイルです。部位を統合してPNGで読み込んでください。');
  const out={},stem=file.name.replace(/\.(png|psd)$/i,'');
  const result=(part,p,c,bytes)=>{
    const data=verify(c,part,p,file.name);
    if(data)out[key(part,p)]={...data,bytes};
  };
  const bytes=new Uint8Array(await file.arrayBuffer());
  const view=new DataView(bytes.buffer);
  if(/\.psd$/i.test(file.name)&&!forced){
    const p=poses.find(p=>p.toLowerCase()===stem.toLowerCase());
    if(!p)throw Error('PSDの名前を Main.psd や Move.psd など、動作名に戻してください。');
    if(bytes.length<26||view.getUint32(0)!==0x38425053||view.getUint16(4)!==1||view.getUint16(22)!==8||view.getUint16(24)!==3)
      throw Error(file.name+' はRGB 8bitのPSDで保存してください。');
    checkSize(p,view.getUint32(18),view.getUint32(14),file.name);
    const doc=agPsd.readPsd(bytes,{skipCompositeImageData:true,skipThumbnail:true,skipLinkedFilesData:true,totalMemoryLimit:200*1024*1024});
    for(const s of slotsFor(p)){
      const found=doc.children.filter(a=>a.name===s);
      if(!found.length)continue;
      const l=found[0];
      if(found.length!==1||l.children||l.mask||l.vectorMask||l.effects||l.clipping||l.adjustment||l.text||l.placedLayer||
          (l.blendMode&&l.blendMode!=='normal'))
        throw Error(s+' を通常の1枚の描画レイヤーに統合するか、透過PNGで読み込んでください。');
      if(!l.canvas)continue;
      const c=sheet(p),g=c.getContext('2d');
      g.globalAlpha=(l.opacity??1)*(l.fillOpacity??1);g.drawImage(l.canvas,l.left||0,l.top||0);
      result(s,p,c);
    }
    return {out,p};
  }
  if(!/\.png$/i.test(file.name)||bytes.length<25||view.getUint32(0)!==0x89504e47)throw Error('透過PNGか作画用PSDを選択してください。');
  const pair=forced||poses.flatMap(p=>slots.map(s=>[s,p])).find(([s,p])=>stem.toLowerCase()===key(s,p).toLowerCase());
  if(!pair)throw Error(file.name+' は Skin_Move.png のように命名するか、部位の「差し替え」で選択してください。');
  const [s,p]=pair;
  if(!slotsFor(p).includes(s))throw Error('背面のバイザーは使用しません。');
  checkSize(p,view.getUint32(16),view.getUint32(20),file.name);
  const url=URL.createObjectURL(file);
  try{
    const img=await imageFrom(url);
    checkSize(p,img.naturalWidth,img.naturalHeight,file.name);
    const c=sheet(p);c.getContext('2d',{willReadFrequently:true}).drawImage(img,0,0);
    result(s,p,c,bytes);
  }finally{URL.revokeObjectURL(url);}
  return {out,p};
}
async function importFiles(files,forced=null){
  if(busy||!files.length)return;
  busy=true;$('#save').disabled=true;
  const who=role, errors=[], staged={};
  let first;
  try{
    for(const file of files){
      try{
        const {out,p}=await decode(file,forced);
        if(!Object.keys(out).length)throw Error(file.name+' の作画レイヤーは空です。既存の絵は保持します。');
        if(Object.keys(out).some(k=>staged[k]))throw Error(file.name+' の部位が重複しています。ファイルを分けて読み込んでください。');
        Object.assign(staged,out);first??=p;
      }catch(e){errors.push(String(e.message||e));}
    }
    Object.assign(work[who],staged);
    if(who===role&&first&&files.length===1)changePose(first);
    const warnings=Object.entries(staged).flatMap(([k,v])=>v.warnings.map(w=>k+' · '+w));
    report([Object.keys(staged).length+'枚を読み込みました。',...errors,...warnings].join('\n'),!!(errors.length+warnings.length));
  }finally{busy=false;refresh();}
}
async function saveArtwork(){
  if(busy)return;
  const who=role,entries=Object.entries(work[role]),files={};
  const name=$('#name').value.trim()||'HeroCostume';
  if(!entries.length)return;
  const record={format:'TanukiBCL Hero Artwork 1',role:who,name,author:$('#author').value.trim(),
    frameSize:[300,375],pivot:kit.pivot,pixelsPerUnit:kit.ppu,files:[]};
  busy=true;$('#save').disabled=true;
  try{
    for(const [k,v] of entries){
      const [part,p]=k.split('_'),path='Artwork/'+k+'.png';
      files[path]=v.bytes||await pngBytes(v.image);
      record.files.push({path,slot:part,pose:p,frames:kit.counts[p],fps:actions[p][1],warnings:v.warnings});
    }
    files['costume.json']=fflate.strToU8(JSON.stringify(record,null,2)+'\n');
    const safe=name.replace(/[\\/:*?"<>|\u0000-\u001f]/g,'_');
    download(who+'-'+safe+'.zip',fflate.zipSync(files,{level:0}),'application/zip');
    const warnings=record.files.flatMap(f=>f.warnings.map(w=>f.slot+' '+f.pose+' · '+w));
    report([entries.length+'枚の制作用ZIPを保存しました。ゲームへの登録は別途必要です。',...warnings].join('\n'),!!warnings.length);
  }catch(e){report(e.message,true);}finally{busy=false;refresh();}
}
function choose(forced){
  target=forced;const input=$('#upload');
  input.multiple=!forced;input.accept=forced?'.png':'.png,.psd';input.value='';input.click();
}
async function init(){
  await Promise.all(Object.entries(kit.roles).flatMap(([r,items])=>{
    refs[r]={};
    return Object.entries(items).map(async([k,data])=>{refs[r][k]=await imageFrom(data);});
  }));
  for(const p of poses){
    const b=document.createElement('button');b.dataset.pose=p;
    b.textContent=actions[p][0];const small=document.createElement('small');
    small.textContent=kit.counts[p]+'コマ';b.append(small);
    b.onclick=()=>changePose(p);$('nav').append(b);
  }
  for(const s of [...slots].reverse()){
    const row=document.createElement('div');row.id='layer'+s;row.className='layer';
    row.innerHTML='<input type="checkbox" checked aria-label="'+labels[s]+'の表示"><div><strong>'+labels[s]+'</strong><span></span></div><button>差し替え</button><button title="読み込んだ素材を外す" aria-label="'+labels[s]+'の素材を外す">×</button>';
    row.querySelector('input').onchange=e=>{visible[s]=e.target.checked;refresh();};
    row.querySelector('button').onclick=()=>choose([s,pose]);
    row.querySelector('button:last-child').onclick=()=>{delete work[role][key(s,pose)];report(labels[s]+'の読み込みを解除しました。');refresh();};
    $('#layers').append(row);
  }
  for(const b of $$('[data-role]'))b.onclick=()=>{
    if(busy)return;
    names[role]=$('#name').value;role=b.dataset.role;$('#name').value=names[role];
    report('役職ごとに作画データを分けて保持します。');refresh();
  };
  for(const b of $$('[data-bg]'))b.onclick=()=>{
    $('#stage').className=b.dataset.bg;
    for(const t of $$('[data-bg]'))t.setAttribute('aria-pressed',String(t===b));
  };
  for(const id of ['#guides','#flip'])$(id).onclick=()=>{pressed(id,!on(id));refresh();};
  $('#sample').onchange=refresh;
  $('#play').onclick=()=>{playing=!playing;playback();};
  $('#prev').onclick=()=>seek(frame-1);$('#next').onclick=()=>seek(frame+1);
  $('#seek').oninput=e=>seek(Number(e.target.value));
  $('#drop').onclick=()=>choose(null);
  $('#upload').onchange=e=>importFiles(Array.from(e.target.files),target);
  $('#save').onclick=saveArtwork;
  $('#template').onclick=()=>download(pose+'.psd',psdFile(pose,role),'image/vnd.adobe.photoshop');
  document.addEventListener('dragover',e=>{e.preventDefault();document.body.classList.add('drag');});
  document.addEventListener('dragleave',e=>{if(!e.relatedTarget)document.body.classList.remove('drag');});
  document.addEventListener('drop',e=>{
    e.preventDefault();document.body.classList.remove('drag');importFiles(Array.from(e.dataTransfer.files));
  });
  document.addEventListener('keydown',e=>{
    if(e.target.matches('input,button,select'))return;
    if(e.key==='ArrowRight')seek(frame+1);
    if(e.key==='ArrowLeft')seek(frame-1);
    if(e.code==='Space'){e.preventDefault();$('#play').click();}
  });
  report('見本は表示専用です。作画データはこの画面を閉じるまで保持されます。');
  refresh();playback();
}
const ready=init().catch(e=>{report('初期化に失敗しました。'+e.message,true);throw e;});
