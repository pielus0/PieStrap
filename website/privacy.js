// Without JavaScript both languages are shown, one below the other.
const button = document.querySelector('#lang');
const saved = () => { try { return localStorage.lang; } catch { return null; } };
let turkish = (new URLSearchParams(location.search).get('lang') || saved() || navigator.language).startsWith('tr');
function show() {
  document.documentElement.lang = turkish ? 'tr' : 'en';
  document.title = turkish ? 'Gizlilik politikası | PieStrap' : 'Privacy policy | PieStrap';
  document.querySelector('#en').hidden = turkish; document.querySelector('#tr').hidden = !turkish;
  button.textContent = turkish ? 'English' : 'Türkçe'; button.lang = turkish ? 'en' : 'tr';
}
button.onclick = () => { turkish = !turkish; try { localStorage.lang = turkish ? 'tr' : 'en'; } catch {} show(); };
button.hidden = false; show();
