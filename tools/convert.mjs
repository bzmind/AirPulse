// Run from project root, after extracting the first USD layer as .build/Pods.usdc.
// Reads Three.js r183's USDCParser (MIT), a conversion-time dependency only.
import { USDCParser } from '../.build/USDCParser.js';
import fs from 'node:fs';
import {gzipSync} from 'node:zlib';
const d=new USDCParser().parseData(fs.readFileSync('.build/Pods.usdc')).specsByPath;
const keys=Object.keys(d);
const val=k=>d[k]?.fields.default;
const out=[];
function transform(s,p){
  for(let m=s;m;m=m.slice(0,m.lastIndexOf('/'))){
    const ang=val(m+'.xformOp:rotateXYZ'),t=val(m+'.xformOp:translate');
    if(ang){
      const o=val(m+'.xformOp:translate:pivot')||[0,0,0];
      p=p.map((v,i)=>v-o[i]);
      for(let j=0;j<3;j++){
        const a=ang[j]*Math.PI/180,u=(j+1)%3,v=(j+2)%3;
        [p[u],p[v]]=[p[u]*Math.cos(a)-p[v]*Math.sin(a),p[u]*Math.sin(a)+p[v]*Math.cos(a)];
      }
      p=p.map((v,i)=>v+o[i]);
    }
    if(t)p=p.map((v,i)=>v+t[i]);
  }
  return p;
}
const meshes=keys.filter(k=>k.endsWith('.points')).map(k=>k.slice(0,-7));
out.push(3,meshes.length);
for(const s of meshes){
  const pos=val(s+'.points'),counts=val(s+'.faceVertexCounts'),indices=val(s+'.faceVertexIndices');
  const mat=d[s+'.material:binding'].fields.targetPaths[0];
  const color=val(keys.find(k=>k.startsWith(mat+'/')&&k.endsWith('.inputs:diffuseColor')));
  const part=s.includes('BLvfIm')?1:s.includes('bqtvQ')?2:s.includes('kpaqGvvhsGowTJD')?3:0;
  const normal=val(s+'.primvars:normals'), ni=val(s+'.primvars:normals:indices');
  const origin=transform(s,[0,0,0]);
  // Split hard edges at corners where the authored USD normals differ.
  const points=[],directions=[],corners=new Map();
  function corner(j){
    const vi=indices[j],vn=ni?.[j]??vi,key=vi+':'+vn;
    if(corners.has(key))return corners.get(key);
    const index=points.length/3;
    points.push(...transform(s,Array.from(pos.slice(vi*3,vi*3+3))));
    if(normal){
      const direction=transform(s,Array.from(normal.slice(vn*3,vn*3+3)));
      directions.push(...direction.map((x,i)=>x-origin[i]));
    }
    corners.set(key,index);
    return index;
  }
  let tri=[],ptr=0;
  for(const n of counts){
    for(let i=1;i<n-1;i++)tri.push(corner(ptr),corner(ptr+i),corner(ptr+i+1));
    ptr+=n;
  }
  if(directions.length&&directions.length!==points.length)throw Error('Normal mismatch');
  out.push(part,...color.map(x=>Math.round(255*Math.pow(x,.58))),points.length/3,tri.length,directions.length/3);
  out.push(...points,...directions);
  out.push(...tri);
}
if(!out.every(Number.isFinite))throw Error('Non-finite geometry');
fs.writeFileSync('src/Assets/Pods.mesh',gzipSync(new Float32Array(out)));
console.log(meshes.length,'meshes');
