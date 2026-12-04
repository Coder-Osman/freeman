// Execute pinned upstream TypeScript, without reimplementing its mathematics.
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import { stripTypeScriptTypes } from 'node:module';

const root = path.resolve(process.argv[2] ?? 'Logs/Freeman/Source-Audit/3080ef31d851');
const revision = JSON.parse(fs.readFileSync(path.join(root,'remote-commit.json'))).sha;
const source = ['vec.ts','beatmap.ts','render.ts'].map(file =>
    stripTypeScriptTypes(fs.readFileSync(path.join(root,'source',file),'utf8'))).join('\n');
const datasets = [
    ['local-75',path.resolve('Assets/Freeman/Content/Kaiteitan')],
    ['upstream-310',path.join(root,'beatmaps/UmiyuriKaiteitan')]
];
async function generateSourceFixture() {
    const song = await load_song('fixture');
    const b = song.diffs.find(diff => diff.id === 'ovo');
    const convert = p => ({x:p.y*.7,y:-p.z*.7,z:p.x*.7});
    const notes = b.notes.map((note,index) => {
        const center = new Vec3(1,0,0).rotY(-note.sy).rotZ(note.sx).add(new Vec3(note.x,note.y));
        const swing = typeof note.swing === 'number' ? new Vec3(0,0,-1).rotX(note.swing).rotY(-note.sy).rotZ(note.sx) : null;
        const corners = swing ? SWING.map(p => convert(p.rotX(note.swing).rotY(-note.sy).rotZ(note.sx).mul(.65/.7))) : [];
        return {index,position:convert(center),swing:swing ? convert(swing.div(.7)) : null,corners};
    });
    const lastNode = b.trail[b.trail.length-1].t0;
    const trails = [];
    for(let beat=-4;beat<=Math.min(lastNode,300);beat+=.25) {
        const p=stamp(b.trail,beat);
        trails.push({beat,position:convert(new Vec3(p.x,p.y)),heading:p.o});
    }
    const holds=[];
    let holdIndex=0;
    for(let index=0;index<b.notes.length;index++) {
        if(!rawChart.notes[index].hold?.length)continue;
        const h=b.holds[holdIndex++];
        for(let beat=h[0].t;beat<=h[h.length-1].t+.0001;beat+=.125)
            holds.push({index,beat,position:convert(hold_at(h,beat,b.trail))});
    }
    // Intercept only the final drawing primitive. All animation arithmetic, colour,
    // width and transforms still execute the pinned, unmodified render_note function.
    let drawn=[];
    segment=(a,v)=>drawn.push({v,width:ctx.lineWidth,style:ctx.strokeStyle});
    const sample=(note,d)=>{
        drawn=[];
        // Zero time avoids cancellation at the d=-0.2 cutoff for late-chart notes.
        render_note({...note,t:0},-d,1,0,0,0);
        return drawn;
    };
    const animations=[];
    b.notes.forEach((note,index)=>{
        const count=typeof note.swing==='number'?SWING.length:PUNCH.length;
        const atHit=sample(note,0);
        const tail=sample(note,-.2);
        const alpha=draw=>Number(draw.style.match(/\/\s*([^)]*)\)/)[1]);
        const edge=draw=>Math.hypot(draw[0].v.x-draw[1].v.x,draw[0].v.y-draw[1].v.y,draw[0].v.z-draw[1].v.z);
        for(const d of [1,.9,.75,.5,.25,.01,0,-.025,-.05,-.1,-.15,-.19,-.2]) {
            const draw=sample(note,d);
            const delta=draw[0].v.sub(atHit[0].v);
            const entry=d>0;
            animations.push({index,d,alpha:alpha(draw[0]),tailAlpha:alpha(tail[0]),
                white:draw[0].style.includes('#fff'),width:draw[0].width,
                approachAlpha:entry?alpha(draw[count]):0,
                approachWidth:entry?draw[count].width:0,
                approachScale:entry?edge(draw.slice(count))/edge(draw):0,
                offset:{x:delta.x*.7,y:-delta.y*.7,z:delta.z*.7}});
        }
    });
    // Observe the original hold cursor, including its disappearance at the end.
    for(const context of [ctx,mctx])
        for(const method of ['fillRect','beginPath','moveTo','lineTo','stroke']) context[method]=()=>{};
    segment=()=>{};
    let cursorStyles=[];
    circ=()=>cursorStyles.push(ctx.strokeStyle);
    const holdAnimations=[];
    let cursorIndex=0;
    rawChart.notes.forEach((raw,index)=>{
        if(!raw.hold?.length)return;
        const hold=b.holds[cursorIndex++],end=hold[hold.length-1].t;
        for(const remaining of [.4,.2,.1,.05,.001,0,-.05]) {
            const t=end-b.at*remaining;
            if(t<hold[0].t)continue;
            cursorStyles=[];
            render_beatmap({...b,notes:[],holds:[hold]},t);
            holdAnimations.push({index,remainingSeconds:(end-t)*60/song.bpm,
                approachSeconds:b.at*60/song.bpm,
                alpha:cursorStyles.length?Number(cursorStyles[0].match(/\/\s*([^)]*)\)/)[1]):0});
        }
    });
    return {notes,trails,holds,animations,holdAnimations};
}
const fixtures = [];
for (const [id,folder] of datasets) {
    const songJson = fs.readFileSync(path.join(folder,'index.json'),'utf8');
    const chartJson = fs.readFileSync(path.join(folder,'ovo.json'),'utf8');
    const sandbox = vm.createContext({
        document: { getElementById: () => ({ getContext: () => ({}) }) },
        rawChart: JSON.parse(chartJson),
        fetch: async url => ({ json: async () => JSON.parse(fs.readFileSync(path.join(folder,path.basename(url)),'utf8')) })
    });
    vm.runInContext(source,sandbox);
    const fixture = await vm.runInContext('('+generateSourceFixture.toString()+')()',sandbox);
    fixtures.push({id,revision,songJson,chartJson,...fixture});
}
const output='Assets/Freeman/Tests/Fixtures/source-parity.json';
fs.mkdirSync(path.dirname(output),{recursive:true});
fs.writeFileSync(output,JSON.stringify({fixtures}));
console.log(fixtures.map(f=>({id:f.id,notes:f.notes.length,trails:f.trails.length,holds:f.holds.length,animations:f.animations.length,holdAnimations:f.holdAnimations.length,revision})));
