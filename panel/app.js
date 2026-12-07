'use strict';
/**
 * Painel Administrativo — FF 25 (integrado ao backend unificado)
 *
 * Fala com o MESMO backend do jogo (mesma base SQLite em backend/data/game.db):
 *  - Auth: POST /api/auth/login -> { token, player } (Bearer <redacted> em todas as chamadas)
 *  - Setup do proprietário: POST /api/setup/owner com header x-setup-key (uma única vez)
 *  - Admin: /api/admin/* (permissões validadas no servidor por cargo)
 * Não existe cadastro público: só o proprietário/administrador cria contas de equipe.
 * O painel é servido pelo próprio backend em /panel/ — sem segundo banco.
 */
const $ = (id) => document.getElementById(id);
const msg = $('msg');
const TOKEN_KEY = 'br2025_admin_token';
function showMsg(text, ok) { msg.textContent = text; msg.className = ok ? 'ok' : 'err'; }
function token() { return localStorage.getItem(TOKEN_KEY); }
async function api(path, opts) {
  const { headers: extraHeaders, ...rest } = opts || {};
  const headers = { 'Content-Type': 'application/json', ...(extraHeaders || {}) };
  const t = token();
  if (t) headers.Authorization = 'Bearer ' + t;
  const r = await fetch(path, { headers, ...rest });
  const data = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(data.message || data.error || 'Erro ' + r.status);
  return data;
}
let me = null;
let selectedPlayer = null;

async function init() {
  if (token()) {
    try {
      const d = await api('/api/player/profile');
      me = d.player;
      if (me.role === 'jogador') throw new Error('Esta conta é de jogador e não tem acesso ao painel.');
      showPanel();
      return;
    } catch (e) { localStorage.removeItem(TOKEN_KEY); }
  }
  $('loginBox').classList.remove('hidden');
}

function showPanel() {
  $('setupBox').classList.add('hidden');
  $('loginBox').classList.add('hidden');
  $('panel').classList.remove('hidden');
  $('who').textContent = 'Logado: ' + me.username + ' (' + me.role + ')' + (me.verified ? ' ✔' : '');
  loadPlayers(); loadCatalog(); loadMatches(); loadNotices(); loadStaff(); loadAudit(); loadMaint();
}

$('showSetupBtn').onclick = () => { $('loginBox').classList.add('hidden'); $('setupBox').classList.remove('hidden'); };
$('backToLoginBtn').onclick = () => { $('setupBox').classList.add('hidden'); $('loginBox').classList.remove('hidden'); };

$('setupBtn').onclick = async () => {
  try {
    await api('/api/setup/owner', {
      method: 'POST',
      headers: { 'x-setup-key': $('setupKey').value },
      body: JSON.stringify({ username: $('setupUser').value, password: $('setupPass').value }),
    });
    showMsg('Proprietário criado. Faça login.', true);
    $('setupBox').classList.add('hidden'); $('loginBox').classList.remove('hidden');
  } catch (e) { showMsg('Setup: ' + e.message + ' (a chave é a OWNER_SETUP_KEY do servidor; se não foi configurada, o setup fica desativado.)'); }
};
$('loginBtn').onclick = async () => {
  try {
    const d = await api('/api/auth/login', { method: 'POST', body: JSON.stringify({ username: $('loginUser').value, password: $('loginPass').value }) });
    if (d.player.role === 'jogador') throw new Error('Esta conta é de jogador e não tem acesso ao painel.');
    localStorage.setItem(TOKEN_KEY, d.token);
    me = d.player; showMsg('Bem-vindo, ' + me.username + '!', true); showPanel();
  } catch (e) { showMsg(e.message); }
};
$('logoutBtn').onclick = () => { localStorage.removeItem(TOKEN_KEY); location.reload(); };

document.querySelectorAll('.tabs button').forEach((b) => {
  b.onclick = () => {
    document.querySelectorAll('.tabs button').forEach((x) => x.classList.remove('active'));
    b.classList.add('active');
    document.querySelectorAll('.tab').forEach((t) => t.classList.add('hidden'));
    $('tab-' + b.dataset.tab).classList.remove('hidden');
  };
});

function esc(s) { return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }

async function loadPlayers() {
  try {
    const d = await api('/api/admin/players?q=' + encodeURIComponent($('searchQ').value || ''));
    $('playersList').innerHTML = d.players.map((p) => `
      <div class="player-row">
        <b>${esc(p.displayName)}</b> @${esc(p.username)} ${p.verified ? '✔' : ''} ${p.banned ? '⛔ BANIDO' : ''}
        <span>${esc(p.rankTier)} · Nv ${p.level} · ${p.diamonds} 💎 · ${p.kills} abates · ${p.wins} vitórias · ${p.matches} partidas · ${esc(p.role)}</span>
        <button onclick="selectPlayer(${p.id})">Gerenciar</button>
      </div>`).join('') || '<p>Nenhum jogador encontrado.</p>';
  } catch (e) { $('playersList').innerHTML = '<p>' + esc(e.message) + '</p>'; }
}
$('searchBtn').onclick = loadPlayers;
$('addPlayerBtn').onclick = () => showMsg('Jogadores são criados pelo cadastro do jogo (POST /api/auth/register). O painel não cadastra jogadores — só os gerencia.');

async function selectPlayer(id) {
  const d = await api('/api/admin/players?q=');
  const p = d.players.find((x) => x.id === id);
  if (!p) return;
  selectedPlayer = p;
  $('playerDetail').innerHTML = `
    <h3>${esc(p.displayName)} @${esc(p.username)} ${p.verified ? '✔ Verificado' : ''}</h3>
    <p>ID ${p.id} · ${esc(p.role)} · ${esc(p.rankTier)} (${p.rankPoints} pts) · Nível ${p.level} (${p.xp} XP) · ${p.diamonds} 💎</p>
    <p>Abates ${p.kills} · Vitórias ${p.wins} · Partidas ${p.matches} · ${p.banned ? '⛔ BANIDO: ' + esc(p.banReason) : 'Ativo'}</p>
    <div class="row">
      <input id="dAmount" type="number" placeholder="+/- diamantes (ex.: 500 ou -100)">
      <input id="dReason" placeholder="Motivo">
      <button id="dBtn">Aplicar diamantes</button>
    </div>
    <div class="row">
      <input id="rPoints" type="number" placeholder="Pontos de patente (ex.: 950)">
      <button id="rBtn">Definir patente</button>
    </div>
    <div class="row">
      <button id="vBtn">${p.verified ? 'Remover verificado' : 'Conceder verificado'}</button>
      <input id="banReason" placeholder="Motivo do ban">
      <button id="bBtn">${p.banned ? 'Desbanir' : 'Banir'}</button>
    </div>
    <div class="row">
      <input id="grantItemId" placeholder="ID do item (ex.: skin-lobo)">
      <button id="gBtn">Entregar item</button>
    </div>`;
  $('dBtn').onclick = async () => {
    try {
      const r = await api('/api/admin/players/' + p.id + '/diamonds', { method: 'POST', body: JSON.stringify({ delta: parseInt($('dAmount').value, 10), reason: $('dReason').value }) });
      showMsg('Diamantes atualizados: ' + r.player.diamonds, true); loadPlayers(); selectPlayer(p.id);
    } catch (e) { showMsg(e.message); }
  };
  $('rBtn').onclick = async () => {
    try {
      await api('/api/admin/players/' + p.id + '/rank', { method: 'POST', body: JSON.stringify({ rankPoints: parseInt($('rPoints').value, 10) }) });
      showMsg('Patente atualizada.', true); loadPlayers(); selectPlayer(p.id);
    } catch (e) { showMsg(e.message); }
  };
  $('vBtn').onclick = async () => {
    try {
      await api('/api/admin/players/' + p.id + '/verified', { method: 'POST', body: JSON.stringify({ verified: !p.verified }) });
      showMsg(p.verified ? 'Verificado removido.' : 'Verificado concedido.', true); loadPlayers(); selectPlayer(p.id);
    } catch (e) { showMsg(e.message); }
  };
  $('bBtn').onclick = async () => {
    try {
      const url = '/api/admin/players/' + p.id + (p.banned ? '/unban' : '/ban');
      await api(url, { method: 'POST', body: JSON.stringify({ reason: $('banReason').value }) });
      showMsg(p.banned ? 'Jogador desbanido.' : 'Jogador banido.', true); loadPlayers(); selectPlayer(p.id);
    } catch (e) { showMsg(e.message); }
  };
  $('gBtn').onclick = async () => {
    try {
      await api('/api/admin/players/' + p.id + '/grant-item', { method: 'POST', body: JSON.stringify({ itemId: $('grantItemId').value }) });
      showMsg('Item entregue.', true);
    } catch (e) { showMsg(e.message); }
  };
}
window.selectPlayer = selectPlayer;

async function loadCatalog() {
  try {
    const d = await api('/api/shop');
    $('catalogList').innerHTML = d.items.map((i) => `<div class="player-row"><b>${esc(i.name)}</b><span>${i.id} · ${esc(i.type)} · ${esc(i.rarity)} · ${i.price} 💎</span></div>`).join('');
  } catch (e) { $('catalogList').innerHTML = '<p>' + esc(e.message) + '</p>'; }
}
$('addItemBtn').onclick = async () => {
  try {
    await api('/api/admin/items', { method: 'POST', body: JSON.stringify({ id: $('itemId').value.trim(), name: $('itemName').value, type: $('itemType').value, price: parseInt($('itemPrice').value, 10) || 0, rarity: $('itemRarity').value }) });
    showMsg('Item criado/atualizado no catálogo.', true); loadCatalog();
  } catch (e) { showMsg(e.message); }
};

async function loadMatches() {
  try {
    const d = await api('/api/admin/matches');
    $('matchesList').innerHTML = d.matches.map((m) => `<div class="player-row"><b>Partida #${m.id}</b><span>${esc(m.mode)} · ${esc(m.status)} · ${m.players} jogadores · temporada ${esc(m.season)} · ${esc(m.createdAt || '')}</span></div>`).join('') || '<p>Nenhuma partida registrada.</p>';
  } catch (e) { $('matchesList').innerHTML = '<p>' + esc(e.message) + '</p>'; }
}

async function loadNotices() {
  try {
    const d = await api('/api/admin/announcements');
    $('noticesList').innerHTML = d.announcements.map((a) => `<div class="player-row"><b>${esc(a.createdAt || '')}</b><span>${esc(a.message)}</span></div>`).join('') || '<p>Nenhum aviso.</p>';
  } catch (e) { $('noticesList').innerHTML = '<p>' + esc(e.message) + '</p>'; }
}
$('sendNoticeBtn').onclick = async () => {
  try {
    const message = [$('noticeTitle').value, $('noticeBody').value].filter(Boolean).join(': ');
    await api('/api/admin/announcements', { method: 'POST', body: JSON.stringify({ message }) });
    showMsg('Aviso enviado (também chega por WebSocket aos jogadores online).', true); loadNotices();
  } catch (e) { showMsg(e.message); }
};

async function loadStaff() {
  try {
    const d = await api('/api/admin/staff');
    $('staffList').innerHTML = d.staff.map((s) => `<div class="player-row"><b>${esc(s.username)}</b><span>${esc(s.role)} · ID ${s.id}</span><button data-remove-staff="${s.id}" data-username="${esc(s.username)}">Remover</button></div>`).join('');
    $('staffList').querySelectorAll('[data-remove-staff]').forEach((btn) => { btn.onclick = async () => { if (!confirm('Remover a conta de equipe ' + btn.dataset.username + '?')) return; try { await api('/api/admin/staff/' + btn.dataset.removeStaff, { method: 'DELETE' }); showMsg('Conta de equipe removida.', true); loadStaff(); } catch (e) { showMsg(e.message); } }; });
  } catch (e) { $('staffList').innerHTML = '<p>' + esc(e.message) + '</p>'; }
}
$('addStaffBtn').onclick = async () => {
  try {
    await api('/api/admin/staff', { method: 'POST', body: JSON.stringify({ username: $('staffUser').value, password: $('staffPass').value, role: $('staffRole').value }) });
    showMsg('Conta de equipe criada.', true); loadStaff();
  } catch (e) { showMsg(e.message); }
};

async function loadAudit() {
  try {
    const d = await api('/api/admin/audit?limit=100');
    $('auditList').innerHTML = d.audit.map((a) => `<div class="player-row"><b>${esc(a.action)}</b><span>ator #${a.actorId} (${esc(a.actorRole)}) → alvo ${esc(a.targetId)} · ${esc(a.createdAt || '')}</span><span>${esc(a.details)}</span></div>`).join('') || '<p>Sem registros.</p>';
  } catch (e) { $('auditList').innerHTML = '<p>' + esc(e.message) + '</p>'; }
}

async function loadMaint() {
  try {
    const d = await api('/api/status');
    $('maintOn').checked = !!d.maintenance;
    $('maintMsg').value = d.message || '';
    $('maintState').textContent = d.maintenance ? 'Manutenção ATIVA: ' + (d.message || '') : 'Servidor normal.';
  } catch (e) { $('maintState').textContent = e.message; }
}
$('saveMaintBtn').onclick = async () => {
  try {
    await api('/api/admin/maintenance', { method: 'POST', body: JSON.stringify({ enabled: $('maintOn').checked, message: $('maintMsg').value }) });
    showMsg('Manutenção atualizada.', true); loadMaint();
  } catch (e) { showMsg(e.message); }
};

init();
