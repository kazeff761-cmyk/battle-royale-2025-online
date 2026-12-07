/* FF 25 — Painel Administrativo (app.js)
 * Sem dependências externas. Fala com a API do backend na mesma origem.
 * Token JWT salvo em localStorage. Todas as rotas seguem o contrato da API.
 */
(function () {
  'use strict';

  var TOKEN_KEY = 'ff25_admin_token';
  var USER_KEY = 'ff25_admin_user';

  var token = localStorage.getItem(TOKEN_KEY);
  var currentUser = null;
  try { currentUser = JSON.parse(localStorage.getItem(USER_KEY) || 'null'); } catch (e) { currentUser = null; }

  var maintenanceOn = false;

  function $(id) { return document.getElementById(id); }

  function show(el, visible) { el.hidden = !visible; }

  function showError(el, msg) { el.textContent = msg; el.hidden = false; }
  function hideError(el) { el.hidden = true; el.textContent = ''; }

  function flashOk(msg) {
    var el = $('global-ok');
    el.textContent = msg;
    el.hidden = false;
    setTimeout(function () { el.hidden = true; }, 4000);
  }
  function flashError(msg) {
    var el = $('global-error');
    el.textContent = msg;
    el.hidden = false;
    setTimeout(function () { el.hidden = true; }, 6000);
  }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  function fmtDate(iso) {
    if (!iso) return '—';
    var d = new Date(iso);
    if (isNaN(d.getTime())) return String(iso);
    return d.toLocaleString('pt-BR');
  }

  /* ---------- API ---------- */

  function api(path, options) {
    options = options || {};
    var headers = { 'Content-Type': 'application/json' };
    if (token) headers['Authorization'] = 'Bearer ' + token;
    if (options.headers) {
      for (var k in options.headers) headers[k] = options.headers[k];
    }
    return fetch(path, {
      method: options.method || 'GET',
      headers: headers,
      body: options.body ? JSON.stringify(options.body) : undefined
    }).then(function (res) {
      return res.json().catch(function () { return {}; }).then(function (data) {
        if (!res.ok) {
          var msg = (data && (data.message || data.error)) || ('Erro HTTP ' + res.status);
          var err = new Error(msg);
          err.status = res.status;
          throw err;
        }
        return data;
      });
    });
  }

  /* ---------- Telas ---------- */

  function showLogin() {
    show($('login-screen'), true);
    show($('panel-screen'), false);
  }

  function showPanel() {
    show($('login-screen'), false);
    show($('panel-screen'), true);
    if (currentUser) {
      $('current-user').textContent =
        (currentUser.displayName || currentUser.username) + ' — ' + (currentUser.role || '');
    }
    // Só proprietário/administrador veem o formulário de criar equipe.
    var canManageStaff = currentUser &&
      (currentUser.role === 'proprietario' || currentUser.role === 'administrador');
    $('staff-form-card').style.display = canManageStaff ? '' : 'none';
    loadTab('dashboard');
  }

  /* ---------- Login / Setup ---------- */

  $('login-form').addEventListener('submit', function (ev) {
    ev.preventDefault();
    hideError($('login-error'));
    var username = $('login-username').value.trim();
    var password = $('login-password').value;
    api('/api/auth/login', { method: 'POST', body: { username: username, password: password } })
      .then(function (data) {
        if (!data.user || data.user.role === 'jogador') {
          showError($('login-error'), 'Esta conta é de jogador e não tem acesso ao painel.');
          return;
        }
        token = data.token;
        currentUser = data.user;
        localStorage.setItem(TOKEN_KEY, token);
        localStorage.setItem(USER_KEY, JSON.stringify(currentUser));
        $('login-password').value = '';
        showPanel();
      })
      .catch(function (err) { showError($('login-error'), err.message); });
  });

  $('show-setup-btn').addEventListener('click', function () {
    var f = $('setup-form');
    f.hidden = !f.hidden;
  });

  $('setup-form').addEventListener('submit', function (ev) {
    ev.preventDefault();
    hideError($('setup-error'));
    $('setup-ok').hidden = true;
    api('/api/setup/owner', {
      method: 'POST',
      headers: { 'x-setup-key': $('setup-key').value },
      body: { username: $('setup-username').value.trim(), password: $('setup-password').value }
    })
      .then(function () {
        $('setup-ok').textContent = 'Conta de proprietário criada. Agora faça login com ela.';
        $('setup-ok').hidden = false;
        $('setup-form').reset();
      })
      .catch(function (err) { showError($('setup-error'), err.message); });
  });

  $('logout-btn').addEventListener('click', function () {
    token = null;
    currentUser = null;
    localStorage.removeItem(TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    showLogin();
  });

  /* ---------- Abas ---------- */

  var tabLoaders = {
    dashboard: loadDashboard,
    players: loadPlayers,
    staff: loadStaff,
    announcements: loadAnnouncements,
    matches: loadMatches,
    audit: loadAudit,
    maintenance: loadMaintenance,
    backup: loadBackups
  };

  function loadTab(name) {
    var tabs = document.querySelectorAll('#tabs .tab');
    tabs.forEach(function (t) { t.classList.toggle('active', t.dataset.tab === name); });
    document.querySelectorAll('.tabpanel').forEach(function (p) { p.hidden = true; });
    var panel = $('tab-' + name);
    if (panel) panel.hidden = false;
    if (tabLoaders[name]) tabLoaders[name]();
  }

  $('tabs').addEventListener('click', function (ev) {
    var btn = ev.target.closest('.tab');
    if (btn) loadTab(btn.dataset.tab);
  });

  /* ---------- Dashboard ---------- */

  function loadDashboard() {
    api('/api/status').then(function (data) {
      var season = data.season || {};
      $('season-name').textContent = season.name || '—';
      $('season-id').textContent = season.id ? '(' + season.id + ')' : '';
      $('season-ends').textContent = fmtDate(season.endsAt);
      maintenanceOn = !!data.maintenance;
      $('maintenance-status').textContent = maintenanceOn ? 'LIGADA' : 'desligada';
      $('stat-online').textContent = (data.playersOnline == null ? '—' : data.playersOnline);
    }).catch(function (err) { flashError(err.message); });

    api('/api/admin/users').then(function (data) {
      var users = data.users || [];
      $('stat-players').textContent = users.length;
      var total = 0;
      users.forEach(function (u) { total += Number(u.diamonds) || 0; });
      $('stat-diamonds').textContent = total.toLocaleString('pt-BR');
    }).catch(function (err) { flashError(err.message); });

    api('/api/admin/matches').then(function (data) {
      $('stat-matches').textContent = (data.matches || []).length;
    }).catch(function (err) { flashError(err.message); });
  }

  /* ---------- Jogadores ---------- */

  function badge(v, yesLabel, noLabel) {
    return v
      ? '<span class="badge badge-yes">' + esc(yesLabel || 'Sim') + '</span>'
      : '<span class="badge badge-no">' + esc(noLabel || 'Não') + '</span>';
  }

  function loadPlayers() {
    var search = $('player-search').value.trim();
    var role = $('player-role-filter').value;
    var q = '/api/admin/users?';
    if (search) q += 'search=' + encodeURIComponent(search) + '&';
    if (role) q += 'role=' + encodeURIComponent(role);
    q = q.replace(/&$/, '').replace(/\?$/, '');
    var body = $('players-body');
    body.innerHTML = '<tr><td colspan="9">Carregando…</td></tr>';
    api(q).then(function (data) {
      var users = data.users || [];
      if (!users.length) {
        body.innerHTML = '<tr><td colspan="9">Nenhum jogador encontrado.</td></tr>';
        return;
      }
      var canChangeRole = currentUser &&
        (currentUser.role === 'proprietario' || currentUser.role === 'administrador');
      body.innerHTML = users.map(function (u) {
        var roleOptions = ['jogador', 'moderador', 'suporte', 'administrador', 'proprietario']
          .map(function (r) {
            return '<option value="' + r + '"' + (u.role === r ? ' selected' : '') + '>' + r + '</option>';
          }).join('');
        return '<tr>' +
          '<td>' + esc(u.username) + '</td>' +
          '<td>' + esc(u.displayName || '') + '</td>' +
          '<td>' + (canChangeRole
            ? '<select class="role-select" data-id="' + esc(u.id) + '">' + roleOptions + '</select>'
            : esc(u.role)) + '</td>' +
          '<td>' + esc(u.diamonds == null ? 0 : u.diamonds) + '</td>' +
          '<td>' + esc(u.level == null ? 0 : u.level) + '</td>' +
          '<td>' + esc(u.rankPoints == null ? 0 : u.rankPoints) + '</td>' +
          '<td>' + badge(u.verified, 'Verificado', 'Não') + '</td>' +
          '<td>' + badge(u.banned, 'Banido', 'Não') + '</td>' +
          '<td><div class="row-actions">' +
            '<input type="number" class="diamonds-input" data-id="' + esc(u.id) + '" placeholder="± diamantes" aria-label="Valor de diamantes">' +
            '<button type="button" class="btn btn-small diamonds-btn" data-id="' + esc(u.id) + '">Diamantes</button>' +
            '<button type="button" class="btn btn-small verify-btn" data-id="' + esc(u.id) + '" data-verified="' + (!!u.verified) + '">' + (u.verified ? 'Desverificar' : 'Verificar') + '</button>' +
            (u.banned
              ? '<button type="button" class="btn btn-small unban-btn" data-id="' + esc(u.id) + '">Desbanir</button>'
              : '<button type="button" class="btn btn-small btn-danger ban-btn" data-id="' + esc(u.id) + '">Banir</button>') +
          '</div></td>' +
        '</tr>';
      }).join('');
    }).catch(function (err) {
      body.innerHTML = '<tr><td colspan="9">' + esc(err.message) + '</td></tr>';
    });
  }

  $('player-search-btn').addEventListener('click', loadPlayers);
  $('player-search').addEventListener('keydown', function (ev) {
    if (ev.key === 'Enter') { ev.preventDefault(); loadPlayers(); }
  });
  $('player-role-filter').addEventListener('change', loadPlayers);

  $('players-body').addEventListener('click', function (ev) {
    var btn = ev.target.closest('button');
    if (!btn) return;
    var id = btn.dataset.id;

    if (btn.classList.contains('diamonds-btn')) {
      var input = $('players-body').querySelector('.diamonds-input[data-id="' + id + '"]');
      var amount = Number(input.value);
      if (!input.value.trim() || isNaN(amount) || amount === 0) {
        flashError('Digite um valor diferente de zero (positivo para dar, negativo para tirar).');
        return;
      }
      api('/api/admin/users/' + encodeURIComponent(id) + '/diamonds',
        { method: 'POST', body: { amount: amount } })
        .then(function () { flashOk('Diamantes atualizados.'); loadPlayers(); })
        .catch(function (err) { flashError(err.message); });
    }

    if (btn.classList.contains('verify-btn')) {
      var verified = btn.dataset.verified !== 'true';
      api('/api/admin/users/' + encodeURIComponent(id) + '/verify',
        { method: 'POST', body: { verified: verified } })
        .then(function () { flashOk(verified ? 'Jogador verificado.' : 'Verificação removida.'); loadPlayers(); })
        .catch(function (err) { flashError(err.message); });
    }

    if (btn.classList.contains('ban-btn')) {
      var reason = prompt('Motivo do banimento:');
      if (reason === null) return;
      api('/api/admin/users/' + encodeURIComponent(id) + '/ban',
        { method: 'POST', body: { reason: reason } })
        .then(function () { flashOk('Jogador banido.'); loadPlayers(); })
        .catch(function (err) { flashError(err.message); });
    }

    if (btn.classList.contains('unban-btn')) {
      api('/api/admin/users/' + encodeURIComponent(id) + '/unban', { method: 'POST', body: {} })
        .then(function () { flashOk('Jogador desbanido.'); loadPlayers(); })
        .catch(function (err) { flashError(err.message); });
    }
  });

  $('players-body').addEventListener('change', function (ev) {
    var sel = ev.target.closest('.role-select');
    if (!sel) return;
    var id = sel.dataset.id;
    var role = sel.value;
    api('/api/admin/users/' + encodeURIComponent(id) + '/role',
      { method: 'POST', body: { role: role } })
      .then(function () { flashOk('Cargo atualizado.'); loadPlayers(); })
      .catch(function (err) { flashError(err.message); loadPlayers(); });
  });

  /* ---------- Equipe ---------- */

  function loadStaff() {
    var body = $('staff-body');
    body.innerHTML = '<tr><td colspan="4">Carregando…</td></tr>';
    api('/api/admin/users?role=administrador').then(function (data) {
      var admins = data.users || [];
      return api('/api/admin/users?role=moderador').then(function (data2) {
        return api('/api/admin/users?role=suporte').then(function (data3) {
          return admins.concat(data2.users || [], data3.users || []);
        });
      });
    }).then(function (staff) {
      if (!staff.length) {
        body.innerHTML = '<tr><td colspan="4">Nenhuma conta de equipe encontrada.</td></tr>';
        return;
      }
      body.innerHTML = staff.map(function (u) {
        var isSelf = currentUser && String(currentUser.id) === String(u.id);
        var isOwner = u.role === 'proprietario';
        return '<tr>' +
          '<td>' + esc(u.username) + '</td>' +
          '<td>' + esc(u.displayName || '') + '</td>' +
          '<td>' + esc(u.role) + '</td>' +
          '<td>' + (isSelf || isOwner
            ? '<span class="hint">' + (isOwner ? 'Proprietário' : 'Você') + '</span>'
            : '<button type="button" class="btn btn-small btn-danger remove-staff-btn" data-id="' + esc(u.id) + '" data-username="' + esc(u.username) + '">Remover</button>') +
          '</td></tr>';
      }).join('');
    }).catch(function (err) {
      body.innerHTML = '<tr><td colspan="4">' + esc(err.message) + '</td></tr>';
    });
  }

  $('staff-form').addEventListener('submit', function (ev) {
    ev.preventDefault();
    hideError($('staff-form-error'));
    api('/api/admin/staff', {
      method: 'POST',
      body: {
        username: $('staff-username').value.trim(),
        password: $('staff-password').value,
        displayName: $('staff-display').value.trim() || undefined,
        role: $('staff-role').value
      }
    })
      .then(function () {
        flashOk('Conta de equipe criada.');
        $('staff-form').reset();
        loadStaff();
      })
      .catch(function (err) { showError($('staff-form-error'), err.message); });
  });

  $('staff-body').addEventListener('click', function (ev) {
    var btn = ev.target.closest('.remove-staff-btn');
    if (!btn) return;
    var username = btn.dataset.username;
    if (!confirm('Remover a conta de equipe "' + username + '"? Esta ação não pode ser desfeita.')) return;
    api('/api/admin/staff/' + encodeURIComponent(btn.dataset.id), { method: 'DELETE' })
      .then(function () { flashOk('Conta de equipe removida.'); loadStaff(); })
      .catch(function (err) { flashError(err.message); });
  });

  /* ---------- Avisos ---------- */

  function loadAnnouncements() {
    var list = $('announcements-list');
    list.innerHTML = '<li>Carregando…</li>';
    api('/api/admin/announcements').then(function (data) {
      var items = data.announcements || [];
      if (!items.length) { list.innerHTML = '<li>Nenhum aviso publicado.</li>'; return; }
      list.innerHTML = items.map(function (a) {
        return '<li>' + esc(a.text) + ' <small>— ' + fmtDate(a.createdAt) + '</small></li>';
      }).join('');
    }).catch(function (err) { list.innerHTML = '<li>' + esc(err.message) + '</li>'; });
  }

  $('announcement-form').addEventListener('submit', function (ev) {
    ev.preventDefault();
    var text = $('announcement-text').value.trim();
    if (!text) return;
    api('/api/admin/announcements', { method: 'POST', body: { text: text } })
      .then(function () {
        flashOk('Aviso publicado.');
        $('announcement-form').reset();
        loadAnnouncements();
      })
      .catch(function (err) { flashError(err.message); });
  });

  /* ---------- Partidas ---------- */

  function loadMatches() {
    var body = $('matches-body');
    body.innerHTML = '<tr><td colspan="7">Carregando…</td></tr>';
    api('/api/admin/matches').then(function (data) {
      var matches = data.matches || [];
      if (!matches.length) {
        body.innerHTML = '<tr><td colspan="7">Nenhuma partida registrada.</td></tr>';
        return;
      }
      body.innerHTML = matches.map(function (m) {
        return '<tr>' +
          '<td>' + esc(m.id) + '</td>' +
          '<td>' + esc(m.mode || '') + '</td>' +
          '<td>' + esc(m.status || '') + '</td>' +
          '<td>' + esc(m.winnerUsername || '—') + '</td>' +
          '<td>' + esc(m.players == null ? '—' : m.players) + '</td>' +
          '<td>' + fmtDate(m.startedAt) + '</td>' +
          '<td>' + fmtDate(m.endedAt) + '</td>' +
        '</tr>';
      }).join('');
    }).catch(function (err) {
      body.innerHTML = '<tr><td colspan="7">' + esc(err.message) + '</td></tr>';
    });
  }

  /* ---------- Auditoria ---------- */

  function loadAudit() {
    var body = $('audit-body');
    body.innerHTML = '<tr><td colspan="5">Carregando…</td></tr>';
    api('/api/admin/audit').then(function (data) {
      var items = data.audit || [];
      if (!items.length) {
        body.innerHTML = '<tr><td colspan="5">Nenhum registro de auditoria.</td></tr>';
        return;
      }
      body.innerHTML = items.map(function (a) {
        return '<tr>' +
          '<td>' + fmtDate(a.createdAt) + '</td>' +
          '<td>' + esc(a.actorUsername || '') + '</td>' +
          '<td>' + esc(a.action || '') + '</td>' +
          '<td>' + esc(a.target || '') + '</td>' +
          '<td>' + esc(a.details || '') + '</td>' +
        '</tr>';
      }).join('');
    }).catch(function (err) {
      body.innerHTML = '<tr><td colspan="5">' + esc(err.message) + '</td></tr>';
    });
  }

  /* ---------- Manutenção ---------- */

  function loadMaintenance() {
    api('/api/status').then(function (data) {
      maintenanceOn = !!data.maintenance;
      renderMaintenance();
    }).catch(function (err) { flashError(err.message); });
  }

  function renderMaintenance() {
    $('maintenance-current').textContent = maintenanceOn ? 'LIGADA' : 'desligada';
    var btn = $('maintenance-toggle-btn');
    btn.textContent = maintenanceOn ? 'Desligar manutenção' : 'Ligar manutenção';
    btn.classList.toggle('btn-warning', !maintenanceOn);
    btn.classList.toggle('btn-primary', maintenanceOn);
  }

  $('maintenance-toggle-btn').addEventListener('click', function () {
    var next = !maintenanceOn;
    if (!confirm(next
      ? 'Ligar o modo de manutenção? Os jogadores não conseguirão entrar no jogo.'
      : 'Desligar o modo de manutenção? Os jogadores poderão entrar no jogo novamente.')) return;
    api('/api/admin/maintenance', { method: 'POST', body: { enabled: next } })
      .then(function () {
        maintenanceOn = next;
        renderMaintenance();
        flashOk(next ? 'Manutenção ligada.' : 'Manutenção desligada.');
      })
      .catch(function (err) { flashError(err.message); });
  });

  /* ---------- Backup ---------- */

  function loadBackups() {
    var list = $('backups-list');
    list.innerHTML = '<li>Carregando…</li>';
    api('/api/admin/backups').then(function (data) {
      var items = data.backups || [];
      if (!items.length) { list.innerHTML = '<li>Nenhum backup encontrado.</li>'; return; }
      list.innerHTML = items.map(function (name) {
        return '<li>' + esc(name) + '</li>';
      }).join('');
    }).catch(function (err) { list.innerHTML = '<li>' + esc(err.message) + '</li>'; });
  }

  $('backup-create-btn').addEventListener('click', function () {
    api('/api/admin/backup', { method: 'POST', body: {} })
      .then(function (data) {
        var el = $('backup-created');
        el.textContent = 'Backup criado: ' + (data.file || 'ok');
        el.hidden = false;
        loadBackups();
      })
      .catch(function (err) { flashError(err.message); });
  });

  /* ---------- Init ---------- */

  if (token && currentUser && currentUser.role !== 'jogador') {
    showPanel();
  } else {
    if (token && currentUser && currentUser.role === 'jogador') {
      localStorage.removeItem(TOKEN_KEY);
      localStorage.removeItem(USER_KEY);
      token = null;
      currentUser = null;
    }
    showLogin();
  }
})();
