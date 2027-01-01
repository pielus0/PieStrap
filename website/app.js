const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
const root = document.documentElement, calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
const query = new URLSearchParams(location.search);

/* Designs: values copied from src/PieStrap/Assets/Themes/*.json */
const keys = ['bg','card','panel','input','line','button','buttonHover','text','muted','accent','accentText'];
const dark = '#121318 #1B1D24 #20222A #0E1015 #2C303C #282B34 #363A45 #F3F4F6 #9CA3AF #7565FF #FFFFFF';
const D = {
  classic: {name:'Classic', c:dark, card:10, btn:7,  bw:1, alpha:100, dim:0,  menu:'left',   labels:true,  floating:false},
  soft:    {name:'Soft',    c:dark, card:22, btn:18, bw:0, alpha:100, dim:0,  menu:'left',   labels:true,  floating:false},
  terminal:{name:'Terminal',c:dark, card:0,  btn:0,  bw:1, alpha:100, dim:0,  menu:'left',   labels:true,  floating:false, font:'Consolas,"Cascadia Mono",monospace', display:true},
  dock:    {name:'Dock',    c:dark, card:16, btn:12, bw:1, alpha:100, dim:0,  menu:'bottom', labels:true,  floating:true},
  glass:   {name:'Glass',   c:'#0B1322 #16233A #1B2A45 #0C1628 #3E5575 #22334F #2E4568 #F2F7FC #B4C4D8 #5FC4E0 #06202B', card:20, btn:14, bw:1, alpha:55, dim:25, menu:'left', labels:true, floating:true, scene:'rain'},
  karasu:  {name:'Karasu',  c:'#0B0C10 #16181D #1C1E24 #0E0F13 #34363E #24262D #34363F #F1EEEA #ABA8A8 #D5343C #FFFFFF', card:4, btn:3, bw:0, alpha:80, dim:30, menu:'left', labels:false, floating:false, scene:'karasu', font:'Bahnschrift,"DIN Alternate"', display:true},
  torii:   {name:'Torii',   c:'#17152E #251F42 #2E2650 #1A1734 #4C3F6B #3A3060 #4C3F78 #FFF4EA #CDBBCB #F0694A #2A0D12', card:14, btn:14, bw:0, alpha:78, dim:30, menu:'top', labels:true, floating:true, scene:'torii'},
  sakura:  {name:'Sakura',  c:'#130F2C #211A44 #2A2154 #171234 #4B3D75 #352A66 #473A80 #FFF3F8 #CDBBD8 #F39ABF #3A0F27', card:24, btn:20, bw:0, alpha:78, dim:34, menu:'bottom', labels:false, floating:true, scene:'sakura'},
  newyear: {name:'New Year',c:'#0A1430 #15244A #1B2C57 #0D1936 #34487C #263A6B #34497F #F6F9FF #B5C2E0 #F5BE4B #2B1B02', card:18, btn:14, bw:0, alpha:78, dim:24, menu:'left', labels:true, floating:true, scene:'newyear'},
  puzzle:  {name:'Puzzle',  c:'#FAFAF7 #FFFFFF #F0F0EC #FFFFFF #141414 #FFFFFF #DADAD6 #0C0C0C #3D3D3D #111111 #FFFFFF', card:0, btn:3, bw:3, alpha:94, dim:38, menu:'top', labels:true, floating:true, scene:'puzzle', font:'"Comic Sans MS","Comic Neue",cursive', display:true, light:true},
};
const ACCENTS = '#7565FF #B983FF #FF6FB5 #FF5A5F #FF9F43 #FFD24A #A3E048 #32C48D #2DD4CF #3B9EFF #5B7CFF #E5E7EB'.split(' ');
const set = (k, v) => root.style.setProperty('--' + k, v);
let current = 'classic';

/* The four designs without a moving background show the PieStrap mark, drawn in their own manner. */
const ring = 'M256 65 447 256 256 447 65 256ZM256 156 156 256l100 100 100-100Z';
function mark(id) {
  const open = '<svg viewBox="0 0 512 512">', end = '</svg>';
  if (id === 'classic') return open + `<path d="${ring}" fill="var(--accent)" fill-rule="evenodd" stroke="none"/><path d="m342 342 36-36" stroke="var(--bg)" stroke-width="32"/><path d="m356 367 51-51m-22 0h22v22" stroke="var(--text)" stroke-width="12"/>` + end;
  if (id === 'soft') return open + '<rect x="150" y="150" width="212" height="212" rx="40" transform="rotate(45 256 256)" stroke="var(--accent)" stroke-width="74"/>' + end;
  if (id === 'dock') return open + `<path d="${ring}" transform="translate(51 0) scale(.8)" fill="var(--accent)" fill-rule="evenodd" stroke="none"/><rect x="106" y="392" width="300" height="72" rx="36" fill="var(--panel)" stroke="var(--line)"/><rect x="122" y="408" width="104" height="40" rx="20" fill="var(--accent)" stroke="none"/><circle cx="282" cy="428" r="15" fill="var(--muted)" stroke="none"/><circle cx="346" cy="428" r="15" fill="var(--muted)" stroke="none"/>` + end;
  if (id === 'terminal') {
    let s = '';
    for (let y = -6; y <= 6; y++) for (let x = -6; x <= 6; x++) { const d = Math.abs(x) + Math.abs(y); if (d >= 4 && d <= 6) s += `<rect x="${242 + x * 32}" y="${242 + y * 32}" width="28" height="28" fill="var(--${d === 5 ? 'muted' : 'text'})" stroke="none"/>`; }
    return open + s + '<rect x="224" y="208" width="64" height="96" fill="var(--accent)" stroke="none"/>' + end;
  }
  return '';
}
const video = $('#scene');
let heroSeen = true;
const play = () => { if (!video.hidden && heroSeen && !calm) video.play().catch(() => {}); else video.pause(); };
function apply(id) {
  const d = D[id]; current = id;
  d.c.split(' ').forEach((v, i) => set(keys[i], v));
  set('rCard', d.card + 'px'); set('rBtn', d.btn + 'px'); set('bw', d.bw + 'px'); set('alpha', d.alpha + '%'); set('dim', d.dim + '%');
  set('appFont', d.font || '"Segoe UI"'); set('display', d.display ? d.font : 'Gabarito');
  set('ok', d.light ? '#0B7A4B' : '#4FD39A'); set('mid', d.light ? '#9A5B00' : '#F2B45A');
  set('scene', d.scene ? `url("img/${d.scene}.webp")` : 'none');
  root.style.colorScheme = d.light ? 'light' : 'dark';
  Object.assign(root.dataset, {design:id, menu:d.menu, labels:d.labels, floating:d.floating});
  video.hidden = !d.scene;
  if (d.scene) { video.poster = `img/${d.scene}.webp`; if (!calm) video.src = `img/${d.scene}.mp4`; }
  else { video.removeAttribute('src'); video.removeAttribute('poster'); video.load(); }
  play();
  $('#mark').innerHTML = mark(id);
  $$('.js-logo').forEach(i => i.src = `img/logo-${id}.png`);
  $$('#picker button').forEach(b => { const on = b.dataset.id === id; b.setAttribute('aria-checked', on); b.tabIndex = on ? 0 : -1; });
  $$('#tiles button').forEach(b => b.setAttribute('aria-pressed', b.dataset.id === id));
  $('#cRound').value = d.card; fill($('#cRound')); showColor(d.c.split(' ')[9]);
  $(`[name=menu][value=${d.menu}]`).checked = true;
}
function choose(id, from) {
  try { localStorage.design = id; } catch {}
  const b = from.getBoundingClientRect();
  if (document.startViewTransition && !calm) {
    const img = new Image(), go = () => Transitions.run(id, b.x + b.width / 2, b.y + b.height / 2, {accent: D[id].c.split(' ')[9]}, () => apply(id));
    if (!D[id].scene) return go();
    img.src = `img/${D[id].scene}.webp`; img.decode().then(go, go);
  } else apply(id);
}
for (const [id, d] of Object.entries(D)) {
  const a = document.createElement('button'); a.type = 'button'; a.dataset.id = id; a.setAttribute('role', 'radio'); a.setAttribute('aria-label', d.name); a.title = d.name;
  a.innerHTML = `<img src="img/logo-${id}.png" alt="">`; a.onclick = () => choose(id, a); $('#picker').append(a);
  const t = document.createElement('button'); t.type = 'button'; t.dataset.id = id; t.innerHTML = `<img src="img/logo-${id}.png" alt=""><span>${d.name}</span>`; t.onclick = () => choose(id, t); $('#tiles').append(t);
}
$('#picker').onkeydown = e => {
  const step = {ArrowRight:1, ArrowDown:1, ArrowLeft:-1, ArrowUp:-1}[e.key]; if (!step) return;
  e.preventDefault(); const all = $$('#picker button'), n = all[(all.findIndex(b => b.dataset.id === current) + step + all.length) % all.length];
  n.focus(); choose(n.dataset.id, n);
};
new IntersectionObserver(([e]) => { heroSeen = e.isIntersecting; play(); }).observe($('.hero'));

/* Make your own */
const hsv = {h:0, s:0, v:0};
const toHex = ({h, s, v}) => '#' + [5, 3, 1].map(n => { const k = (n + h / 60) % 6; return Math.round((v - v * s * Math.max(0, Math.min(k, 4 - k, 1))) * 255).toString(16).padStart(2, '0'); }).join('').toUpperCase();
function readHex(hex) {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255), v = Math.max(r, g, b), d = v - Math.min(r, g, b);
  if (d) hsv.h = (60 * (v === r ? (g - b) / d : v === g ? 2 + (b - r) / d : 4 + (r - g) / d) + 360) % 360; // greys keep the last hue
  hsv.s = v ? d / v : 0; hsv.v = v;
}
/** Shows a color in the picker without changing the page. */
function showColor(hex, keep) {
  hex = hex.toUpperCase(); if (!keep) readHex(hex);
  const box = $('#pickerBox');
  box.style.setProperty('--h', hsv.h); box.style.setProperty('--s', hsv.s * 100 + '%'); box.style.setProperty('--v', (1 - hsv.v) * 100 + '%');
  $('#hue').value = Math.round(hsv.h);
  if (document.activeElement !== $('#hex')) $('#hex').value = hex;
  $('#sv').setAttribute('aria-valuenow', Math.round(hsv.s * 100)); $('#sv').setAttribute('aria-valuetext', hex);
  const match = ACCENTS.includes(hex);
  $$('#swatches button').forEach(b => b.setAttribute('aria-pressed', b.dataset.c ? b.dataset.c === hex : !match));
}
function pickColor(hex, keep) {
  const n = [1, 3, 5].map(i => { const c = parseInt(hex.slice(i, i + 2), 16) / 255; return c <= .04045 ? c / 12.92 : ((c + .055) / 1.055) ** 2.4; });
  set('accent', hex); set('accentText', .2126 * n[0] + .7152 * n[1] + .0722 * n[2] > .22 ? '#14101F' : '#FFFFFF');
  showColor(hex, keep);
}
const fill = range => range.style.setProperty('--f', (range.value - range.min) / (range.max - range.min) * 100 + '%');
for (const c of ACCENTS) { const b = document.createElement('button'); b.type = 'button'; b.dataset.c = c; b.style.setProperty('--c', c); b.setAttribute('aria-label', c); b.onclick = () => pickColor(c); $('#swatches').append(b); }
const ownColor = document.createElement('button'); ownColor.type = 'button'; ownColor.className = 'own'; $('#swatches').append(ownColor);
ownColor.onclick = () => { const box = $('#pickerBox'); box.hidden = !box.hidden; ownColor.setAttribute('aria-expanded', !box.hidden); };
ownColor.setAttribute('aria-expanded', false); ownColor.setAttribute('aria-controls', 'pickerBox');
$('#hue').oninput = e => { hsv.h = +e.target.value; if (!hsv.s) hsv.s = hsv.v = .8; pickColor(toHex(hsv), true); };
$('#sv').onpointerdown = e => { e.currentTarget.setPointerCapture(e.pointerId); e.currentTarget.onpointermove(e); };
$('#sv').onpointermove = e => {
  if (!e.currentTarget.hasPointerCapture(e.pointerId)) return;
  const r = e.currentTarget.getBoundingClientRect(), part = x => Math.min(1, Math.max(0, x));
  hsv.s = part((e.clientX - r.left) / r.width); hsv.v = 1 - part((e.clientY - r.top) / r.height); pickColor(toHex(hsv), true);
};
$('#sv').onkeydown = e => {
  const m = {ArrowLeft:['s', -1], ArrowRight:['s', 1], ArrowUp:['v', 1], ArrowDown:['v', -1]}[e.key]; if (!m) return;
  e.preventDefault(); hsv[m[0]] = Math.min(1, Math.max(0, hsv[m[0]] + m[1] * (e.shiftKey ? .1 : .02))); pickColor(toHex(hsv), true);
};
$('#hex').oninput = e => { const v = '#' + e.target.value.replace('#', ''); if (/^#[0-9a-f]{6}$/i.test(v)) pickColor(v.toUpperCase()); };
$('#hex').onblur = () => showColor(toHex(hsv), true);
$('#cRound').oninput = e => { fill(e.target); set('rCard', e.target.value + 'px'); set('rBtn', e.target.value * .8 + 'px'); };
$('#controls').onchange = e => { if (e.target.name === 'menu') { root.dataset.menu = e.target.value; } };
$('#controls').onsubmit = e => e.preventDefault();
$('#reset').onclick = () => apply(current);

/* Languages: English lives in the page, Turkish here */
const TR = {
  skip:'İçeriğe geç', navFeatures:'Özellikler', navSafe:'Güvenli mi?', navFaq:'Sorular',
  h1:'Roblox’u kendi tarzınla aç', lead:'PieStrap, Windows için ücretsiz bir Roblox başlatıcısı. Görünümünü seç, hangi sunucuda kalacağına karar ver, güzel anlarını kaydet.',
  download:'Windows için indir', version:'Sürüm', needs:'Windows 10 veya 11, 64 bit', pick:'Bir tasarım seç',
  mHome:'Ana sayfa', mServers:'Sunucular', mStats:'İstatistikler', mLook:'Görünüm', launch:'Roblox’u başlat', launchSub:'PlayerOne hesabıyla açılır', fav:'Favoriler',
  g1:'Örnek Parkur', g2:'Örnek Yarış', g3:'Örnek Macera', avg:'Ortalama', srvTitle:'Örnek Yarış sunucuları', srvHint:'En yakını üstte. Birini engelle, oraya tekrar düşersen PieStrap seni başka sunucuya geçirir.',
  stTitle:'Hangi profil daha iyi çalışıyor?', stHint:'Örnek Yarış’taki ortalama FPS, sen oynarken ölçülür.', pPerf:'Performans', pBal:'Dengeli', pQual:'Kalite', stWeek:'Bu hafta oynadıkların', h1t:'6 sa 10 dk', h2t:'2 sa 55 dk',
  lookTitle:'Tasarımlar', note:'Uygulamanın örnek verili küçük bir kopyası. Tıklayıp gezebilirsin.',
  clipsH:'Güzel bir an mı yaşandı? Çoktan kaydedildi.', clipsP:'Klipleri aç, kısayoluna bas; son 15, 30 veya 60 saniye oyunun sesiyle birlikte video olsun. İstersen mikrofonunu ya da Discord’daki arkadaşlarını da ekle.', clipsP2:'Kırpmak için iki tutamacı sürükle. Orijinal klip durur, kalite düşmez.', save:'Yeni klip olarak kaydet',
  gamesH:'Her oyunun ayarı kendine', gamesP:'Oyunu bir kez ayarla. PieStrap her açışında doğru profili, hesabı ve nişangâhı kullanır.', thProfile:'Profil', thAccount:'Hesap', thCross:'Nişangâh', thAfk:'Anti-AFK', on:'Açık', off:'Kapalı', none:'Yok',
  ownColor:'Başka renk', shade:'Canlılık ve parlaklık', tone:'Renk tonu', code:'Renk kodu',
  ownH:'On tasarımın hiçbiri olmadı mı? Kendininkini yap.', ownP:'Bu sayfada deneyebilirsin. Uygulamada arka planı, yazı tipini, boşlukları, logoyu ve başlat butonunu da değiştirip sonucu tek dosya olarak paylaşabilirsin.', cColor:'Renk', cRound:'Köşeler', cMenu:'Menü', left:'Solda', topp:'Üstte', bottom:'Altta', reset:'Değişikliklerimi geri al',
  alsoH:'PieStrap’te bunlar da var', a1h:'Hesap değiştirme', a1:'Beş hesaba kadar kaydet, Roblox’u seçtiğinle aç.', a2h:'Başka pencerede sessizlik', a2:'Roblox arka plandayken susar, müziğin çalmaya devam eder.', a3h:'Oyunun üstünde müzik', a3:'Spotify, Apple Music, SoundCloud veya YouTube Music’i oyundan çıkmadan yönet.', a4h:'Bağlantı testi', a4:'Ağından Roblox’a ulaşılıyor mu, ulaşılmıyorsa sorun ne, gör.', a5h:'FastFlag’ler', a5:'Hazır profiller, ne yaptığını bilenler için de düzenleyici.', a6h:'Discord durumu', a6:'Arkadaşların hangi oyunda olduğunu görsün.',
  safeH:'Güvenli mi?', s1:'PieStrap’in bütün kodu GitHub’da. Ne yaptığını isteyen herkes okuyabilir.', s2:'Roblox’un kendi sayfasından giriş yaparsın. PieStrap şifreni okumaz, kayıtlı oturumlar bilgisayarında kalır.', s3:'Kullanıcı sayımı isteğe bağlı. Kabul edersen günde bir kez, kullanıcı bilgisi içermeyen bir “açıldı” sinyali gider.', sLink:'Kodu GitHub’da oku', sPriv:'Gizlilik politikası',
  wH:'Windows uyarı gösterebilir', w1:'İmza sertifikası ücretli olduğu için kurulum dosyası henüz imzalı değil. Windows, sık görmediği imzasız uygulamalarda uyarır.', w2:'PieStrap’i yalnızca GitHub sayfasından indir. Her sürümde, dosyanı karşılaştırabileceğin bir SHA-256 kodu var.',
  vtH:'VirusTotal’da tarandı', vtLink:'Güncel sonucu gör',
  faqH:'Sorular', q1:'Ücretsiz mi?', r1:'Evet. Ücretli sürümü de reklamı da yok.', q2:'Kullanırsam ban yer miyim?', r2:'PieStrap Roblox’a kod eklemez, hile korumasına dokunmaz. Ama Roblox’un yaptığı ya da onayladığı bir uygulama değil, o yüzden kimse sıfır risk sözü veremez. Modlar oyun dosyalarını değiştirir ve Roblox kuralları buna izin vermez, bazı oyunlar da Anti-AFK’yı yasaklar. İkisi de sen açana kadar kapalıdır.',
  q3:'FPS’imi artırır mı?', r3:'Bilgisayarına ve oyuna göre değişir. PieStrap her profili sen oynarken ölçer, tahmin etmek yerine sonucu görürsün.', q4:'Telefonda veya Mac’te çalışır mı?', r4:'Hayır. 64 bit bir bilgisayar ve Windows 10 (derleme 19041) veya üstü gerekir.', q5:'Nasıl kaldırırım?', r5:'Windows’un uygulama listesinden kaldır. Ayarlarını da silmek isteyip istemediğini sorar. GoodbyeDPI’ı PieStrap’ten kurduysan önce Bağlantı sayfasından onu kaldır.',
  foot:'PieStrap’in Roblox Corporation ile bağlantısı yoktur. GPL-3.0 ile açık kaynaktır.', fNew:'Yenilikler', fPriv:'Gizlilik', fSign:'Kod imzalama politikası', fBug:'Sorun bildir',
};
const EN = {}; $$('[data-t]').forEach(e => EN[e.dataset.t] = e.textContent);
let tr = (query.get('lang') || (() => { try { return localStorage.lang; } catch {} })() || navigator.language).startsWith('tr');
const L = (a, b) => tr ? a : b;

const servers = [
  ['Almanya','Germany','linear-gradient(#111 33%,#d00 33% 66%,#fc0 66%)',14,45],['Hollanda','Netherlands','linear-gradient(#ae1c28 33%,#fff 33% 66%,#21468b 66%)',18,58],
  ['Polonya','Poland','linear-gradient(#fff 50%,#dc143c 50%)',9,67],['Fransa','France','linear-gradient(90deg,#002395 33%,#fff 33% 66%,#ed2939 66%)',16,74],['Japonya','Japan','radial-gradient(circle,#bc002d 7px,#fff 7.5px)',11,268],
].map(([t, e, flag, n, ms]) => ({t, e, flag, n, ms, no:false}));
function drawServers() {
  $('#servers').replaceChildren(...servers.map((s, i) => {
    const li = document.createElement('li'); li.className = s.no ? 'no' : '';
    li.innerHTML = `<span class="flag" style="background:${s.flag}"></span><div><b>${L(s.t, s.e)}</b><small>${s.no ? L('Engellendi', 'Blocked') : L(`${s.n} / 20 oyuncu`, `${s.n} / 20 players`)}</small></div><span class="ms" style="color:var(--${s.ms < 100 ? 'ok' : 'mid'})">~${s.ms} ms</span><button type="button" aria-label="${L(s.t, s.e)}: ${s.no ? L('Engeli kaldır', 'Unblock') : L('Engelle', 'Block')}">${s.no ? L('Geri al', 'Undo') : L('Engelle', 'Block')}</button>`;
    $('button', li).onclick = () => { s.no = !s.no; drawServers(); $$('#servers button')[i].focus(); };
    return li;
  }));
}
/* VirusTotal: the "virustotal" workflow on GitHub scans every release and saves the result on the status branch.
   It is shown only while GitHub's latest setup is exactly the scanned file. */
let scan = null;
function drawScan() {
  $('#scan').hidden = !scan;
  if (!scan) return;
  const day = new Date(scan.scannedAt).toLocaleDateString(tr ? 'tr' : 'en', {day:'numeric', month:'long', year:'numeric'});
  const bad = scan.flagged, names = new Intl.ListFormat(tr ? 'tr' : 'en').format(bad.map(f => f.engine));
  // Names such as "ml.score" mean a machine-learning estimate instead of a match with known malware.
  const guess = bad.length > 0 && bad.every(f => /\bml\b|machine.?learning/i.test(f.result || ''));
  let text = L(`${day} tarihinde ${scan.version} sürümünü ${scan.engines} antivirüs taradı, `, `On ${day}, ${scan.engines} antivirus engines checked version ${scan.version}. `);
  if (!bad.length) text += L('hiçbiri bir şey bulmadı.', 'None of them found anything.');
  else text += L(`${scan.engines - bad.length} tanesi bir şey bulmadı. İşaretleyen: ${names}.`, `${scan.engines - bad.length} found nothing. Flagged by: ${names}.`)
    + (guess ? L(' Bu, bilinen bir virüsle eşleşme değil, yapay zekâ tahmini.', ' That is a machine-learning guess, not a match with a known virus.') : '');
  $('#scanText').textContent = text;
  $('#scanLink').href = 'https://www.virustotal.com/gui/file/' + scan.sha256;
}
let users = 0;
function drawCount() { $('#count').hidden = !users; $('#count').textContent = L(`Dün ${users.toLocaleString('tr')} kişi PieStrap kullandı.`, `${users.toLocaleString('en')} people used PieStrap yesterday.`); }
function speak() {
  root.lang = tr ? 'tr' : 'en'; $('#lang').textContent = tr ? 'English' : 'Türkçe'; $('#lang').lang = tr ? 'en' : 'tr';
  $$('[data-t]').forEach(e => e.textContent = (tr && TR[e.dataset.t]) || EN[e.dataset.t]);
  $('#gA').setAttribute('aria-label', L('Başlangıç', 'Start')); $('#gB').setAttribute('aria-label', L('Bitiş', 'End'));
  for (const [el, k, en] of [[ownColor, 'ownColor', 'Another color'], [$('#sv'), 'shade', 'Strength and brightness'], [$('#hue'), 'tone', 'Hue'], [$('#hex'), 'code', 'Color code']]) el.setAttribute('aria-label', L(TR[k], en));
  drawServers(); drawCount(); drawScan(); trim();
}
$('#lang').onclick = () => { tr = !tr; try { localStorage.lang = tr ? 'tr' : 'en'; } catch {} speak(); };

/* App window */
$('#menu').onclick = e => {
  const b = e.target.closest('button'); if (!b) return;
  $$('#menu button').forEach(x => x.setAttribute('aria-pressed', x === b));
  $$('.page').forEach(p => p.hidden = p.dataset.page !== b.dataset.page); $('.pages').scrollTop = 0;
};
$('#launch').onclick = () => { const b = $('#launch b'); b.textContent = L('Roblox açılıyor…', 'Opening Roblox…'); setTimeout(() => b.textContent = L(TR.launch, EN.launch), 1800); };

/* Sample clip: every frame is a function of time, so the strip and the player always agree */
const LEN = 30, frame = $('#frame'), strip = $('#strip');
function drawGame(g, w, h, t) {
  const u = h / 270; g.save(); g.scale(u, u); const W = w / u, x = t * 62;
  const sky = g.createLinearGradient(0, 0, 0, 270); const day = t / LEN;
  sky.addColorStop(0, `hsl(${215 + day * 45} 62% ${58 - day * 30}%)`); sky.addColorStop(1, `hsl(${200 - day * 180 + (day > .5 ? 360 : 0)} 80% ${80 - day * 14}%)`);
  g.fillStyle = sky; g.fillRect(0, 0, W, 270);
  g.fillStyle = '#fff6d8'; g.beginPath(); g.arc(W * .76, 50 + day * 120, 22, 0, 7); g.fill();
  for (const [sp, col, base] of [[.18, `hsl(230 32% ${60 - day * 26}%)`, 178], [.42, `hsl(242 34% ${46 - day * 22}%)`, 208]]) {
    g.fillStyle = col; const first = Math.floor(x * sp / 70);
    for (let i = first; i < first + W / 70 + 2; i++) { const hh = 26 + (i * 37 % 5) * 15; g.fillRect(i * 70 - x * sp, base - hh, 58, 270); }
  }
  const step = 104, hue = i => (i * 47) % 360, top = i => 206 - (i * 29 % 4) * 13;
  const first = Math.floor(x / step) - 1;
  for (let i = first; i < first + W / step + 3; i++) { const px = i * step - x; g.fillStyle = `hsl(${hue(i)} 70% 56%)`; g.fillRect(px, top(i), 66, 12); g.fillStyle = `hsl(${hue(i)} 60% 36%)`; g.fillRect(px, top(i) + 12, 66, 9); }
  const me = 150, p = (x + me) / step, i = Math.floor(p), f = (p - i) * step, stand = f < 58;
  const k = stand ? 0 : (f - 58) / (step - 58), y = stand ? top(i) : top(i) + (top(i + 1) - top(i)) * k - Math.sin(k * Math.PI) * 44;
  g.translate(me, y - 15); g.rotate(stand ? 0 : k * Math.PI / 2 * 2); g.fillStyle = '#fff'; g.fillRect(-14, -14, 28, 28); g.fillStyle = '#20193f'; g.fillRect(1, -7, 4, 7); g.fillRect(8, -7, 4, 7);
  g.restore();
}
{ const c = $('#thumbs'), g = c.getContext('2d'), n = 10, w = c.width / n; for (let i = 0; i < n; i++) { g.save(); g.beginPath(); g.rect(i * w, 0, w, c.height); g.clip(); g.translate(i * w, 0); drawGame(g, w * 1.5, c.height, (i + .5) / n * LEN); g.restore(); } }
let a = 9, b = 21, now = 9, hold = false, seen = false;
const sec = v => v.toLocaleString(tr ? 'tr' : 'en', {minimumFractionDigits:1, maximumFractionDigits:1});
const show = () => { drawGame(frame.getContext('2d'), 960, 540, now); strip.style.setProperty('--t', now / LEN * 100 + '%'); };
function trim(saved) {
  strip.style.setProperty('--a', a / LEN * 100 + '%'); strip.style.setProperty('--b', b / LEN * 100 + '%');
  $('#gA').setAttribute('aria-valuenow', a.toFixed(1)); $('#gB').setAttribute('aria-valuenow', b.toFixed(1));
  $('#len').textContent = saved ? L(`${sec(b - a)} saniyelik klip kaydedildi`, `${sec(b - a)} second clip saved`) : L(`${sec(b - a)} saniye seçili`, `${sec(b - a)} seconds selected`);
  show();
}
function move(which, v) { if (which === 'a') { a = Math.min(Math.max(0, v), b - 1); now = a; } else { b = Math.max(Math.min(LEN, v), a + 1); now = b; } trim(); }
for (const [el, which] of [[$('#gA'), 'a'], [$('#gB'), 'b']]) {
  el.onpointerdown = e => { el.setPointerCapture(e.pointerId); hold = true; e.stopPropagation(); };
  el.onpointermove = e => { if (!el.hasPointerCapture(e.pointerId)) return; const r = strip.getBoundingClientRect(); move(which, (e.clientX - r.left) / r.width * LEN); };
  el.onlostpointercapture = () => { hold = false; now = a; };
  el.onkeydown = e => { const s = {ArrowLeft:-.5, ArrowRight:.5}[e.key]; if (s) { e.preventDefault(); move(which, (which === 'a' ? a : b) + s); } };
}
strip.onpointerdown = e => { const r = strip.getBoundingClientRect(); now = Math.min(b, Math.max(a, (e.clientX - r.left) / r.width * LEN)); show(); };
$('#save').onclick = () => trim(true);
let last = 0;
function tick(ts) { if (!seen) return; const dt = Math.min(.1, (ts - last) / 1000); last = ts; if (!hold) { now += dt; if (now >= b || now < a) now = a; show(); } requestAnimationFrame(tick); }
new IntersectionObserver(([e]) => { const was = seen; seen = e.isIntersecting && !calm; if (seen && !was) { last = performance.now(); requestAnimationFrame(tick); } }).observe(frame);

/* Start */
let first = query.get('design') || (() => { try { return localStorage.design; } catch {} })();
apply(D[first] ? first : 'classic'); speak();
fetch('https://api.github.com/repos/pielus0/PieStrap/releases/latest').then(r => r.json()).then(r => {
  fetch('https://raw.githubusercontent.com/pielus0/PieStrap/status/virustotal.json').then(x => x.ok ? x.json() : null).then(v => {
    if (v && r.assets?.some(a => a.name === 'PieStrap-Setup.exe' && a.digest === 'sha256:' + v.sha256)) { scan = v; drawScan(); }
  }).catch(() => {});
  if (r.tag_name) $$('.js-version').forEach(e => e.textContent = r.tag_name.replace(/^v/, '')); }).catch(() => {});
fetch('https://piestrap-usage.usage-count.workers.dev/stats').then(r => r.json()).then(s => { if (s.yesterday >= 50) { users = s.yesterday; drawCount(); } }).catch(() => {});
