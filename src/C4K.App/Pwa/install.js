(() => {
  let prompt;
  const section = document.createElement('details');
  section.className = 'install-help';
  const title = document.createElement('summary');
  title.textContent = 'C4K como aplicativo';
  const hint = document.createElement('p');
  hint.textContent = 'No Edge ou Chrome deste PC, use o menu do navegador e escolha instalar este site como aplicativo. Abra sempre pelo mesmo endereço (localhost ou 127.0.0.1). O servidor C4K precisa estar em execução.';
  if (location.protocol === 'https:') hint.textContent = 'No Chrome do Android, abra o menu e escolha Instalar aplicativo ou Adicionar à tela inicial. O certificado deve estar confiável e o PC ligado na mesma rede.';
  const button = document.createElement('button');
  button.type = 'button';
  button.textContent = 'Instalar C4K';
  button.hidden = true;
  section.append(title, hint, button);
  section.dataset.view = 'settings';
  (document.querySelector('main') || document.body).append(section);
  const installed = () => {
    button.hidden = true;
    hint.textContent = 'C4K aberto como aplicativo. O servidor no PC precisa continuar em execução.';
  };
  if (matchMedia('(display-mode: standalone)').matches) installed();
  window.addEventListener('beforeinstallprompt', event => {
    event.preventDefault();
    prompt = event;
    button.hidden = false;
  });
  button.addEventListener('click', async () => {
    if (!prompt) return;
    const pending = prompt;
    prompt = null;
    button.hidden = true;
    try { await pending.prompt(); await pending.userChoice; }
    catch { hint.textContent = 'Use o menu do Edge ou Chrome para instalar o C4K.'; }
  });
  window.addEventListener('appinstalled', () => {
    prompt = null;
    button.hidden = true;
    hint.textContent = 'C4K instalado. Abra pelo ícone criado no PC.';
  });
})();
