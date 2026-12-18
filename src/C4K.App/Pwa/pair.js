(() => {
  const form = document.getElementById('pair-form');
  const button = document.getElementById('pair-submit');
  const message = document.getElementById('pair-message');
  form.onsubmit = async event => {
    event.preventDefault();
    if (button.disabled) return;
    button.disabled = true;
    message.textContent = 'Conectando…';
    try {
      const response = await fetch('/admin/api/session/pair', {
        method: 'POST', headers: { 'X-C4K-Admin': '1', 'Content-Type': 'application/json' },
        body: JSON.stringify({ code: document.getElementById('code').value, name: document.getElementById('device-name').value })
      });
      const value = await response.json().catch(() => ({}));
      if (!response.ok) throw Error(value.error || 'Não foi possível conectar. Confira o código no PC.');
      form.reset();
      location.replace('/admin/');
    } catch (error) { message.textContent = error instanceof TypeError ? 'Sem conexão com o PC. Verifique a rede e tente novamente.' : error.message; }
    finally { button.disabled = false; }
  };
})();
