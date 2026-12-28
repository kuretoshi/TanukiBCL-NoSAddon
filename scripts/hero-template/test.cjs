const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const {unzipSync,strFromU8} = require('fflate');
const {chromium}=require('playwright');
const {initializeCanvas,readPsd,writePsd}=require('ag-psd');
const dist=path.resolve(__dirname,'../../dist');
const bundle=unzipSync(fs.readFileSync(path.resolve(__dirname,'../../docs/design/hero-costume-template/TanukiBCL-HeroCostume-Template.zip')));
const html=path.join(dist,'HeroCostumeStudio.html');
assert(fs.readFileSync(html).equals(bundle['HeroCostumeStudio.html']));
const version=JSON.parse(fs.readFileSync(path.resolve(__dirname,'../../addon/addon.meta'),'utf8')).Version;
assert(strFromU8(bundle['HeroCostumeStudio.html']).includes(version));
const counts={Main:1,Move:12,Climb:13,ClimbDown:6,EnterVent:1,Zipline:12};
initializeCanvas(()=>{throw Error('Unexpected canvas');},(width,height)=>({width,height,data:new Uint8ClampedArray(width*height*4)}));
function inspect(data){return readPsd(data,{useImageData:true,skipThumbnail:true,skipCompositeImageData:true});}
let sample;
for(const [p,n] of Object.entries(counts)){
    const parts=p.startsWith('Climb')?['Skin','Hat']:['Skin','Hat','Visor'];
    const doc=inspect(bundle['PSD/'+p+'.psd']);
    assert.deepEqual([doc.width,doc.height],[300*n,375]);
    const guides=doc.imageResources.gridAndGuidesInformation.guides;
    assert.deepEqual(guides.map(g=>g.location),Array.from({length:n-1},(_,i)=>300*(i+1)));
    assert.equal(doc.children.length,parts.length*3+1);
    const active=doc.children[doc.imageResources.layerState];
    assert.equal(active.name,'Skin');
    assert.deepEqual(doc.imageResources.layerSelectionIds,[active.id]);
    assert(doc.children.find(l=>l.name==='GUIDE').protected.all);
    for(const s of parts){
        const layer=doc.children.find(l=>l.name===s);
        assert(layer && !layer.hidden);
        assert.equal(layer.imageData.width,300*n);
        assert(!layer.imageData.data.some(Boolean),'nonempty paint layer');
        for(const role of ['Super','Evil']){
            const ref=doc.children.find(l=>l.name==='REF '+role+' '+s);
            assert.equal(ref.hidden,role==='Evil');assert(ref.imageData.data.some(Boolean));assert(ref.protected.all);
        }
        for(const file of ['Guide/'+p+'.png','PNG/'+s+'_'+p+'.png']){
            const view=Buffer.from(bundle[file]);
            assert.deepEqual([view.readUInt32BE(16),view.readUInt32BE(20)],[300*n,375]);
        }
    }
    if(p==='Main'){
        // Two pixels on a cropped paint layer. Only this RGBA content may
        // survive import, despite the six reference layers and top guide.
        const hat=doc.children.find(l=>l.name==='Hat');
        hat.imageData={width:2,height:1,data:new Uint8ClampedArray([10,77,230,255,127,42,64,255])};
        hat.left=100;hat.top=71;hat.right=102;hat.bottom=72;
        sample=Buffer.from(writePsd(doc,{noBackground:true}));
    }
}
assert.equal(Object.keys(bundle).filter(p=>p.startsWith('PNG/')).length,16);
console.log('PASS 6 layered PSD files, 16 blank paint layers and PNGs, 45 frame positions, guides and two sets of references.');
(async()=>{
    const browser=await chromium.launch({channel:process.env.HERO_BROWSER||'chrome',headless:true});
    try{
        const page=await browser.newPage({reducedMotion:'reduce',viewport:{width:1220,height:865},acceptDownloads:true});
        const errors=[];
        page.on('pageerror',e=>errors.push(e.message));
        page.on('request',req=>{if(/^https?:/.test(req.url()))errors.push(req.url());});
        await page.goto(pathToFileURL(html).href);
        await page.evaluate(()=>ready);
        assert.deepEqual(await page.evaluate(()=>motion('Main',0)),{head:[166,118],hands:[],feet:[[136,334],[201,334]]});
        assert.deepEqual(await page.evaluate(()=>kit.run.map((_,i)=>motion('Move',i).head[1])),[94,89,96,107,141,141,82,79,85,108,141,141]);
        assert(await page.evaluate(()=>kit.ride.every((_,i)=>{
            const m=motion('Zipline',i);
            return m.feet[0][1]-m.head[1]===216 && m.hands[0][0]===220 && m.hands[0][1]===55;
        })));
        assert.deepEqual(await page.evaluate(async()=>{
            const c=sheet('Zipline'),g=c.getContext('2d');
            g.drawImage(await imageFrom(kit.roles.Super.Skin_Zipline),0,0);
            const test=()=>verify(c,'Skin','Zipline','Skin_Zipline.png').warnings.length;
            const initial=test();g.fillRect(220,55,3,3);
            return [initial,test()];
        }),[0,1]);
        assert.deepEqual(await page.evaluate(()=>motion('ClimbDown',0).hands),[[97,93],[233,93]]);
        assert.deepEqual(await page.evaluate(()=>motion('Climb',0).hands),[[53,224],[235,61]]);
        for(const role of ['Super','Evil']){
            await page.locator('[data-role='+role+']').click();
            for(const [p,n] of Object.entries(counts)){
                await page.locator('[data-pose='+p+']').click();
                assert.equal(await page.locator('#frames button').count(),n);
                assert.equal(await page.locator('#layerVisor input').isDisabled(),p.startsWith('Climb'));
                if(n>1){
                    await page.click('#prev');assert.equal(await page.locator('#seek').inputValue(),String(n-1));
                    await page.click('#next');assert.equal(await page.locator('#seek').inputValue(),'0');
                }
            }
        }
        const download=async id=>{
            const [result]=await Promise.all([page.waitForEvent('download'),page.click(id)]);
            return fs.readFileSync(await result.path());
        };
        const evil=inspect(await download('#template'));
        assert(!evil.children.find(l=>l.name==='REF Evil Skin').hidden);
        const upload=async(name,buffer)=>{
            await page.locator('#upload').setInputFiles({name,mimeType:name.endsWith('.png')?'image/png':'image/vnd.adobe.photoshop',buffer});
            await page.waitForFunction(()=>!busy);
        };
        await upload('Main.psd',sample);
        assert.equal(await page.locator('#progress').innerText(),'1 / 16 枚',await page.locator('#report').innerText());
        await upload('Main.psd',Buffer.from(bundle['PSD/Main.psd']));
        assert.equal(await page.locator('#progress').innerText(),'1 / 16 枚');
        await upload('Skin_Move.png',Buffer.from(bundle['PNG/Skin_Main.png']));
        assert.match(await page.locator('#report').innerText(),/3600 × 375/);
        await page.click('#guides');await page.click('#flip');await page.click('#layerHat input');
        await page.fill('#name','Test 01');
        await page.fill('#author','Test artist');
        const data=unzipSync(await download('#save'));
        assert.deepEqual(Object.keys(data).sort(),['Artwork/Hat_Main.png','costume.json']);
        const meta=JSON.parse(strFromU8(data['costume.json']));
        assert.equal(meta.name,'Test 01');assert.equal(meta.role,'Evil');assert.equal(meta.author,'Test artist');
        assert.deepEqual(await page.evaluate(async b64=>{
            const img=await imageFrom('data:image/png;base64,'+b64);
            const c=sheet('Main'),g=c.getContext('2d');g.drawImage(img,0,0);
            return [g.getImageData(0,0,300,375).data.filter((x,i)=>i%4===3&&x>0).length,...g.getImageData(100,71,2,1).data];
        },Buffer.from(data['Artwork/Hat_Main.png']).toString('base64')),[2,10,77,230,255,127,42,64,255]);
        await page.click('[data-role=Super]');
        assert(await page.locator('#save').isDisabled());
        await upload('Hat_Main.png',Buffer.from(data['Artwork/Hat_Main.png']));
        const roundtrip=unzipSync(await download('#save'));
        assert.deepEqual(roundtrip['Artwork/Hat_Main.png'],data['Artwork/Hat_Main.png']);
        await page.click('[data-pose=Move]');await page.click('#play');
        await page.waitForFunction(()=>frame!==0);await page.click('#play');
        for(const width of [320,375,768,1024,1200]){
            await page.setViewportSize({width,height:810});
            assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),'overflow at width '+width);
        }
        assert.deepEqual(errors,[]);
        console.log('PASS two roles, playback, offline use, dimensions, empty-layer handling, PSD and PNG round trips, no guide/reference leakage, desktop and mobile layouts.');
    }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
