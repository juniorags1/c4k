(() => {
  const remote = location.protocol === 'https:';
  let session;
  if (remote) window.c4kMobileSession = async () => {
    if (!session) session = fetch('/admin/api/session', {
      headers: { 'X-C4K-Admin': '1' }, signal: AbortSignal.timeout(12000)
    }).then(async response => {
      if (response.status === 401) { location.replace('/admin/pair'); throw Error('Faça o pareamento novamente.'); }
      if (!response.ok) throw Error('Não foi possível verificar a sessão.');
      return (await response.json()).csrf;
    }).catch(error => {
      session = null;
      window.c4kConnection?.(false);
      throw error;
    });
    return session;
  };
  const element = (tag, text) => { const node = document.createElement(tag); if (text) node.textContent = text; return node; };
  document.addEventListener('DOMContentLoaded', async () => {
    if (remote) {
      const logout = element('button', 'Sair deste celular');
      logout.type = 'button';
      logout.onclick = async () => {
        logout.disabled = true;
        try { await window.c4kApi('session/logout', 'POST'); location.replace('/admin/pair'); }
        catch (error) { logout.disabled = false; logout.textContent = error.message + ' Tentar sair novamente'; }
      };
      document.querySelector('nav').after(logout);
      // PC loopback installation links would point to the phone itself.
      const desktop = document.getElementById('desktop-manifest');
      if (desktop) {
        desktop.closest('details').hidden = true;
        document.getElementById('copy-pc').hidden = true;
        document.getElementById('install').hidden = true;
      }
      return;
    }
    if (location.pathname !== '/admin/') return;
    const section = element('section'); section.dataset.view = 'settings';
    section.append(element('h2', 'Acesso pelo celular'));
    const info = element('p'), message = element('p'); message.setAttribute('role', 'status');
    const help = element('details'), helpTitle = element('summary', 'Como conectar um celular');
    help.append(helpTitle, info); section.append(help, message);
    const devices = element('div');
    (document.querySelector('main') || document.body).append(section);
    const load = async () => {
      const state = await window.c4kApi('mobile');
      info.replaceChildren(); devices.replaceChildren();
      if (!state.enabled) { info.textContent = 'Acesso móvel desativado. No PC, execute scripts/Enable-MobileAccess.ps1 e reinicie o C4K para preparar HTTPS na rede doméstica.'; return state; }
      const link = element('a', state.origin + '/admin/'); link.href = state.origin + '/admin/';
      info.append(element('p', '1. No Android, baixe e instale a CA pública abaixo. Pesquise “Instalar certificado CA” nas configurações de segurança do aparelho. Confira a impressão digital com este PC antes de confiar.'), element('p', 'CA pública: '));
      const ca = element('a', 'Baixar certificado público C4K Mobile'); ca.href = state.caUrl; ca.download = 'C4K-Mobile-Root-CA.crt';
      const fingerprint = element('p', 'SHA-256: ' + state.caSha256); fingerprint.className = 'path';
      info.append(ca, fingerprint, element('p', 'Certificado do servidor válido até ' + new Date(state.certificateExpiresAt).toLocaleDateString('pt-BR')), element('p', '2. Abra este endereço no Chrome do Android, sem aviso de certificado: '), link, element('p', '3. Gere o código abaixo e digite no celular. Depois use “Instalar aplicativo” no Chrome. O PC deve estar ligado e os aparelhos na mesma rede.'));
      for (const device of state.devices) {
        const card = element('article'); card.append(element('strong', device.name), element('p', 'Acesso até ' + new Date(device.expiresAt).toLocaleString('pt-BR')));
        const revoke = element('button', 'Revogar acesso'); revoke.type = 'button';
        revoke.onclick = async () => {
          revoke.disabled = true;
          try { await window.c4kApi('mobile/devices/' + device.id, 'DELETE'); await load(); message.textContent = 'Acesso revogado.'; }
          catch (error) { message.textContent = error.message; revoke.disabled = false; }
        };
        card.append(revoke); devices.append(card);
      }
      if (!state.devices.length) devices.append(element('p', 'Nenhum celular conectado.'));
      return state;
    };
    try {
      const state = await load();
      if (!state.enabled) return;
      const invite = element('button', 'Gerar código para celular'); invite.type = 'button';
      invite.onclick = async () => {
        invite.disabled = true;
        try {
          const value = await window.c4kApi('mobile/invite', 'POST');
          message.textContent = 'Código: ' + value.code + ' · Válido até ' + new Date(value.expiresAt).toLocaleTimeString('pt-BR') + '. Uso único; até 5 tentativas.';
        } catch (error) { message.textContent = error.message; }
        finally { invite.disabled = false; }
      };
      const refresh = element('button', 'Atualizar dispositivos'); refresh.type = 'button'; refresh.onclick = () => load().catch(error => message.textContent = error.message);
      const revokeAll = element('button', 'Revogar todos os celulares'); revokeAll.type = 'button';
      revokeAll.onclick = async () => {
        if (!confirm('Encerrar o acesso de todos os celulares e invalidar o código de pareamento atual?')) return;
        revokeAll.disabled = true;
        try { await window.c4kApi('mobile/devices', 'DELETE'); await load(); message.textContent = 'Todos os acessos e convites foram revogados.'; }
        catch (error) { message.textContent = error.message; }
        finally { revokeAll.disabled = false; }
      };
      section.append(invite, refresh, revokeAll, element('h3', 'Dispositivos autorizados'), devices);
    } catch (error) { message.textContent = error.message; }
  });
})();
