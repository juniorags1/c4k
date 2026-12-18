---
status: complete
---
# PWA etapa 3 — cache e atualização controlada

Worker servido em /admin/pwa/sw.js com Service-Worker-Allowed: /, somente pela origem administrativa. Cache explícito de oito recursos: dois HTML estáticos, app.js/app.css, install.js, manifesto e dois ícones. APIs, métodos diferentes de GET, URLs com query, mídia e outras origens não são interceptados nem armazenados. Não há fila de comandos offline.

Versão SHA256 do conteúdo da interface, calculada no início do host e injetada em HTML, respostas administrativas e worker. Instalação valida todos os arquivos contra a mesma versão; falha descarta cache parcial. Interface servida integralmente do cache da versão ativa para evitar mistura de arquivos. Worker novo aguarda ação explícita, oferece Atualizar aplicativo e confirma descarte de formulários alterados. Outras janelas recebem aviso, sem recarga automática. Servidor recusa mutações com versão antiga (409). Compatibilidade preservada para ferramentas existentes que não enviam a versão.

Primeiro acesso online necessário para preparar cache; offline permite abrir interface, não consultar dados nem executar comandos. Downloads continuam dependendo do servidor. Interface offline pode permanecer até dados de site serem removidos pelo usuário/navegador. Reiniciar o servidor após trocar arquivos é obrigatório para recalcular versão. Controle remoto LAN continua etapa 4, pendente.

Validação: build sem avisos/erros, 101 verificações HTTP no executável publicado. Edge real comprovou reload/navegação offline com processo desligado, recuperação após reinício, oito entradas estáticas, atualização aguardando escolha, formulário preservado ao cancelar, ativação explícita, recusa 409, outra janela preservada e remoção do cache anterior. Script reproduzível scripts/Test-PwaLifecycle.cjs (requer Playwright no PC de desenvolvimento, configurável por C4K_PLAYWRIGHT_MODULE; executar após publish em artifacts/pwa-stage3). Fixtures em artifacts/pwa-sw-test-1797623645502. Nenhuma mutação em dados reais.

Publicação autorizada pela continuidade da sessão: backup app/dados em artifacts/pwa-stage3-backup-20261218-165432, executável atualizado e reiniciado pelo launcher. Worker responde com scope e versão corretos; manifesto Stremio comparado antes/depois e preservado.

Referências consultadas: https://developer.mozilla.org/en-US/docs/Web/API/Service_Worker_API/Using_Service_Workers e https://web.dev/articles/service-worker-lifecycle
