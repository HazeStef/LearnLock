// Every picture in LearnLock, drawn as vectors (our own artwork), so it is sharp on any screen at any
// scaling and looks the same on every PC. No emoji and no image files.
// Elements with data-art="name" are filled in by paintArt(); topics name one of the big ones in content.json.
'use strict';

const C = { navy: '#000051', indigo: '#4000c0', violet: '#6000e0', lilac: '#b592ff', pale: '#e4d8ff', white: '#ffffff' };

const big = (body) => `<svg viewBox="0 0 320 200" aria-hidden="true" focusable="false">${body}</svg>`;
const spot = (body) => `<svg viewBox="0 0 120 120" aria-hidden="true" focusable="false">${body}</svg>`;
const line = (body) => `<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round">${body}</svg>`;
const star = (x, y, r, fill = C.white) => {
  const q = r * 0.22;
  return `<path fill="${fill}" d="M${x} ${y - r}L${x + q} ${y - q}L${x + r} ${y}L${x + q} ${y + q}L${x} ${y + r}L${x - q} ${y + q}L${x - r} ${y}L${x - q} ${y - q}Z"/>`;
};
const node = (x, y, r = 7) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${C.pale}"/><circle cx="${x}" cy="${y}" r="${r * 0.42}" fill="${C.navy}"/>`;

const ART = {
  // ---------- topics ----------
  ai: big(`
    <g fill="none" stroke="${C.lilac}" stroke-width="3">
      <path d="M104 78H70L52 52H26M104 108H40M104 138H74L56 164H30M216 78h34l18-26h26M216 108h64M216 138h30l18 26h26"/>
    </g>
    ${node(26, 52)}${node(40, 108)}${node(30, 164)}${node(294, 52)}${node(280, 108)}${node(290, 164)}
    <path d="M160 50V30" stroke="${C.white}" stroke-width="6" stroke-linecap="round"/>
    <circle cx="160" cy="24" r="10" fill="${C.lilac}"/>
    <rect x="92" y="88" width="136" height="44" rx="14" fill="${C.lilac}"/>
    <rect x="104" y="48" width="112" height="116" rx="28" fill="${C.white}"/>
    <rect x="118" y="70" width="84" height="46" rx="20" fill="${C.navy}"/>
    <circle cx="142" cy="93" r="10" fill="${C.lilac}"/><circle cx="178" cy="93" r="10" fill="${C.lilac}"/>
    <circle cx="145" cy="90" r="3.5" fill="${C.white}"/><circle cx="181" cy="90" r="3.5" fill="${C.white}"/>
    <path d="M142 134q18 14 36 0" fill="none" stroke="${C.navy}" stroke-width="6" stroke-linecap="round"/>
    <path d="M136 172h48v28h-48z" fill="${C.pale}"/><path d="M104 200q4-20 32-20h48q28 0 32 20z" fill="${C.white}"/>`),

  space: big(`
    <g fill="none" stroke="${C.lilac}" stroke-width="2" opacity=".55">
      <ellipse cx="160" cy="102" rx="146" ry="82"/>
    </g>
    ${star(52, 40, 11)}${star(274, 160, 9)}${star(238, 28, 7, C.pale)}${star(34, 128, 6, C.pale)}
    <g fill="${C.pale}"><circle cx="92" cy="22" r="2.5"/><circle cx="296" cy="60" r="2.5"/><circle cx="78" cy="176" r="2.5"/><circle cx="206" cy="184" r="2.5"/></g>
    <g transform="rotate(-18 160 102)">
      <path d="M62 102a98 26 0 0 1 196 0" fill="none" stroke="${C.lilac}" stroke-width="12"/>
      <clipPath id="planet"><circle cx="160" cy="102" r="58"/></clipPath>
      <circle cx="160" cy="102" r="58" fill="${C.white}"/>
      <g clip-path="url(#planet)">
        <path d="M96 66h128v14H96zM96 116h128v10H96z" fill="${C.pale}"/>
        <path d="M96 88h128v12H96z" fill="${C.lilac}"/>
        <path d="M184 40a70 70 0 0 1 0 124h50V40z" fill="${C.navy}" opacity=".16"/>
      </g>
      <path d="M62 102a98 26 0 0 0 196 0" fill="none" stroke="${C.pale}" stroke-width="12"/>
    </g>
    <circle cx="278" cy="70" r="13" fill="${C.white}"/><circle cx="274" cy="67" r="3" fill="${C.lilac}"/><circle cx="282" cy="74" r="2.2" fill="${C.lilac}"/>`),

  body: big(`
    <path d="M12 112h34l10-26 15 48 8-22h14M227 112h14l9-30 15 52 9-22h34" fill="none" stroke="${C.lilac}" stroke-width="3.5" stroke-linejoin="round" stroke-linecap="round" opacity=".7"/>
    <path d="M160 18v44" stroke="${C.white}" stroke-width="16" stroke-linecap="round"/>
    <path d="M152 28h16M152 40h16M152 52h16" stroke="${C.lilac}" stroke-width="4"/>
    <path d="M160 60q-6 16-24 22M160 60q6 16 24 22" fill="none" stroke="${C.white}" stroke-width="10" stroke-linecap="round"/>
    <path d="M142 62c-28 4-54 50-54 92 0 20 12 28 28 22 18-6 34-12 34-34V78c0-10-2-16-8-16z" fill="${C.white}"/>
    <path d="M178 62c28 4 54 50 54 92 0 20-12 28-28 22-18-6-34-12-34-34V78c0-10 2-16 8-16z" fill="${C.white}"/>
    <g fill="none" stroke="${C.lilac}" stroke-width="4" stroke-linecap="round">
      <path d="M140 84q-22 20-30 62M126 102l-2 24M117 118l-15 10M128 128l8 20M180 84q22 20 30 62M194 102l2 24M203 118l15 10"/>
    </g>
    <path d="M168 172c-16-12-28-22-28-36 0-10 7-17 16-17 5 0 9 2 12 7 3-5 7-7 12-7 9 0 16 7 16 17 0 14-12 24-28 36z" fill="${C.violet}" stroke="${C.navy}" stroke-width="5" stroke-linejoin="round"/>
    <path d="M149 136c0-5 3-8 7-8" fill="none" stroke="${C.pale}" stroke-width="4" stroke-linecap="round"/>`),

  // Used for a topic a parent added without choosing one of the pictures above.
  book: big(`
    ${star(62, 52, 11)}${star(262, 44, 9, C.pale)}${star(282, 132, 7)}
    <path d="M160 62c-22-16-52-18-82-14v108c30-4 60-2 82 14 22-16 52-18 82-14V48c-30-4-60-2-82 14z" fill="${C.white}"/>
    <path d="M160 62v108" stroke="${C.lilac}" stroke-width="5"/>
    <path d="M96 76q26-2 46 6M96 98q26-2 46 6M96 120q26-2 46 6M224 76q-26-2-46 6M224 98q-26-2-46 6M224 120q-26-2-46 6" fill="none" stroke="${C.lilac}" stroke-width="5" stroke-linecap="round"/>`),

  // ---------- moments ----------
  ready: spot(`
    <circle cx="60" cy="60" r="52" fill="${C.pale}"/>
    <rect x="28" y="30" width="64" height="46" rx="8" fill="${C.navy}"/>
    <path d="M52 42l18 11-18 11z" fill="${C.white}"/>
    <circle cx="84" cy="80" r="20" fill="${C.violet}" stroke="${C.white}" stroke-width="5"/>
    <path d="M75 80l7 7 12-13" fill="none" stroke="${C.white}" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>`),
  unlocked: spot(`
    <circle cx="60" cy="60" r="52" fill="${C.pale}"/>
    <path d="M42 56V40a18 18 0 0 1 35-6" fill="none" stroke="${C.violet}" stroke-width="9" stroke-linecap="round"/>
    <rect x="32" y="54" width="56" height="42" rx="10" fill="${C.navy}"/>
    <path d="M48 75l9 9 16-17" fill="none" stroke="${C.white}" stroke-width="6" stroke-linecap="round" stroke-linejoin="round"/>`),
  offline: spot(`
    <circle cx="60" cy="60" r="52" fill="${C.pale}"/>
    <g fill="none" stroke="${C.navy}" stroke-width="7" stroke-linecap="round"><path d="M28 50q32-28 64 0M41 65q19-16 38 0"/></g>
    <circle cx="60" cy="82" r="7" fill="${C.navy}"/>
    <path d="M32 90L88 30" stroke="${C.pale}" stroke-width="16"/><path d="M32 90L88 30" stroke="${C.violet}" stroke-width="7" stroke-linecap="round"/>`),
  broken: spot(`
    <circle cx="60" cy="60" r="52" fill="${C.pale}"/>
    <path d="M60 26l38 64H22z" fill="${C.navy}" stroke="${C.navy}" stroke-width="8" stroke-linejoin="round"/>
    <path d="M60 48v20" stroke="${C.white}" stroke-width="7" stroke-linecap="round"/><circle cx="60" cy="81" r="4.5" fill="${C.white}"/>`),

  // ---------- small line icons ----------
  play: line('<circle cx="12" cy="12" r="9.5"/><path d="M10 8.4l5.6 3.6L10 15.6z" fill="currentColor"/>'),
  quiz: line('<rect x="4" y="3" width="16" height="18" rx="3"/><path d="M8 8.5l1.2 1.2L11.4 7.500M14 8.500h2.500M8 15l1.2 1.200L11.4 14M14 15h2.5"/>'),
  unlock: line('<rect x="4.5" y="11" width="15" height="10" rx="2.5"/><path d="M8 11V7.500a4 4 0 0 1 7.7-1.5"/>'),
  arrow: line('<path d="M5 12h14M13 6l6 6-6 6"/>'),
  back: line('<path d="M19 12H5M11 6l-6 6 6 6"/>'),
  check: line('<path d="M5 12.500l4.5 4.500L19 7.5"/>'),
  cross: line('<path d="M6.5 6.500l11 11M17.5 6.500l-11 11"/>'),
  erase: line('<path d="M9 5h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H9l-6-7zM12 9.500l5 5M17 9.500l-5 5"/>'),
};

function art(name) {
  return Object.prototype.hasOwnProperty.call(ART, name) ? ART[name] : ART.book;
}

function paintArt(root = document) {
  for (const el of root.querySelectorAll('[data-art]')) el.innerHTML = art(el.dataset.art);
}

// The score as a ring: a filled arc for the share of right answers, with a notch at the pass mark.
function scoreRing(correct, total, required) {
  const r = 82;
  const around = 2 * Math.PI * r;
  const angle = (required / total) * 2 * Math.PI - Math.PI / 2;
  const at = (radius) => `${(100 + radius * Math.cos(angle)).toFixed(2)} ${(100 + radius * Math.sin(angle)).toFixed(2)}`;
  return `<svg viewBox="0 0 200 200" role="img" aria-label="${correct} / ${total}">
    <circle cx="100" cy="100" r="${r}" fill="none" stroke="${C.pale}" stroke-width="16"/>
    ${correct > 0 ? `<circle cx="100" cy="100" r="${r}" fill="none" stroke="${C.violet}" stroke-width="16" stroke-linecap="${correct === total ? 'butt' : 'round'}"
      stroke-dasharray="${((correct / total) * around).toFixed(2)} ${around.toFixed(2)}" transform="rotate(-90 100 100)"/>` : ''}
    <path d="M${at(72)}L${at(92)}" stroke="${C.white}" stroke-width="5"/>
    <text x="100" y="${108}" text-anchor="middle" class="ring-score">${correct}</text>
    <text x="100" y="${134}" text-anchor="middle" class="ring-total">/ ${total}</text></svg>`;
}
