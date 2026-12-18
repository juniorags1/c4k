---
status: complete
---
# PWA etapa 2 — interface e estados

Navegação Downloads / Biblioteca / Configurações com links, hash e aria-current. CSS compartilhado com layout 360px, botões de toque e foco visível. Configurações retiradas da tela de downloads; ajuda de instalação recolhível. Indicador de conexão com última leitura válida e recuperação manual; timeout de 12s apenas em GET. Mutações nunca repetidas automaticamente, falha de transporte pede conferir o resultado. Formulários bloqueiam duplo envio e mostram Aguarde; downloads têm porcentagem, listas vazias têm mensagens e cópia de link tem feedback.

Etapa 1: usuário confirmou instalação funcionando em 2026-12-18. Etapas 3 (cache) e 4 (acesso LAN autenticado) seguem pendentes.

Validação: build Release sem avisos/erros; 96 contratos HTTP no executável self-contained, incluindo novos recursos pela porta admin e bloqueio pela LAN. Edge real headless validou três telas em 360/768/1280px, ausência de overflow horizontal, erro de conexão e recuperação por Tentar novamente sem erros JS. Capturas e script reproduzível local em artifacts/pwa-ui-test-1797621142773 e artifacts/test-pwa-ui.cjs. Captura mobile inspecionada visualmente. Sem mutações nos dados de uso durante teste visual; testes HTTP usam fixture isolada.

Publicação: backup app/dados em artifacts/pwa-stage2-backup-20261218-161300; artifacts/win-x64 atualizado e reiniciado pelo launcher. Status e recursos app.js/app.css responderam; manifesto Stremio comparado antes/depois e preservado. Reabrir/atualizar a PWA para carregar a interface nova. Layout mobile validado por viewport no PC, não por aparelho físico.
