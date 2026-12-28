(() => {
  'use strict';

  const SEMVER_RE = /^\d+\.\d+\.\d+$/;
  const tokenMeta = document.querySelector('meta[name="panel-session-token"]');
  const SESSION_TOKEN = tokenMeta ? tokenMeta.getAttribute('content') || '' : '';

  const state = {
    currentVersion: '',
    licenses: [],
    bindings: {},
    workerConfigured: false,
    licenseFilter: 'all',
    licensesLoaded: false,
    pendingConfirmAction: null,
    expectedConfirmText: '',
    lastGitPlan: null,
    busy: false,
  };

  function el(id) {
    return document.getElementById(id);
  }

  function clearChildren(node) {
    while (node.firstChild) {
      node.removeChild(node.firstChild);
    }
  }

  function makePill(text, variant) {
    const span = document.createElement('span');
    span.className = variant ? `pill pill-${variant}` : 'pill';
    span.textContent = text;
    return span;
  }

  function bumpSemVer(ver, part) {
    if (!SEMVER_RE.test(ver)) return '';
    const [maj, min, pat] = ver.split('.').map((n) => Number.parseInt(n, 10));
    if (part === 'minor') return `${maj}.${min + 1}.0`;
    return `${maj}.${min}.${pat + 1}`;
  }

  function formatDatePtBr(iso) {
    if (!iso) return '-';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return iso;
    return d.toLocaleDateString('pt-BR', { timeZone: 'UTC' });
  }

  async function copyText(text, btnEl, defaultLabel) {
    let ok = false;
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(text);
        ok = true;
      }
    } catch {}
    if (!ok) {
      const ta = document.createElement('textarea');
      ta.value = text;
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.appendChild(ta);
      ta.select();
      try { ok = document.execCommand('copy'); } catch {}
      document.body.removeChild(ta);
    }
    if (btnEl) {
      btnEl.textContent = ok ? 'Copiado!' : 'Falhou';
      setTimeout(() => { btnEl.textContent = defaultLabel; }, 1600);
    }
  }

  async function apiRequest(url, options = {}) {
    const headers = {
      'X-Session-Token': SESSION_TOKEN,
      ...(options.headers || {}),
    };
    if (options.body !== undefined) {
      headers['Content-Type'] = 'application/json';
    }
    const resp = await fetch(url, {
      ...options,
      headers,
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
      cache: 'no-store',
    });
    let data = null;
    try {
      data = await resp.json();
    } catch {
      data = { ok: false, error: `Resposta inválida (HTTP ${resp.status}).` };
    }
    return { httpStatus: resp.status, data };
  }

  async function streamNdjson(url, body, { onLog, onMeta, onDone }) {
    const resp = await fetch(url, {
      method: 'POST',
      headers: {
        'X-Session-Token': SESSION_TOKEN,
        'Content-Type': 'application/json',
      },
      body: JSON.stringify(body || {}),
      cache: 'no-store',
    });

    const ct = resp.headers.get('content-type') || '';
    if (!resp.ok || !ct.includes('ndjson')) {
      let errData = null;
      try { errData = await resp.json(); } catch {}
      const msg = errData && errData.error ? errData.error : `Erro HTTP ${resp.status}`;
      if (onLog) onLog('stderr', msg);
      if (onDone) onDone({ ok: false, exitCode: -1, error: msg });
      return;
    }

    const reader = resp.body.getReader();
    const decoder = new TextDecoder('utf-8');
    let buffer = '';
    while (true) {
      const { value, done } = await reader.read();
      if (done) break;
      buffer += decoder.decode(value, { stream: true });
      const lines = buffer.split('\n');
      buffer = lines.pop() ?? '';
      for (const raw of lines) {
        const line = raw.trim();
        if (!line) continue;
        let evt;
        try { evt = JSON.parse(line); } catch { continue; }
        if (evt.type === 'log' && onLog) onLog(evt.stream, evt.line);
        else if (evt.type === 'meta' && onMeta) onMeta(evt);
        else if (evt.type === 'done' && onDone) onDone(evt);
      }
    }
    if (buffer.trim()) {
      try {
        const evt = JSON.parse(buffer.trim());
        if (evt.type === 'done' && onDone) onDone(evt);
      } catch {}
    }
  }

  function appendLog(preEl, line, stream) {
    const prefix = stream === 'stderr' ? '[ERR] ' : '';
    preEl.textContent += `${preEl.textContent ? '\n' : ''}${prefix}${line}`;
    preEl.scrollTop = preEl.scrollHeight;
  }

  function switchTab(tabName) {
    document.querySelectorAll('.tab').forEach((btn) => {
      const active = btn.dataset.tab === tabName;
      btn.classList.toggle('is-active', active);
      btn.setAttribute('aria-selected', String(active));
    });
    document.querySelectorAll('.panel').forEach((panel) => {
      panel.classList.toggle('is-active', panel.id === `tab-${tabName}`);
    });
    if (tabName === 'licenses' && !state.licensesLoaded) {
      loadLicenses();
    } else if (tabName === 'release') {
      loadStatus();
    } else if (tabName === 'usage') {
      loadTelemetryConfig().then(() => loadUsageReport());
    }
  }

  function openConfirmModal({ title, description, rows, commands, confirmLabel, danger, requireExactText, requireLabel, onConfirm }) {
    el('confirm-title').textContent = title;
    el('confirm-desc').textContent = description || '';

    const summary = el('confirm-summary');
    clearChildren(summary);
    for (const [k, v] of rows || []) {
      const dt = document.createElement('dt');
      dt.textContent = k;
      const dd = document.createElement('dd');
      dd.textContent = v;
      summary.appendChild(dt);
      summary.appendChild(dd);
    }

    const cmdsWrap = el('confirm-commands-wrap');
    if (Array.isArray(commands) && commands.length > 0) {
      cmdsWrap.classList.remove('is-hidden');
      el('confirm-commands').textContent = commands.join('\n');
    } else {
      cmdsWrap.classList.add('is-hidden');
      el('confirm-commands').textContent = '';
    }

    const typeWrap = el('confirm-type-wrap');
    const typeInput = el('confirm-type-input');
    const okBtn = el('confirm-ok');
    state.expectedConfirmText = requireExactText || '';
    typeInput.value = '';
    if (state.expectedConfirmText) {
      typeWrap.classList.remove('is-hidden');
      el('confirm-type-label').textContent = requireLabel || `Digite exatamente "${state.expectedConfirmText}" para confirmar:`;
      okBtn.disabled = true;
    } else {
      typeWrap.classList.add('is-hidden');
      okBtn.disabled = false;
    }

    okBtn.textContent = confirmLabel || 'Confirmar';
    okBtn.className = danger ? 'btn btn-danger' : 'btn btn-primary';
    state.pendingConfirmAction = onConfirm;
    el('confirm-modal').classList.remove('is-hidden');
  }

  function closeConfirmModal() {
    el('confirm-modal').classList.add('is-hidden');
    state.pendingConfirmAction = null;
    state.expectedConfirmText = '';
    el('confirm-ok').disabled = false;
  }

  function renderDistHashes(dist) {
    const container = el('rel-dist-hashes');
    clearChildren(container);
    const items = [
      { label: 'OtimizadorSoulForge.exe', sha: dist?.exe?.sha256 || '(ausente)', extra: dist?.exe?.exists ? `${dist.exe.sizeBytes} bytes` : '' },
      { label: 'dist/optimizer.user.js', sha: dist?.script?.sha256 || '(ausente)', extra: dist?.script?.exists ? `${dist.script.sizeBytes} bytes` : '' },
      { label: dist?.zip?.name || 'pacote .zip', sha: dist?.zip?.sha256 || '(ausente)', extra: dist?.zip?.exists ? `${dist.zip.sizeKb} KB (${dist.zip.sizeBytes} bytes)` : '' },
    ];
    for (const item of items) {
      const row = document.createElement('div');
      row.className = 'hash-row';
      const lbl = document.createElement('span');
      lbl.className = 'hash-label';
      lbl.textContent = item.extra ? `${item.label} · ${item.extra}` : item.label;
      const val = document.createElement('span');
      val.textContent = item.sha;
      row.appendChild(lbl);
      row.appendChild(val);
      container.appendChild(row);
    }
  }

  async function loadStatus() {
    const { httpStatus, data } = await apiRequest('/api/status');
    if (httpStatus !== 200 || !data.ok) {
      el('pill-key').textContent = 'Erro ao ler status';
      el('pill-key').className = 'pill pill-err';
      return;
    }

    state.currentVersion = data.version || '';
    el('pill-bind').textContent = `${data.host}:${data.port}`;
    el('pill-version').textContent = `v${data.version || '?'}`;
    el('pill-version').className = data.versionDrift ? 'pill pill-warn' : 'pill pill-gold';

    if (data.issuer && data.issuer.privateKeyConfigured) {
      el('pill-key').textContent = 'Chave privada: OK (local)';
      el('pill-key').className = 'pill pill-ok';
    } else {
      el('pill-key').textContent = 'Chave privada: AUSENTE';
      el('pill-key').className = 'pill pill-err';
    }

    const pending = data.issuer ? Number(data.issuer.pendingPublishCount || 0) : 0;
    el('btn-publish-dist').textContent = pending > 0 ? `Publicar dist-public (${pending})` : 'Publicar dist-public';

    // Tab 2 metrics
    el('rel-version').textContent = data.version || '-';
    el('rel-version-sub').textContent = data.versionDrift
      ? `Divergência: opt=${data.optimizerVersion || '?'} gen=${data.generatedVersion || '?'}`
      : 'VERSION / optimizer / GeneratedVersion OK';
    el('rel-branch').textContent = data.branch || '-';
    el('rel-last-tag').textContent = data.lastTag ? `Última tag: ${data.lastTag}` : 'Sem tag v*';

    const shaOk = Boolean(data.dist && data.dist.sha256Match);
    el('rel-sha-match').textContent = shaOk ? 'MATCH' : 'DIVERGENTE';
    el('rel-sha-match').className = `kpi-value ${shaOk ? 'kpi-ok' : 'kpi-err'}`;
    el('rel-zip-size').textContent = data.dist && data.dist.zip && data.dist.zip.exists
      ? `zip: ${data.dist.zip.sizeKb} KB (${data.dist.zip.sizeBytes} B)`
      : 'zip: ausente';

    const lines = Array.isArray(data.gitStatusLines) ? data.gitStatusLines : [];
    el('rel-git-count').textContent = String(lines.length);
    el('rel-git-status').textContent = lines.length > 0 ? lines.join('\n') : '(working tree limpo)';
    renderDistHashes(data.dist);

    if (!el('rel-target-version').value.trim() && SEMVER_RE.test(state.currentVersion)) {
      el('rel-target-version').value = bumpSemVer(state.currentVersion, 'patch');
    }
  }

  async function loadLicenses() {
    const tbody = el('licenses-tbody');
    clearChildren(tbody);
    const trLoad = document.createElement('tr');
    const tdLoad = document.createElement('td');
    tdLoad.colSpan = 9;
    tdLoad.className = 'empty-cell';
    tdLoad.textContent = 'Carregando licenças...';
    trLoad.appendChild(tdLoad);
    tbody.appendChild(trLoad);

    const [{ httpStatus, data }, bindResp] = await Promise.all([
      apiRequest('/api/licenses'),
      apiRequest('/api/licenses/bindings').catch(() => ({ httpStatus: 0, data: null })),
    ]);
    if (bindResp && bindResp.httpStatus === 200 && bindResp.data && bindResp.data.ok) {
      state.workerConfigured = Boolean(bindResp.data.configured);
      state.bindings = bindResp.data.bindings && typeof bindResp.data.bindings === 'object' ? bindResp.data.bindings : {};
    } else {
      state.workerConfigured = false;
      state.bindings = {};
    }
    if (httpStatus !== 200 || !data.ok) {
      clearChildren(tbody);
      const trErr = document.createElement('tr');
      const tdErr = document.createElement('td');
      tdErr.colSpan = 9;
      tdErr.className = 'empty-cell';
      tdErr.textContent = data.error || 'Falha ao carregar licenças.';
      trErr.appendChild(tdErr);
      tbody.appendChild(trErr);
      return;
    }

    state.licensesLoaded = true;
    state.licenses = Array.isArray(data.licenses) ? data.licenses : [];
    el('kpi-active').textContent = String(data.totalActive ?? 0);
    el('kpi-expiring').textContent = String(data.totalExpiring ?? 0);
    el('kpi-expired').textContent = String(data.totalExpired ?? 0);
    el('kpi-revoked').textContent = String(data.totalRevoked ?? 0);

    const pending = Number(data.pendingPublishCount || 0);
    el('btn-publish-dist').textContent = pending > 0 ? `Publicar dist-public (${pending})` : 'Publicar dist-public';
    el('licenses-footnote').textContent = `Atualizado em ${data.generatedAt || '-'} · Pendentes para publicação: ${pending}.`;
    renderLicensesTable();
  }

  function renderLicensesTable() {
    const tbody = el('licenses-tbody');
    clearChildren(tbody);
    const query = el('licenses-search').value.trim().toLowerCase();

    const rows = state.licenses.filter((r) => {
      if (state.licenseFilter === 'active' && r.status !== 'active') return false;
      if (state.licenseFilter === 'expiring' && !(r.status === 'active' && r.daysLeft !== null && r.daysLeft <= 7)) return false;
      if (state.licenseFilter === 'expired' && r.status !== 'expired') return false;
      if (state.licenseFilter === 'revoked' && r.status !== 'revoked') return false;
      if (query) {
        const hay = `${r.customerRef} ${r.note || ''} ${r.plan} ${r.machineId || ''} ${r.licenseKey || ''} ${r.licenseId} ${r.hashPrefix} ${r.reason}`.toLowerCase();
        return hay.includes(query);
      }
      return true;
    });

    if (rows.length === 0) {
      const tr = document.createElement('tr');
      const td = document.createElement('td');
      td.colSpan = 9;
      td.className = 'empty-cell';
      td.textContent = 'Nenhuma licença encontrada.';
      tr.appendChild(td);
      tbody.appendChild(tr);
      return;
    }

    for (const r of rows) {
      const tr = document.createElement('tr');

      const tdStatus = document.createElement('td');
      if (r.status === 'revoked') tdStatus.appendChild(makePill('Revogada', 'err'));
      else if (r.status === 'expired') tdStatus.appendChild(makePill('Expirada', 'warn'));
      else if (r.daysLeft !== null && r.daysLeft <= 7) tdStatus.appendChild(makePill('Vencendo ≤7d', 'warn'));
      else tdStatus.appendChild(makePill('Ativa', 'ok'));
      tr.appendChild(tdStatus);

      const tdUser = document.createElement('td');
      const userStrong = document.createElement('strong');
      userStrong.textContent = r.customerRef || '-';
      tdUser.appendChild(userStrong);
      if (r.note) {
        const noteSpan = document.createElement('span');
        noteSpan.className = 'cell-note';
        noteSpan.textContent = r.note;
        tdUser.appendChild(noteSpan);
      }
      tr.appendChild(tdUser);

      const tdPlan = document.createElement('td');
      tdPlan.textContent = r.plan || '-';
      tr.appendChild(tdPlan);

      const tdHwid = document.createElement('td');
      const binding = state.bindings && r.licenseKeyHash ? state.bindings[r.licenseKeyHash] : null;
      if (binding) {
        tdHwid.appendChild(makePill('Ativada (PC+Conta)', 'ok'));
        const dtSpan = document.createElement('span');
        dtSpan.className = 'cell-note mono';
        const profTxt = binding.profile ? `perfil: ${binding.profile} · ` : '';
        dtSpan.textContent = binding.boundAt ? `${profTxt}desde ${formatDatePtBr(binding.boundAt)}` : `${profTxt}travada`;
        tdHwid.appendChild(dtSpan);
      } else if (r.hwidBound) {
        tdHwid.appendChild(makePill('Travada (v2)', 'ok'));
      } else if (state.workerConfigured) {
        tdHwid.appendChild(makePill('Aguardando 1º uso', 'gold'));
      } else {
        tdHwid.appendChild(makePill('Worker pendente', ''));
      }
      tr.appendChild(tdHwid);

      const tdKey = document.createElement('td');
      if (r.licenseKey) {
        const keyRow = document.createElement('div');
        keyRow.className = 'key-cell';
        const keySpan = document.createElement('span');
        keySpan.className = 'mono key-inline';
        keySpan.textContent = r.licenseKey;
        const copyBtn = document.createElement('button');
        copyBtn.type = 'button';
        copyBtn.className = 'btn btn-secondary btn-sm';
        copyBtn.textContent = 'Copiar';
        copyBtn.addEventListener('click', () => copyText(r.licenseKey, copyBtn, 'Copiar'));
        keyRow.appendChild(keySpan);
        keyRow.appendChild(copyBtn);
        tdKey.appendChild(keyRow);
      } else {
        const missSpan = document.createElement('span');
        missSpan.className = 'key-missing';
        missSpan.textContent = 'Não salva (emitida antes) — reemita se precisar';
        tdKey.appendChild(missSpan);
      }
      const idNote = document.createElement('span');
      idNote.className = 'cell-note mono';
      idNote.textContent = `ID: ${r.licenseId || r.hashPrefix || '-'}`;
      tdKey.appendChild(idNote);
      tr.appendChild(tdKey);

      const tdExp = document.createElement('td');
      tdExp.className = 'mono';
      tdExp.textContent = r.status === 'revoked'
        ? `${formatDatePtBr(r.revokedAt)} (${r.reason || 'revogada'})`
        : formatDatePtBr(r.expiresAt);
      tr.appendChild(tdExp);

      const tdDays = document.createElement('td');
      tdDays.textContent = r.status === 'revoked' || r.daysLeft === null ? '-' : String(r.daysLeft);
      tr.appendChild(tdDays);

      const tdPub = document.createElement('td');
      if (r.publishedInLocalClone === true) tdPub.appendChild(makePill('Sync', 'ok'));
      else if (r.publishedInLocalClone === false) tdPub.appendChild(makePill('Pendente', 'warn'));
      else tdPub.appendChild(makePill(r.inDistPublic ? 'Local' : '-', ''));
      tr.appendChild(tdPub);

      const tdAct = document.createElement('td');
      if (r.status !== 'revoked' && r.licenseKeyHash && r.licenseKeyHash.length === 64) {
        const actWrap = document.createElement('div');
        actWrap.style.display = 'flex';
        actWrap.style.gap = '6px';
        actWrap.style.flexWrap = 'wrap';

        if (state.bindings && state.bindings[r.licenseKeyHash]) {
          const resetBtn = document.createElement('button');
          resetBtn.type = 'button';
          resetBtn.className = 'btn btn-secondary btn-sm';
          resetBtn.textContent = 'Resetar PC';
          resetBtn.addEventListener('click', () => promptResetBinding(r, state.bindings[r.licenseKeyHash]));
          actWrap.appendChild(resetBtn);
        }

        const revBtn = document.createElement('button');
        revBtn.type = 'button';
        revBtn.className = 'btn btn-danger-outline btn-sm';
        revBtn.textContent = 'Revogar';
        revBtn.addEventListener('click', () => promptRevoke(r));
        actWrap.appendChild(revBtn);
        tdAct.appendChild(actWrap);
      } else {
        tdAct.textContent = '-';
      }
      tr.appendChild(tdAct);

      tbody.appendChild(tr);
    }
  }

  function promptRevoke(row) {
    openConfirmModal({
      title: 'Confirmar revogação local',
      description: 'A licença será adicionada ao revoked.json em dist-public e removida do staging local. Depois clique em "Publicar dist-public" para enviar ao GitHub.',
      rows: [
        ['Usuário (local)', row.customerRef || '-'],
        ['LicenseId', row.licenseId || '-'],
        ['Plano', row.plan || '-'],
        ['Hash (prefixo)', row.hashPrefix || '-'],
        ['Motivo', 'revoked-by-owner'],
      ],
      confirmLabel: 'Revogar licença',
      danger: true,
      onConfirm: async () => {
        const logBox = el('licenses-log-box');
        const logEl = el('licenses-log');
        const badges = el('licenses-log-badges');
        logBox.classList.remove('is-hidden');
        clearChildren(badges);
        badges.appendChild(makePill('Revogando...', 'gold'));
        logEl.textContent = '';

        const { data } = await apiRequest('/api/licenses/revoke', {
          method: 'POST',
          body: {
            confirm: true,
            licenseKeyHash: row.licenseKeyHash,
            licenseId: row.licenseId || '',
            customerRef: row.customerRef || '',
            reason: 'revoked-by-owner',
          },
        });
        clearChildren(badges);
        badges.appendChild(makePill(`exit ${data.exitCode ?? '?'}`, data.ok ? 'ok' : 'err'));
        logEl.textContent = [data.stdout, data.stderr, data.error].filter(Boolean).join('\n') || '(sem saída)';
        await loadLicenses();
      },
    });
  }

  async function promptPublishDistPublic() {
    const { httpStatus, data } = await apiRequest('/api/licenses/publish-preview');
    if (httpStatus !== 200 || !data.ok) {
      el('licenses-log-box').classList.remove('is-hidden');
      el('licenses-log').textContent = data.error || 'Falha ao gerar prévia de publicação.';
      return;
    }

    openConfirmModal({
      title: 'Publicar dist-public em soulforge-licenses-public',
      description: 'Revise os comandos git exatos abaixo antes de executar o push para o repositório público.',
      rows: [
        ['Destino', `${data.repoUrl} (${data.branch})`],
        ['Arquivos em dist-public', String((data.distFiles || []).length)],
        ['Adicionados', data.changes.added.length ? data.changes.added.join(', ') : '(nenhum)'],
        ['Modificados', data.changes.modified.length ? data.changes.modified.join(', ') : '(nenhum)'],
        ['Removidos', data.changes.removed.length ? data.changes.removed.join(', ') : '(nenhum)'],
      ],
      commands: data.commands,
      confirmLabel: 'Confirmar e publicar dist-public',
      danger: false,
      onConfirm: async () => {
        const logBox = el('licenses-log-box');
        const logEl = el('licenses-log');
        const badges = el('licenses-log-badges');
        logBox.classList.remove('is-hidden');
        clearChildren(badges);
        badges.appendChild(makePill('Publicando...', 'gold'));
        logEl.textContent = '';

        await streamNdjson(
          '/api/licenses/publish',
          { confirm: true },
          {
            onLog: (stream, line) => appendLog(logEl, line, stream),
            onDone: (evt) => {
              clearChildren(badges);
              badges.appendChild(makePill(evt.ok ? 'Publicado' : 'Falhou', evt.ok ? 'ok' : 'err'));
              if (evt.pushStatus) badges.appendChild(makePill(evt.pushStatus, evt.pushStatus === 'published' ? 'ok' : 'warn'));
              if (evt.durationMs !== undefined) badges.appendChild(makePill(`${evt.durationMs} ms`, 'gold'));
              if (evt.error) appendLog(logEl, evt.error, 'stderr');
            },
          }
        );
        await loadLicenses();
      },
    });
  }

  function wireIssueForm() {
    el('preset-trial').addEventListener('click', () => {
      el('issue-plan').value = 'trial';
      el('issue-days').value = '3';
    });
    el('preset-monthly').addEventListener('click', () => {
      el('issue-plan').value = 'monthly';
      el('issue-days').value = '30';
    });
    el('preset-owner').addEventListener('click', () => {
      el('issue-plan').value = 'owner';
      el('issue-days').value = '365';
    });

    el('btn-issue-clear').addEventListener('click', () => {
      el('form-issue').reset();
      el('issue-plan').value = 'monthly';
      el('generated-key-box').classList.add('is-hidden');
    });

    el('btn-copy-key').addEventListener('click', () => {
      const k = el('generated-key-value').textContent.trim();
      if (k) copyText(k, el('btn-copy-key'), 'Copiar');
    });

    el('form-issue').addEventListener('submit', (e) => {
      e.preventDefault();
      const customerRef = el('issue-ref').value.trim();
      const plan = el('issue-plan').value;
      const daysRaw = el('issue-days').value.trim();
      const note = el('issue-note').value.trim();

      if (!customerRef) {
        el('issue-ref').focus();
        return;
      }
      const days = daysRaw ? Number.parseInt(daysRaw, 10) : 0;
      if (daysRaw && (!Number.isInteger(days) || days < 1 || days > 3650)) {
        el('issue-days').focus();
        return;
      }

      const defaultDays = plan === 'trial' ? 3 : plan === 'monthly' ? 30 : 365;
      openConfirmModal({
        title: 'Confirmar emissão local de licença (uso único)',
        description: 'A chave será assinada localmente com RSA-2048 (RS256). No 1º uso no Otimizador, ela trava automaticamente naquele computador (via Worker).',
        rows: [
          ['Usuário (local)', customerRef],
          ['Plano', plan],
          ['Validade', `${days > 0 ? days : defaultDays} dia(s)`],
          ['Ativação', 'Automática no 1º PC (uso único)'],
          ['Observação (local)', note || '(nenhuma)'],
        ],
        confirmLabel: 'Emitir agora',
        danger: false,
        onConfirm: async () => {
          const btn = el('btn-issue-submit');
          btn.disabled = true;
          btn.textContent = 'Emitindo...';
          try {
            const payload = { confirm: true, customerRef, plan, note };
            if (days > 0) payload.days = days;
            const { data } = await apiRequest('/api/licenses/issue', { method: 'POST', body: payload });

            const logBox = el('licenses-log-box');
            const logEl = el('licenses-log');
            const badges = el('licenses-log-badges');
            logBox.classList.remove('is-hidden');
            clearChildren(badges);
            badges.appendChild(makePill(`exit ${data.exitCode ?? '?'}`, data.ok ? 'ok' : 'err'));
            if (data.durationMs !== undefined) badges.appendChild(makePill(`${data.durationMs} ms`, 'gold'));
            logEl.textContent = [data.stdout, data.stderr, data.error].filter(Boolean).join('\n') || '(sem saída)';

            if (data.ok && data.licenseKey) {
              el('generated-key-box').classList.remove('is-hidden');
              el('generated-key-value').textContent = data.licenseKey;
              el('generated-key-meta').textContent = `${data.licenseId || ''} · expira em ${formatDatePtBr(data.expiresAt)} · uso único (1º PC)`;
              await loadLicenses();
            }
          } finally {
            btn.disabled = false;
            btn.textContent = 'Emitir licença';
          }
        },
      });
    });
  }

  function promptResetBinding(row, binding) {
    openConfirmModal({
      title: 'Resetar ativação (liberar outro PC)',
      description: 'Remove a trava atual no Cloudflare Worker. O próximo computador que abrir esta chave será travado automaticamente como o novo PC único.',
      rows: [
        ['Usuário (local)', row.customerRef || '-'],
        ['LicenseId', row.licenseId || '-'],
        ['Perfil/Conta', binding && binding.profile ? binding.profile : '-'],
        ['Ativada desde', binding && binding.boundAt ? formatDatePtBr(binding.boundAt) : '-'],
      ],
      confirmLabel: 'Resetar PC',
      danger: false,
      onConfirm: async () => {
        const logBox = el('licenses-log-box');
        const logEl = el('licenses-log');
        const badges = el('licenses-log-badges');
        logBox.classList.remove('is-hidden');
        clearChildren(badges);
        badges.appendChild(makePill('Resetando...', 'gold'));
        logEl.textContent = '';

        const { data } = await apiRequest('/api/licenses/reset-binding', {
          method: 'POST',
          body: { confirm: true, licenseKeyHash: row.licenseKeyHash },
        });
        clearChildren(badges);
        badges.appendChild(makePill(data.ok ? 'Resetado' : 'Falhou', data.ok ? 'ok' : 'err'));
        logEl.textContent = data.ok
          ? `Ativação resetada para ${row.licenseId || row.hashPrefix}. O próximo uso travará automaticamente no novo PC.`
          : (data.error || 'Falha ao resetar ativação no Worker.');
        await loadLicenses();
      },
    });
  }

  function wireReleaseTab() {
    el('btn-refresh-status').addEventListener('click', loadStatus);
    el('btn-bump-patch').addEventListener('click', () => {
      const next = bumpSemVer(state.currentVersion, 'patch');
      if (next) el('rel-target-version').value = next;
    });
    el('btn-bump-minor').addEventListener('click', () => {
      const next = bumpSemVer(state.currentVersion, 'minor');
      if (next) el('rel-target-version').value = next;
    });

    el('btn-rel-log-clear').addEventListener('click', () => {
      el('rel-log').textContent = '';
      el('rel-log-box').classList.add('is-hidden');
    });

    el('btn-rel-validate').addEventListener('click', async () => {
      const logBox = el('rel-log-box');
      const logEl = el('rel-log');
      const badges = el('rel-log-badges');
      logBox.classList.remove('is-hidden');
      clearChildren(badges);
      badges.appendChild(makePill('Validando...', 'gold'));
      logEl.textContent = '';

      el('btn-rel-validate').disabled = true;
      try {
        await streamNdjson('/api/release/validate', {}, {
          onLog: (s, l) => appendLog(logEl, l, s),
          onDone: (evt) => {
            clearChildren(badges);
            badges.appendChild(makePill(evt.ok ? 'Validação OK' : 'Falhou', evt.ok ? 'ok' : 'err'));
            if (evt.durationMs !== undefined) badges.appendChild(makePill(`${evt.durationMs} ms`, 'gold'));
          },
        });
      } finally {
        el('btn-rel-validate').disabled = false;
      }
    });

    el('btn-rel-build').addEventListener('click', () => {
      const targetVersion = el('rel-target-version').value.trim().replace(/^v/i, '');
      const forceExe = el('rel-force-exe').checked;
      if (!SEMVER_RE.test(targetVersion)) {
        el('rel-target-version').focus();
        return;
      }

      openConfirmModal({
        title: `Atualizar VERSION e rodar build.ps1 (${targetVersion})`,
        description: 'Atualiza VERSION e @version/const VERSION em optimizer.user.js, valida sintaxe e executa build.ps1 localmente (sem commit/push/tag).',
        rows: [
          ['Versão atual', state.currentVersion || '-'],
          ['Nova versão', targetVersion],
          ['Flag -ForceExe', forceExe ? 'SIM (recompilar .exe)' : 'NÃO (preservar .exe / SmartScreen)'],
        ],
        confirmLabel: 'Atualizar e compilar',
        danger: false,
        onConfirm: async () => {
          const logBox = el('rel-log-box');
          const logEl = el('rel-log');
          const badges = el('rel-log-badges');
          logBox.classList.remove('is-hidden');
          clearChildren(badges);
          badges.appendChild(makePill('Executando build.ps1...', 'gold'));
          logEl.textContent = '';

          el('btn-rel-build').disabled = true;
          let metaInfo = null;
          try {
            await streamNdjson(
              '/api/release/build',
              { confirm: true, targetVersion, forceExe },
              {
                onLog: (s, l) => appendLog(logEl, l, s),
                onMeta: (m) => { metaInfo = m; },
                onDone: (evt) => {
                  clearChildren(badges);
                  badges.appendChild(makePill(evt.ok ? 'Build OK' : 'Build falhou', evt.ok ? 'ok' : 'err'));
                  if (metaInfo) {
                    badges.appendChild(makePill(
                      `SHA256_MATCH=${metaInfo.sha256Match ? 'True' : 'False'}`,
                      metaInfo.sha256Match ? 'ok' : 'err'
                    ));
                    if (metaInfo.zipSizeKb > 0) {
                      badges.appendChild(makePill(`.zip: ${metaInfo.zipSizeKb} KB`, 'gold'));
                    }
                  }
                  if (evt.durationMs !== undefined) badges.appendChild(makePill(`${evt.durationMs} ms`, 'gold'));
                  if (evt.error) appendLog(logEl, evt.error, 'stderr');
                },
              }
            );
            await loadStatus();
          } finally {
            el('btn-rel-build').disabled = false;
          }
        },
      });
    });

    el('btn-rel-git-plan').addEventListener('click', async () => {
      const targetVersion = el('rel-target-version').value.trim().replace(/^v/i, '');
      const commitMessage = el('rel-commit-msg').value.trim();
      const { httpStatus, data } = await apiRequest('/api/release/git-plan', {
        method: 'POST',
        body: { targetVersion, commitMessage },
      });

      const box = el('rel-git-plan-box');
      const badges = el('rel-git-plan-badges');
      const note = el('rel-git-plan-note');
      box.classList.remove('is-hidden');
      clearChildren(badges);
      clearChildren(note);

      if (httpStatus !== 200 || !data.ok) {
        badges.appendChild(makePill('Plano inválido', 'err'));
        el('rel-git-cmds').textContent = data.error || 'Erro ao gerar comandos.';
        el('btn-exec-git-plan').disabled = true;
        return;
      }

      state.lastGitPlan = data;
      badges.appendChild(makePill(`branch: ${data.branch}`, 'gold'));
      badges.appendChild(makePill(`tag: ${data.tag}`, data.tagExists ? 'err' : 'ok'));
      badges.appendChild(makePill(`${data.stagePaths.length} arquivo(s)`, data.stagePaths.length > 0 ? 'ok' : 'warn'));
      el('rel-git-cmds').textContent = data.commands.join('\n');
      el('btn-exec-git-plan').disabled = !data.canExecute;

      if (data.tagExists) {
        const w = document.createElement('div');
        w.className = 'warning-inline';
        w.textContent = `A tag ${data.tag} já existe localmente. Escolha outra versão SemVer.`;
        note.appendChild(w);
      } else if (data.protectedModified && data.protectedModified.length > 0) {
        const w = document.createElement('div');
        w.className = 'warning-inline';
        w.textContent = `Arquivos protegidos modificados: ${data.protectedModified.map((p) => p.path).join(', ')}. Reverter antes de executar.`;
        note.appendChild(w);
      } else if (data.blockedPaths && data.blockedPaths.length > 0) {
        const w = document.createElement('div');
        w.className = 'ok-inline';
        w.textContent = `Ignorados com segurança no stage: ${data.blockedPaths.map((p) => p.path).join(', ')}.`;
        note.appendChild(w);
      }
    });

    el('btn-copy-git-cmds').addEventListener('click', () => {
      const text = el('rel-git-cmds').textContent.trim();
      if (text) copyText(text, el('btn-copy-git-cmds'), 'Copiar comandos');
    });

    el('btn-exec-git-plan').addEventListener('click', () => {
      const plan = state.lastGitPlan;
      if (!plan || !plan.canExecute) return;

      openConfirmModal({
        title: `Confirmar Commit, Tag e Push (${plan.tag})`,
        description: 'Esta ação executará commit, criará a tag e fará push para origin. Revise os comandos exatos abaixo.',
        rows: [
          ['Branch', plan.branch],
          ['Tag', plan.tag],
          ['Commit', plan.commitMessage],
          ['Arquivos no stage', plan.stagePaths.join(', ')],
        ],
        commands: plan.commands,
        requireExactText: plan.tag,
        requireLabel: `Para confirmar o push da release, digite exatamente "${plan.tag}":`,
        confirmLabel: `Executar ${plan.tag}`,
        danger: true,
        onConfirm: async () => {
          const logBox = el('rel-log-box');
          const logEl = el('rel-log');
          const badges = el('rel-log-badges');
          logBox.classList.remove('is-hidden');
          clearChildren(badges);
          badges.appendChild(makePill(`Enviando ${plan.tag}...`, 'gold'));
          logEl.textContent = '';

          await streamNdjson(
            '/api/release/git-execute',
            {
              confirm: true,
              targetVersion: plan.targetVersion,
              commitMessage: plan.commitMessage,
              confirmTag: plan.tag,
            },
            {
              onLog: (s, l) => appendLog(logEl, l, s),
              onDone: (evt) => {
                clearChildren(badges);
                badges.appendChild(makePill(evt.ok ? `Release ${plan.tag} enviada` : 'Falhou', evt.ok ? 'ok' : 'err'));
                if (evt.durationMs !== undefined) badges.appendChild(makePill(`${evt.durationMs} ms`, 'gold'));
                if (evt.error) appendLog(logEl, evt.error, 'stderr');
              },
            }
          );
          await loadStatus();
        },
      });
    });
  }

  async function runCryptoSuite() {
    const modal = el('crypto-modal');
    const out = el('crypto-stdout');
    const badges = el('crypto-badges');
    clearChildren(badges);
    badges.appendChild(makePill('Executando...', 'gold'));
    out.textContent = '';
    modal.classList.remove('is-hidden');

    await streamNdjson('/api/licenses/test-crypto', {}, {
      onLog: (s, l) => appendLog(out, l, s),
      onDone: (evt) => {
        clearChildren(badges);
        badges.appendChild(makePill(evt.ok ? 'PASS' : 'FAIL', evt.ok ? 'ok' : 'err'));
        if (evt.durationMs !== undefined) badges.appendChild(makePill(`${evt.durationMs} ms`, 'gold'));
      },
    });
  }

  function wireGlobal() {
    document.querySelectorAll('.tab').forEach((btn) => {
      btn.addEventListener('click', () => switchTab(btn.dataset.tab));
    });

    el('btn-refresh-licenses').addEventListener('click', loadLicenses);
    el('btn-publish-dist').addEventListener('click', promptPublishDistPublic);
    el('btn-licenses-log-clear').addEventListener('click', () => {
      el('licenses-log').textContent = '';
      el('licenses-log-box').classList.add('is-hidden');
    });

    el('licenses-search').addEventListener('input', renderLicensesTable);
    document.querySelectorAll('[data-filter]').forEach((chip) => {
      chip.addEventListener('click', () => {
        state.licenseFilter = chip.dataset.filter;
        document.querySelectorAll('[data-filter]').forEach((c) => c.classList.toggle('is-selected', c === chip));
        renderLicensesTable();
      });
    });

    el('confirm-type-input').addEventListener('input', () => {
      if (state.expectedConfirmText) {
        el('confirm-ok').disabled = el('confirm-type-input').value.trim() !== state.expectedConfirmText;
      }
    });
    el('confirm-close').addEventListener('click', closeConfirmModal);
    el('confirm-cancel').addEventListener('click', closeConfirmModal);
    el('confirm-ok').addEventListener('click', () => {
      if (el('confirm-ok').disabled) return;
      const fn = state.pendingConfirmAction;
      closeConfirmModal();
      if (typeof fn === 'function') fn();
    });

    el('btn-run-crypto').addEventListener('click', runCryptoSuite);
    el('crypto-close').addEventListener('click', () => el('crypto-modal').classList.add('is-hidden'));
    el('crypto-ok').addEventListener('click', () => el('crypto-modal').classList.add('is-hidden'));
  }

  const CHECKLIST_LS_KEY = 'sfAdmin.checklist.2.0.0';
  const FALLBACK_PATCH_NOTES = {
    version: '2.0.0',
    title: 'Notas do Patch (Soulforge) — Base da v2.0.0',
    categories: [
      { id: 'classes_skills', title: 'Classes / Skills', items: ['Todos os 10 tetos de classe sincronizados + leitura direta de st.caps ao vivo.', 'Removida penalidade pós-nível 96 (96–150) + rendimentos decrescentes de SOR/AGI.', 'Skills ao vivo: Cometa da Ruína 470%, Execução Glacial 480%, Vendaval Interior (+1% ATQ / +0,6% duplo).'] },
      { id: 'wb_subclasses', title: 'World Boss / Subclasses / Reações', items: ['Em alta: Pistoleira, Lâmina Fantasma, Ninja das Sombras, Mestre das Feras, Lâmina do Ocaso e Mestre das Marés.', 'Ajustadas: Tempestário, Marionetista, Bruxa da Névoa, Ceifador e Piromante.', 'Novas reações: Gravidade (Terra+Sombra), Estilhaçar (Gelo+Terra), Julgamento (Terra+Luz).', 'Janela WB: Segurar +160% (6s) · Auto +100%.', 'Ranking real de pets de combate em wb/depths/boss (Imortais + 24 elementais).'] },
      { id: 'blacksmith_compare', title: 'Ferreiro / Comparação', items: ['Proteção padrão +10 no Ferreiro (sem conflitar com trava manual).', 'Limite diário buyOre (1.000/dia) com retry automático pelo restante.', 'Limiar "Quase igual" < 1%.', 'Auto-update do .exe destravado para qualquer mudança de SHA-256.'] },
      { id: 'guild_vein', title: 'Jazida da Guilda', items: ['Schema real save.jazida (left/7200s, chests/2, elos/2, galeria ativa) com fallback seguro.'] },
    ],
  };
  let lastPatchNotes = FALLBACK_PATCH_NOTES;
  let lastChecklist = [];

  function renderPatchNotes(notes) {
    lastPatchNotes = (notes && Array.isArray(notes.categories)) ? notes : FALLBACK_PATCH_NOTES;
    const grid = el('patch-notes-grid');
    if (!grid) return;
    clearChildren(grid);
    for (const cat of lastPatchNotes.categories) {
      const box = document.createElement('div');
      box.className = 'patch-note-cat';
      const h3 = document.createElement('h3');
      h3.textContent = cat.title || cat.id;
      const ul = document.createElement('ul');
      for (const it of (cat.items || [])) {
        const li = document.createElement('li');
        li.textContent = it;
        ul.appendChild(li);
      }
      box.appendChild(h3);
      box.appendChild(ul);
      grid.appendChild(box);
    }
  }

  function formatPatchNotesMarkdown(notes) {
    const src = (notes && Array.isArray(notes.categories)) ? notes : FALLBACK_PATCH_NOTES;
    const lines = [`## ${src.title || 'Notas do Patch — v2.0.0'}`, ''];
    for (const cat of src.categories) {
      lines.push(`### ${cat.title || cat.id}`);
      for (const it of (cat.items || [])) lines.push(`- ${it}`);
      lines.push('');
    }
    return lines.join('\n').trim();
  }

  function renderChecklist(items) {
    lastChecklist = Array.isArray(items) ? items : [];
    const list = el('checklist-list');
    const prog = el('checklist-progress');
    if (!list) return;
    clearChildren(list);
    let doneCount = 0;
    for (const item of lastChecklist) {
      if (item.done) doneCount += 1;
      const lbl = document.createElement('label');
      lbl.className = `checklist-item${item.done ? ' is-done' : ''}`;
      const cb = document.createElement('input');
      cb.type = 'checkbox';
      cb.checked = Boolean(item.done);
      cb.addEventListener('change', async () => {
        item.done = cb.checked;
        lbl.classList.toggle('is-done', item.done);
        try { localStorage.setItem(CHECKLIST_LS_KEY, JSON.stringify(lastChecklist)); } catch {}
        updateChecklistProgress();
        await apiRequest('/api/release/checklist', { method: 'POST', body: { items: lastChecklist } });
      });
      const txt = document.createElement('span');
      txt.textContent = item.label;
      lbl.appendChild(cb);
      lbl.appendChild(txt);
      list.appendChild(lbl);
    }
    if (prog) {
      prog.textContent = `${doneCount}/${lastChecklist.length}`;
      prog.className = doneCount === lastChecklist.length && lastChecklist.length > 0 ? 'pill pill-ok' : 'pill pill-gold';
    }
  }

  function updateChecklistProgress() {
    const prog = el('checklist-progress');
    if (!prog) return;
    const doneCount = lastChecklist.filter((i) => i.done).length;
    prog.textContent = `${doneCount}/${lastChecklist.length}`;
    prog.className = doneCount === lastChecklist.length && lastChecklist.length > 0 ? 'pill pill-ok' : 'pill pill-gold';
  }

  async function loadReleaseMeta() {
    try {
      const { httpStatus, data } = await apiRequest('/api/release/notes');
      if (httpStatus === 200 && data && data.ok && data.notes) renderPatchNotes(data.notes);
      else renderPatchNotes(FALLBACK_PATCH_NOTES);
    } catch {
      renderPatchNotes(FALLBACK_PATCH_NOTES);
    }
    try {
      const { httpStatus, data } = await apiRequest('/api/release/checklist');
      if (httpStatus === 200 && data && data.ok && data.checklist && Array.isArray(data.checklist.items)) {
        renderChecklist(data.checklist.items);
        try { localStorage.setItem(CHECKLIST_LS_KEY, JSON.stringify(data.checklist.items)); } catch {}
      } else {
        const cached = JSON.parse(localStorage.getItem(CHECKLIST_LS_KEY) || '[]');
        renderChecklist(Array.isArray(cached) ? cached : []);
      }
    } catch {
      try {
        const cached = JSON.parse(localStorage.getItem(CHECKLIST_LS_KEY) || '[]');
        renderChecklist(Array.isArray(cached) ? cached : []);
      } catch {
        renderChecklist([]);
      }
    }
  }

  function wireReleaseMeta() {
    const copyNotesBtn = el('btn-copy-patch-notes');
    if (copyNotesBtn) {
      copyNotesBtn.addEventListener('click', () => {
        copyText(formatPatchNotesMarkdown(lastPatchNotes), copyNotesBtn, 'Copiar Markdown');
      });
    }
    const resetBtn = el('btn-reset-checklist');
    if (resetBtn) {
      resetBtn.addEventListener('click', async () => {
        const { httpStatus, data } = await apiRequest('/api/release/checklist', { method: 'POST', body: { reset: true } });
        if (httpStatus === 200 && data && data.ok && data.checklist) {
          renderChecklist(data.checklist.items);
          try { localStorage.setItem(CHECKLIST_LS_KEY, JSON.stringify(data.checklist.items)); } catch {}
        }
      });
    }
  }

  let lastUsageReport = null;
  let usageFeatureFilter = 'all';

  function formatDateTimePtBr(ts) {
    const n = Number(ts);
    if (!Number.isFinite(n) || n <= 0) return '-';
    return new Date(n).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
  }

  async function loadTelemetryConfig() {
    const { httpStatus, data } = await apiRequest('/api/telemetry/config');
    if (httpStatus !== 200 || !data || !data.ok) return;
    el('tel-worker-url').value = data.workerUrl || '';
    el('tel-token-status').textContent = data.hasAdminToken ? 'token salvo' : 'não salvo';
  }

  function renderUsageAccounts() {
    const tbody = el('usage-accounts-tbody');
    if (!tbody) return;
    clearChildren(tbody);
    const q = (el('usage-accounts-search')?.value || '').trim().toLowerCase();
    const list = (lastUsageReport && Array.isArray(lastUsageReport.accounts) ? lastUsageReport.accounts : [])
      .filter((a) => !q || String(a.account || '').toLowerCase().includes(q) || String(a.profile || '').toLowerCase().includes(q));
    if (!list.length) {
      const tr = document.createElement('tr');
      const td = document.createElement('td');
      td.colSpan = 6;
      td.className = 'empty-cell';
      td.textContent = 'Nenhuma conta registrada ainda.';
      tr.appendChild(td);
      tbody.appendChild(tr);
      return;
    }
    for (const acc of list) {
      const tr = document.createElement('tr');
      const topFeats = Object.entries(acc.features || {})
        .sort((a, b) => (Number(b[1]) || 0) - (Number(a[1]) || 0))
        .slice(0, 3)
        .map(([k, v]) => `${k} (${v})`)
        .join(', ');
      const cells = [
        acc.account || '-',
        acc.profile || 'default',
        `v${acc.ver || '?'}`,
        formatDateTimePtBr(acc.lastSeen),
        String(acc.totalEvents ?? 0),
        topFeats || '-',
      ];
      cells.forEach((txt, idx) => {
        const td = document.createElement('td');
        td.textContent = txt;
        if (idx === 0) td.style.fontWeight = '600';
        if (idx === 2) td.className = 'mono';
        tr.appendChild(td);
      });
      tbody.appendChild(tr);
    }
  }

  function renderUsageFeatures() {
    const tbody = el('usage-features-tbody');
    if (!tbody) return;
    clearChildren(tbody);
    const raw = lastUsageReport && Array.isArray(lastUsageReport.features) ? lastUsageReport.features : [];
    const maxCount = raw.reduce((m, f) => Math.max(m, Number(f.count) || 0), 1);
    const list = raw.filter((f) => {
      if (usageFeatureFilter === 'used') return (Number(f.count) || 0) > 0;
      if (usageFeatureFilter === 'unused') return (Number(f.count) || 0) === 0;
      return true;
    });
    if (!list.length) {
      const tr = document.createElement('tr');
      const td = document.createElement('td');
      td.colSpan = 5;
      td.className = 'empty-cell';
      td.textContent = 'Nenhum recurso neste filtro.';
      tr.appendChild(td);
      tbody.appendChild(tr);
      return;
    }
    for (const f of list) {
      const tr = document.createElement('tr');
      const tdName = document.createElement('td');
      const title = document.createElement('div');
      title.style.fontWeight = '600';
      title.textContent = f.label || f.feature;
      const sub = document.createElement('div');
      sub.className = 'cell-note mono';
      sub.textContent = f.feature;
      tdName.appendChild(title);
      tdName.appendChild(sub);

      const tdArea = document.createElement('td');
      tdArea.textContent = f.area || 'Outros';

      const tdCnt = document.createElement('td');
      const cnt = Number(f.count) || 0;
      const wrap = document.createElement('div');
      wrap.className = 'usage-bar-wrap';
      const bar = document.createElement('div');
      bar.className = 'usage-bar';
      const fill = document.createElement('div');
      fill.className = `usage-bar-fill${cnt === 0 ? ' is-zero' : ''}`;
      fill.style.width = `${cnt > 0 ? Math.max(4, Math.round((cnt / maxCount) * 100)) : 0}%`;
      bar.appendChild(fill);
      const badge = makePill(String(cnt), cnt === 0 ? 'warn' : 'ok');
      wrap.appendChild(bar);
      wrap.appendChild(badge);
      tdCnt.appendChild(wrap);

      const tdAcc = document.createElement('td');
      tdAcc.textContent = String(f.uniqueAccounts ?? 0);

      const tdLast = document.createElement('td');
      tdLast.textContent = cnt > 0 ? formatDateTimePtBr(f.lastSeen) : 'nunca';

      tr.appendChild(tdName);
      tr.appendChild(tdArea);
      tr.appendChild(tdCnt);
      tr.appendChild(tdAcc);
      tr.appendChild(tdLast);
      tbody.appendChild(tr);
    }
  }

  function renderUsageRecent() {
    const tbody = el('usage-recent-tbody');
    if (!tbody) return;
    clearChildren(tbody);
    const list = lastUsageReport && Array.isArray(lastUsageReport.recent) ? lastUsageReport.recent : [];
    if (!list.length) {
      const tr = document.createElement('tr');
      const td = document.createElement('td');
      td.colSpan = 5;
      td.className = 'empty-cell';
      td.textContent = 'Sem eventos recentes.';
      tr.appendChild(td);
      tbody.appendChild(tr);
      return;
    }
    for (const ev of list) {
      const tr = document.createElement('tr');
      const cols = [
        formatDateTimePtBr(ev.ts),
        `${ev.account || '-'} (${ev.profile || 'default'})`,
        ev.tab || '-',
        ev.feature || ev.event || '-',
        `v${ev.ver || '?'}`,
      ];
      cols.forEach((txt, idx) => {
        const td = document.createElement('td');
        td.textContent = txt;
        if (idx === 3 || idx === 4) td.className = 'mono';
        tr.appendChild(td);
      });
      tbody.appendChild(tr);
    }
  }

  function applyUsageReport(report) {
    lastUsageReport = report;
    const pill = el('usage-source-pill');
    if (pill) {
      pill.textContent = report.source === 'remote' ? 'Remoto (Worker)' : 'Local (Importado)';
      pill.className = report.source === 'remote' ? 'pill pill-ok' : 'pill pill-gold';
    }
    el('usage-kpi-accounts').textContent = String(report.totals?.accounts ?? 0);
    el('usage-kpi-events').textContent = String(report.totals?.events ?? 0);
    el('usage-kpi-used').textContent = String(report.totals?.featuresUsed ?? 0);
    el('usage-kpi-unused').textContent = String(report.totals?.featuresUnused ?? 0);
    renderUsageAccounts();
    renderUsageFeatures();
    renderUsageRecent();
  }

  async function loadUsageReport(source = 'auto') {
    const msg = el('tel-config-msg');
    const { httpStatus, data } = await apiRequest(`/api/telemetry/report?source=${encodeURIComponent(source)}`);
    if (httpStatus !== 200 || !data || !data.ok) {
      if (msg) msg.textContent = (data && data.error) || 'Erro ao buscar relatório.';
      return;
    }
    if (msg && source !== 'keep') msg.textContent = `Atualizado (${data.source === 'remote' ? 'Worker remoto' : 'local'}).`;
    applyUsageReport(data);
  }

  function wireUsageTab() {
    el('btn-usage-refresh')?.addEventListener('click', () => loadUsageReport('auto'));
    el('usage-accounts-search')?.addEventListener('input', renderUsageAccounts);
    document.querySelectorAll('[data-ufilter]').forEach((chip) => {
      chip.addEventListener('click', () => {
        usageFeatureFilter = chip.dataset.ufilter;
        document.querySelectorAll('[data-ufilter]').forEach((c) => c.classList.toggle('is-selected', c === chip));
        renderUsageFeatures();
      });
    });
    el('form-telemetry-config')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const workerUrl = el('tel-worker-url').value.trim();
      const adminToken = el('tel-admin-token').value.trim();
      const { httpStatus, data } = await apiRequest('/api/telemetry/config', {
        method: 'POST',
        body: { workerUrl, adminToken },
      });
      const msg = el('tel-config-msg');
      if (httpStatus === 200 && data && data.ok) {
        el('tel-admin-token').value = '';
        el('tel-token-status').textContent = data.hasAdminToken ? 'token salvo' : 'não salvo';
        if (msg) msg.textContent = 'Configuração salva localmente.';
        await loadUsageReport('auto');
      } else if (msg) {
        msg.textContent = (data && data.error) || 'Falha ao salvar configuração.';
      }
    });
    el('btn-tel-clear-token')?.addEventListener('click', async () => {
      const { httpStatus, data } = await apiRequest('/api/telemetry/config', {
        method: 'POST',
        body: { clearToken: true },
      });
      if (httpStatus === 200 && data && data.ok) {
        el('tel-token-status').textContent = 'não salvo';
        el('tel-config-msg').textContent = 'Token removido.';
        await loadUsageReport('local');
      }
    });
    el('btn-tel-import')?.addEventListener('click', async () => {
      const ta = el('tel-import-json');
      const msg = el('tel-config-msg');
      let parsed;
      try {
        parsed = JSON.parse(ta.value.trim());
      } catch {
        if (msg) msg.textContent = 'JSON inválido para importação.';
        return;
      }
      const { httpStatus, data } = await apiRequest('/api/telemetry/import', {
        method: 'POST',
        body: { payload: parsed },
      });
      if (httpStatus === 200 && data && data.ok) {
        ta.value = '';
        if (msg) msg.textContent = 'Log local importado com sucesso!';
        applyUsageReport(data.report);
      } else if (msg) {
        msg.textContent = (data && data.error) || 'Falha ao importar JSON.';
      }
    });
    el('btn-tel-clear-local')?.addEventListener('click', async () => {
      const { httpStatus, data } = await apiRequest('/api/telemetry/clear-local', { method: 'POST', body: {} });
      if (httpStatus === 200 && data && data.ok) {
        el('tel-config-msg').textContent = 'Dados locais de uso limpos.';
        applyUsageReport(data.report);
      }
    });
  }

  wireGlobal();
  wireIssueForm();
  wireReleaseTab();
  wireReleaseMeta();
  wireUsageTab();
  loadStatus();
  loadLicenses();
  loadReleaseMeta();
})();
