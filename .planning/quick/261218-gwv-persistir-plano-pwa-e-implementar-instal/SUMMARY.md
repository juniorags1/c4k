---
status: complete
---
# Etapa 1 — PWA local no PC

Implementados manifesto independente do addon, identidade /admin/, janela standalone, ícones PNG 192/512 e integração nas páginas de automação e biblioteca. Scope / mantém /list na janela. Recursos /admin/pwa continuam restritos ao loopback e porta administrativa. Botão usa beforeinstallprompt quando disponível; orientação pelo menu permanece acessível.

Plano das quatro etapas: PLAN.md neste diretório. Etapas 2–4 pendentes. Sem service worker nesta etapa.

Validação: dotnet build src/C4K.App -c Release sem avisos/erros; scripts/Smoke-Test.ps1 passou 92 verificações HTTP, incluindo MIME, identidade, ícones, integração e recusa dos recursos pela porta LAN. Corrigido BOM do JSON durante validação.

Limitação: instalação/reabertura manual em Edge/Chrome ainda pendente. Não foi publicado nem reiniciado o servidor de uso; implementação validada em processo isolado com dados de teste. Para usar, publicar esta versão pelo fluxo habitual e abrir http://localhost:48241/admin/ (porta padrão).

## Publicação autorizada em 2026-12-18

Versão self-contained win-x64 publicada em artifacts/pwa-release e aprovada em 92 verificações HTTP no executável publicado. Servidor encerrado pelo launcher; backup do aplicativo e dados em artifacts/pwa-backup-20261218-145904; arquivos atualizados em artifacts/win-x64 e servidor reiniciado. Health, manifesto PWA standalone, JS e ícones responderam corretamente em produção. URL do manifesto Stremio comparada antes/depois e preservada. Instalação/reabertura no navegador permanece validação manual pendente.
