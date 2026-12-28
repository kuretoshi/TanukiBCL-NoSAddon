// Assemble the artist kit from this checkout. No game install is needed.
const fs = require('node:fs');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const {chromium} = require('playwright');
const {zipSync, strToU8} = require('fflate');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.resolve(__dirname, p), 'utf8');
const project = p => path.join(root, p);
const output = project('dist');
const doc = project('docs/design/hero-costume-template');
const readProject = p => fs.readFileSync(project(p), 'utf8');
const art = readProject('scripts/hero_part_art.py');
const spec = JSON.parse(readProject('docs/artwork/hero-parts.json'));
const counts = spec.heroes.Super.poses;
const slots = ['Skin', 'Hat', 'Visor'];
if (JSON.stringify(counts) !== JSON.stringify(spec.heroes.Evil.poses) ||
    JSON.stringify(counts) !== JSON.stringify({Main:1,Move:12,Climb:13,ClimbDown:6,EnterVent:1,Zipline:12}))
    throw Error('Review template timing and sizes after a change to hero-parts.json');
function motionTable(name, columns) {
    const start = art.indexOf('\n' + name + ' = (');
    if (start < 0) throw Error('Missing motion table: ' + name);
    const rows = art.slice(start, art.indexOf('\n)', start)).split('\n').filter(x=>x.trim().startsWith('(('))
        .map(line=>line.match(/-?\d+/g).map(Number));
    if (rows.some(r=>r.length!==columns)) throw Error('Unexpected motion columns: ' + name);
    return rows;
}
const run = motionTable('RUN',10), climb = motionTable('CLIMB',8);
if (run.length!==counts.Move || climb.length!==counts.Climb) throw Error('Unexpected animation length');
const config = {counts, run, climb, ride:spec.ride, descentHands:spec.descentHands, roles:{}, pivot:spec.nativePivot, ppu:spec.pixelsPerUnit};
for (const role of ['Super','Evil']) {
    const bundle = config.roles[role] = {};
    for (const pose of Object.keys(counts)) for (const part of slots) {
        const folder = part==='Visor'?'visors':'hats';
        const bytes=fs.readFileSync(project('addon/MoreCosmic/'+folder+'/TanukiHeroParts/'+role+part+'/'+pose+'.png'));
        if (bytes.readUInt32BE(16)!==300*counts[pose] || bytes.readUInt32BE(20)!==375) throw Error(role+part+pose);
        bundle[part+'_'+pose] = 'data:image/png;base64,'+bytes.toString('base64');
    }
}
const licenses = ['ag-psd','pako','base64-js','fflate'].map(p=>p+'\n'+read('node_modules/'+p+'/LICENSE')).join('\n\n');
function embed(source) {
    return '<script>\n'+source.replace(/<\/script/gi,'<\\/script')+'\n</script>';
}
const version=JSON.parse(readProject('addon/addon.meta')).Version;
const html=read('index.html').replace('{{VERSION}}',version).replace('<!-- APP -->',()=>[
    '<!--\n'+licenses.replace(/-->/g,'-- >')+'\n-->',
    embed(read('node_modules/ag-psd/dist/bundle.js')),
    embed(read('node_modules/fflate/umd/index.js')),
    embed('const kit = '+JSON.stringify(config)+';'),
    embed(read('app.js'))
].join('\n'));
fs.mkdirSync(output,{recursive:true});
const tool=path.join(output,'HeroCostumeStudio.html');
fs.writeFileSync(tool,html);
(async()=>{
    const browser=await chromium.launch({channel:process.env.HERO_BROWSER||'chrome',headless:true});
    try {
        const page=await browser.newPage({reducedMotion:'reduce'});
        page.on('pageerror',e=>console.error(e));
        await page.goto(pathToFileURL(tool).href);
        await page.evaluate(()=>ready);
        const entries={
            'START_HERE.txt':strToU8(fs.readFileSync(path.join(doc,'README.md'),'utf8')),
            'HeroCostumeStudio.html':strToU8(html),
            'LICENSES.txt':strToU8(licenses)
        };
        for (const pose of Object.keys(counts)) {
            const files = await page.evaluate(async p=>exportTemplates(p),pose);
            for (const [file,data] of Object.entries(files)) entries[file]=Buffer.from(data,'base64');
        }
        const file=path.join(doc,'TanukiBCL-HeroCostume-Template.zip');
        fs.writeFileSync(file,zipSync(entries,{level:6}));
        console.log('Created '+file+' ('+Object.keys(entries).length+' entries)');
    } finally { await browser.close(); }
})().catch(err=>{console.error(err); process.exitCode=1;});
