// Çekilen three.js sahnelerini uygulamanın kendi motoruyla (vfxcli) kurgular:
//   demo.webp     vuruşa kilitli 8 sn'lik tanıtım (ayrıca tanitim.vfxproj + tanitim.mp4)
//   efektler.webp 12 efektin aynı sahnelerdeki canlı örneği
// Kullanım: node tools/demo/sahneler/kurgu.mjs <sahne klasörü> <çıktı klasörü>     (önce cek.mjs ve dotnet build)
import fs from 'node:fs'; import path from 'node:path'; import { execFile } from 'node:child_process'; import { promisify } from 'node:util'; import { fileURLToPath } from 'node:url';
const kos = promisify(execFile), burada = path.dirname(fileURLToPath(import.meta.url)), [giris, cikti] = process.argv.slice(2).map(p => path.resolve(p));
if (!giris || !cikti) { console.error('Kullanım: node kurgu.mjs <sahne klasörü> <çıktı klasörü>'); process.exit(2); }
const vfx = path.join(burada, '../../vfxcli/bin/Debug/net48/vfxcli.exe'), is = path.join(cikti, 'is'); fs.mkdirSync(is, { recursive: true });
const cli = async (...a) => { try { return (await kos(vfx, a, { maxBuffer: 1 << 26 })).stdout; } catch (e) { throw new Error(a.slice(0, 2).join(' ') + ': ' + (e.stdout || e.message)); } };
const ff = (...a) => kos('ffmpeg', ['-v', 'error', '-y', ...a]);
const uygula = async (proje, komutlar) => { const f = proje + '.json'; fs.writeFileSync(f, JSON.stringify(komutlar.map(([command, args]) => ({ command, args })))); return JSON.parse(await cli('apply', proje, f)).createdIds; };
const fx = (effect, startMs, ek = {}) => ['addEffect', { effect, startMs, seed: 3, ...ek }];
const iceAl = async ad => JSON.parse(await cli('import', path.join(giris, ad + '.mp4'))).workingCopyPath;
const webp = (g, c, vf, q) => ff('-i', g, '-an', '-vf', vf, '-c:v', 'libwebp_anim', '-quality', String(q), '-compression_level', '4', '-loop', '0', c);

async function tanitim() {
  const p = path.join(cikti, 'tanitim.vfxproj'), muzik = path.join(cikti, 'Phonk 120 BPM.wav');
  const [kup, tunel, kristal] = await Promise.all([...['kup', 'tunel', 'kristal'].map(iceAl), cli('music', 'render', 'phonk', '--out', muzik, '--seed', '2', '--bpm', '120', '--durationMs', '16000')]);
  await cli('new', p, path.join(giris, 'vadi.mp4'), '--force');
  const v = { kind: 'video', durationMs: 3000, width: 1280, height: 720, hasAudio: false };
  const [m2, m3, m4, mm] = await uygula(p, [['addMedia', { path: kup, sourcePath: path.join(giris, 'kup.mp4'), ...v }], ['addMedia', { path: tunel, sourcePath: path.join(giris, 'tunel.mp4'), ...v }], ['addMedia', { path: kristal, sourcePath: path.join(giris, 'kristal.mp4'), ...v }], ['addMedia', { path: muzik, kind: 'audio', durationMs: 16000 }]]);
  const [ses] = await uygula(p, [['addTrack', { kind: 'audio' }]]);
  // 120 BPM: her klip 4 vuruş. inMs yarım saniyenin katı, sahnenin kendi vuruşu müzikle çakışık kalır
  const [k2, k3, k4] = (await uygula(p, [['trimClip', { id: 'cl_1', outMs: 2000 }],
    ['addClip', { track: 'trk_v2', media: m2, startMs: 2000, inMs: 500, outMs: 2500 }], ['addClip', { track: 'trk_v2', media: m3, startMs: 4000, inMs: 500, outMs: 2500 }], ['addClip', { track: 'trk_v2', media: m4, startMs: 6000, inMs: 0, outMs: 2000 }],
    ['addClip', { track: ses, media: mm, startMs: 0, inMs: 4000, outMs: 12000 }]])).filter(x => x.startsWith('cl_'));
  const ids = await uygula(p, [['addTransition', { fromClip: 'cl_1', toClip: k2, transition: 'whip_smooth', durationMs: 400 }], ['addTransition', { fromClip: k2, toClip: k3, transition: 'zoom_smooth', durationMs: 400 }], ['addTransition', { fromClip: k3, toClip: k4, transition: 'glitch', durationMs: 300 }],
    fx('glow', 0, { durationMs: 8000, params: { threshold: .72, radius: 34, intensity: .55, keepAreas: .6 }, envelope: { attackMs: 0, decayMs: 0 } }),
    fx('zoomhit', 500, { params: { amount: .12, cy: .4 } }), fx('rgbhit', 500), fx('rgbhit', 1000), fx('hitshake', 1500, { params: { amplitude: 26 } }), fx('rgbhit', 1500),
    fx('zoomhit', 2500, { params: { amount: .1 } }), fx('shockring', 3000, { params: { cy: .36, width: 30, rMax: .9 } }), fx('hitshake', 3000, { params: { amplitude: 30 } }), fx('rgbhit', 3500),
    fx('rgbhit', 4500), fx('radialburst', 5000, { params: { inner: .55, thickness: .3, count: 40 } }), fx('hitshake', 5000, { params: { amplitude: 24 } }), fx('glitchslice', 5500),
    fx('flash', 6470, { params: { strength: .6, color: '#FFC4E6' } }), fx('hitshake', 6500, { params: { amplitude: 45 } }), fx('rgbhit', 6500), 
    // Başlık okunsun diye arkası hafif kararır (yazı katmanı efektlerin üstünde, o kararmaz)
    fx('colorgrade', 6620, { durationMs: 1380, params: { brightness: -.24, contrast: .95, saturation: 1.1 }, envelope: { attackMs: 250, decayMs: 0 } }),
    ['addText', { text: 'VİDEO EFEKT EDİTÖRÜ', startMs: 6550, durationMs: 1450, transform: { x: .5, y: .5 } }]]);
  const yazi = ids.find(x => x.startsWith('tx_'));
  await uygula(p, [['applyTextStyle', { id: yazi, style: 'Başlık' }], ['setTextStyle', { id: yazi, style: { sizePx: 205, stroke: { color: '#0A0418', widthPx: 14 }, shadow: { color: '#0A0418', opacity: 1, blurPx: 44, dxPx: 0, dyPx: 0 }, out: null } }], ['applyAnimation', { id: yazi, preset: 'zoomIn', kind: 'in', durationMs: 350, ease: 'outExpo' }]]);
  const mp4 = path.join(cikti, 'tanitim.mp4'); await cli('render', p, '--out', mp4, '--gpu', '--crf', '12');
  await webp(mp4, path.join(cikti, 'demo.webp'), 'fps=20,scale=880:-2:flags=lanczos', 62);
}

const galeri = [['vadi', 'look', 'Görünüm: Gece mavisi', { stil: 'Gece mavisi' }], ['kup', 'hexmosaic', 'Altıgen Mozaik'], ['tunel', 'kaleido', 'Kaleydoskop'], ['kristal', 'halftone', 'Yarım Ton'],
  ['vadi', 'vhs', 'VHS'], ['kup', 'thermal', 'Termal Kamera'], ['tunel', 'blockglitch', 'Blok Glitch'], ['kristal', 'sc_suluboya', 'Sulu Boya'],
  ['vadi', 'riso', 'Risograf'], ['kup', 'crt', 'CRT Ekran'], ['tunel', 'duotone', 'İki Ton'], ['kristal', 'edges', 'Kenar Çizimi']];
async function efektler() {
  const dosyalar = await Promise.all(galeri.map(async ([sahne, efekt, ad, ek = {}], i) => { const p = path.join(is, `g${i}.vfxproj`), o = path.join(is, `g${i}.mp4`);
    await cli('new', p, path.join(giris, sahne + '.mp4'), '--force', '--cache-dir', path.join(is, 'onbellek' + i));
    // Efekt baştan sona tam güçte: yükseliş ve sönüm yok
    const ids = await uygula(p, [['trimClip', { id: 'cl_1', outMs: 2000 }], fx(efekt, 0, { durationMs: 2000, envelope: { attackMs: 0, decayMs: 0 } }), ['addText', { text: ad, startMs: 0, durationMs: 2000, transform: { x: .5, y: .88 } }]]);
    const k = [['applyTextStyle', { id: ids.find(x => x.startsWith('tx_')), style: 'Kutulu' }], ['setTransform', { id: ids.find(x => x.startsWith('tx_')), x: .5, y: .88, scale: 1.7 }]]; if (ek.stil) k.push(['applyStyle', { id: ids.find(x => x.startsWith('fx_')), style: ek.stil }]);
    await uygula(p, k); await cli('render', p, '--out', o, '--gpu', '--crf', '12', '--no-audio'); return o; }));
  const n = dosyalar.length, yer = dosyalar.map((_, i) => `${(i % 4) * 326}_${Math.floor(i / 4) * 186}`).join('|');
  const mp4 = path.join(is, 'efektler.mp4'); await ff(...dosyalar.flatMap(f => ['-i', f]), '-filter_complex', dosyalar.map((_, i) => `[${i}]scale=320:180:flags=lanczos,setsar=1[a${i}]`).join(';') + ';' + dosyalar.map((_, i) => `[a${i}]`).join('') + `xstack=inputs=${n}:layout=${yer}:fill=0x0d1117`, '-t', '2', '-c:v', 'libx264', '-crf', '10', '-pix_fmt', 'yuv444p', mp4);
  await webp(mp4, path.join(cikti, 'efektler.webp'), 'fps=15', 60);
}
const son = await Promise.allSettled([tanitim(), efektler()]); let hata = 0;
for (const s of son) if (s.status === 'rejected') { hata = 1; console.error(String(s.reason.message || s.reason).slice(0, 1500)); }
for (const f of ['demo.webp', 'efektler.webp']) { const y = path.join(cikti, f); if (fs.existsSync(y)) console.log(f, (fs.statSync(y).size / 1e6).toFixed(1) + ' MB'); }
process.exit(hata);
