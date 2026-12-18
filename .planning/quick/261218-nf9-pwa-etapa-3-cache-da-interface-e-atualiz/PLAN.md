# PWA etapa 3

1. Cache versionado somente para HTML estático, CSS, JS, manifesto e ícones; lista explícita. APIs, mídia e mutações sempre rede, sem fila offline.
2. Worker na origem administrativa com scope / para incluir /list; indisponibilidade usa interface cacheada e estado de conexão existente.
3. Versão derivada do conteúdo da interface. Worker novo aguarda ação; aviso e atualização explícita, confirmação de formulários alterados. Não recarregar outras janelas automaticamente.
4. Servidor informa versão; cliente bloqueia mutações de interface incompatível após atualização. GET continua recuperável.
5. Edge real: offline/reabertura, conteúdo do cache, recuperação, atualização aguardando e ativação. Build/smoke/publicação local com backup.

Referências: https://developer.mozilla.org/en-US/docs/Web/API/Service_Worker_API/Using_Service_Workers e https://web.dev/articles/service-worker-lifecycle
Etapa 4 (LAN autenticada) permanece pendente.
