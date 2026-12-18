(() => {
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
    status.textContent = connected ? 'Conectado ao PC · Atualizado às ' + lastUpdate
      : 'Servidor indisponível. Verifique se o C4K está em execução no PC.' + (lastUpdate ? ' Dados da última atualização às ' + lastUpdate + '.' : '');
    retry.hidden = connected;
  };
  window.c4kApi = async (url, method = 'GET', body) => {
    let response;
    try {
      response = await fetch('/admin/api/' + url, {
        method, headers: { 'X-C4K-Admin': '1', ...(body ? { 'Content-Type': 'application/json' } : {}) },
        body: body ? JSON.stringify(body) : undefined,
        ...(method === 'GET' ? { signal: AbortSignal.timeout(12000) } : {})
      });
    } catch {
      window.c4kConnection(false);
      throw Error(method === 'GET' ? 'Não foi possível atualizar. Tente novamente quando o servidor estiver disponível.' : 'Conexão interrompida. Confira o resultado antes de repetir a ação.');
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
