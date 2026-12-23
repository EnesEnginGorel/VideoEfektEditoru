// Three.js tanıtım sahnelerini kare kare çekip mp4 yapar (tarayıcı görünmez, sahneler aynı anda çizilir).
// Kullanım: node tools/demo/sahneler/cek.mjs <three klasörü> <çıktı klasörü> [sahne ...]
//   <three klasörü>: three.module.js ve three.core.js'in durduğu yer (npm paketinde three/build). ffmpeg PATH'te olmalı.
import http from 'node:http'; import fs from 'node:fs'; import path from 'node:path'; import os from 'node:os';
import { spawn, spawnSync } from 'node:child_process'; import { fileURLToPath } from 'node:url';
const burada = path.dirname(fileURLToPath(import.meta.url)), [three, cikti, ...secim] = process.argv.slice(2);
if (!three || !cikti) { console.error('Kullanım: node cek.mjs <three klasörü> <çıktı klasörü> [sahne ...]'); process.exit(2); }
const adlar = secim.length ? secim : ['vadi', 'kup', 'tunel', 'kristal'], kalan = new Set(adlar), surecler = {}; let hata = 0;
const chrome = [process.env.CHROME, 'C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(p => p && fs.existsSync(p));
if (!chrome) { console.error('Chrome ya da Edge bulunamadı (CHROME değişkeniyle yolunu verin).'); process.exit(1); }
const klasor = ad => path.join(cikti, 'kare_' + ad);
for (const ad of adlar) fs.mkdirSync(klasor(ad), { recursive: true });
const son = ad => { kalan.delete(ad); surecler[ad]?.kill(); if (!kalan.size) { sunucu.close(); clearTimeout(bekci); setTimeout(() => process.exit(hata), 300); } };
const sunucu = http.createServer((q, s) => { const u = new URL(q.url, 'http://x'), ad = u.searchParams.get('s');
  if (q.method === 'POST') { if (!adlar.includes(ad)) return s.writeHead(400).end(); const p = []; q.on('data', d => p.push(d)).on('end', () => { s.end(); const v = Buffer.concat(p);
    if (u.pathname === '/kare') fs.writeFileSync(path.join(klasor(ad), String(+u.searchParams.get('i')).padStart(4, '0') + '.jpg'), v);
    else if (u.pathname === '/hata') { hata = 1; console.error(ad + ': ' + v); son(ad); }
    else { const f = spawnSync('ffmpeg', ['-v', 'error', '-y', '-framerate', '30', '-i', path.join(klasor(ad), '%04d.jpg'), '-c:v', 'libx264', '-crf', '12', '-pix_fmt', 'yuv420p', path.join(cikti, ad + '.mp4')], { encoding: 'utf8' }); if (f.status) { hata = 1; console.error(f.stderr); } else console.log(ad + '.mp4 yazıldı'); son(ad); } }); return; }
  const dosya = u.pathname === '/' ? path.join(burada, 'sahneler.html') : /^\/three\/three\.[a-z]+\.js$/.test(u.pathname) ? path.join(three, path.basename(u.pathname)) : null;
  if (!dosya || !fs.existsSync(dosya)) return s.writeHead(404).end(); s.writeHead(200, { 'content-type': dosya.endsWith('.js') ? 'text/javascript' : 'text/html; charset=utf-8' }); fs.createReadStream(dosya).pipe(s); });
const bekci = setTimeout(() => { console.error('Zaman aşımı: ' + [...kalan]); for (const a of kalan) surecler[a]?.kill(); process.exit(1); }, 90000);
sunucu.listen(0, '127.0.0.1', () => { for (const ad of adlar) surecler[ad] = spawn(chrome, ['--headless=new', '--no-first-run', '--window-size=1280,720', '--user-data-dir=' + fs.mkdtempSync(path.join(os.tmpdir(), 'sahne_')), `http://127.0.0.1:${sunucu.address().port}/?s=${ad}`], { stdio: 'ignore' }); });
