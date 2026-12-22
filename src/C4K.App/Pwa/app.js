(() => {
  document.querySelector('.skip-link')?.addEventListener('click', event => {
    event.preventDefault();
    document.querySelector('main')?.focus();
  });
  const uiVersion = document.querySelector('meta[name="c4k-ui-version"]')?.content;
  let stale = false, registration, changed = false, mutations = 0;
  const update = document.createElement('div');
  update.className = 'connection-banner';
  update.hidden = true;
  update.setAttribute('role', 'status');
  const updateText = document.createElement('p');
  const updateButton = document.createElement('button');
  updateButton.type = 'button';
  updateButton.textContent = 'Atualizar aplicativo';
  update.append(updateText, updateButton);
  document.querySelector('nav').after(update);
  const showUpdate = () => {
    update.hidden = false;
    updateText.textContent = 'Nova versão disponível. Atualize o aplicativo para continuar.';
  };
  document.addEventListener('input', event => { if (event.target.closest('form')) changed = true; });
  updateButton.onclick = async () => {
    if (mutations || document.querySelector('form[aria-busy="true"]')) {
      updateText.textContent = 'Aguarde a ação em andamento antes de atualizar.';
      return;
    }
    if (changed && !confirm('Atualizar e descartar alterações ainda não enviadas neste formulário?')) return;
    if (registration?.waiting) {
      updateButton.disabled = true;
      registration.waiting.postMessage({ type: 'ACTIVATE_UPDATE' });
      const reload = () => location.reload();
      navigator.serviceWorker.addEventListener('controllerchange', reload, { once: true });
    } else location.reload();
  };
  if ('serviceWorker' in navigator) {
    let hadController = Boolean(navigator.serviceWorker.controller);
    navigator.serviceWorker.addEventListener('controllerchange', () => {
      if (hadController && !updateButton.disabled) { stale = true; showUpdate(); }
      hadController = true;
    });
    navigator.serviceWorker.register('/admin/pwa/sw.js', { scope: '/', updateViaCache: 'none' })
      .then(value => {
        registration = value;
        if (value.waiting) showUpdate();
        value.addEventListener('updatefound', () => {
          const worker = value.installing;
          worker?.addEventListener('statechange', () => {
            if (worker.state === 'installed' && value.waiting) showUpdate();
          });
        });
        const check = () => value.update().catch(() => {});
        addEventListener('online', check);
        document.addEventListener('visibilitychange', () => { if (!document.hidden) check(); });
        setInterval(check, 60000);
      }).catch(() => {
        update.hidden = false;
        updateText.textContent = 'Interface offline indisponível. Conecte ao C4K e recarregue para tentar novamente.';
      });
  }
  const banner = document.createElement('div');
  banner.className = 'connection-banner';
  banner.setAttribute('role', 'status');
  const status = document.createElement('p');
  status.textContent = 'Conectando ao C4K…';
  const retry = document.createElement('button');
  retry.type = 'button';
  retry.textContent = 'Tentar novamente';
  retry.hidden = true;
  retry.onclick = () => window.refresh?.();
  banner.append(status, retry);
  document.querySelector('nav').after(banner);
  let lastUpdate;
  window.c4kConnection = connected => {
    banner.dataset.state = connected ? 'online' : 'offline';
    if (connected) lastUpdate = new Date().toLocaleTimeString('pt-BR');
    status.textContent = connected ? 'Conectado ao PC'
      : 'Servidor indisponível. Verifique se o C4K está em execução no PC.' + (lastUpdate ? ' Dados da última atualização às ' + lastUpdate + '.' : '');
    retry.hidden = connected;
  };
  window.c4kApi = async (url, method = 'GET', body) => {
    const csrf = window.c4kMobileSession ? await window.c4kMobileSession() : null;
    if (method !== 'GET' && stale) throw Error('Atualize o aplicativo antes de continuar.');
    let response;
    try {
      if (method !== 'GET') mutations++;
      response = await fetch('/admin/api/' + url, {
        method, headers: { 'X-C4K-Admin': '1', ...(csrf ? { 'X-C4K-CSRF': csrf } : {}), ...(uiVersion ? { 'X-C4K-UI-Version': uiVersion } : {}), ...(body ? { 'Content-Type': 'application/json' } : {}) },
        body: body ? JSON.stringify(body) : undefined,
        ...(method === 'GET' ? { signal: AbortSignal.timeout(12000) } : {})
      });
    } catch {
      window.c4kConnection(false);
      throw Error(method === 'GET' ? 'Não foi possível atualizar. Tente novamente quando o servidor estiver disponível.' : 'Conexão interrompida. Confira o resultado antes de repetir a ação.');
    } finally { if (method !== 'GET') mutations--; }
    if (response.status === 401) {
      location.replace('/admin/pair');
      throw Error('Sessão encerrada. Faça o pareamento novamente.');
    }
    if (response.headers.get('X-C4K-UI-Version') && response.headers.get('X-C4K-UI-Version') !== uiVersion) {
      stale = true;
      showUpdate();
      registration?.update().catch(() => {});
      if (method !== 'GET') throw Error('Atualize o aplicativo antes de continuar.');
    }
    if (response.status >= 500) window.c4kConnection(false);
    const value = await response.json().catch(() => ({}));
    if (!response.ok) throw Error(value.error || 'Não foi possível concluir a ação.');
    return value;
  };
  // Wrap existing form actions without replacing their validation or payloads.
  document.addEventListener('DOMContentLoaded', () => {
    for (const form of document.forms) {
      const action = form.onsubmit;
      if (!action) continue;
      let pending = false;
      form.onsubmit = async event => {
        event.preventDefault();
        if (pending) return;
        pending = true;
        const buttons = [...form.querySelectorAll('button')];
        const previous = buttons.map(button => ({ disabled: button.disabled, text: button.textContent }));
        form.setAttribute('aria-busy', 'true');
        buttons.forEach(button => button.disabled = true);
        const submit = buttons.find(button => button.type === 'submit');
        if (submit) submit.textContent = 'Aguarde…';
        try { await action.call(form, event); }
        finally {
          buttons.forEach((button, index) => { button.disabled = previous[index].disabled; button.textContent = previous[index].text; });
          form.setAttribute('aria-busy', 'false');
          pending = false;
        }
      };
    }
  });
  if (location.pathname === '/admin/') {
    const updateView = () => {
      const view = location.hash === '#settings' ? 'settings' : 'downloads';
      document.body.dataset.view = view;
      for (const link of document.querySelectorAll('nav a')) {
        link.removeAttribute('aria-current');
        if (link.hash === (view === 'settings' ? '#settings' : '#downloads')) link.setAttribute('aria-current', 'page');
      }
    };
    addEventListener('hashchange', updateView);
    updateView();
  }
})();
