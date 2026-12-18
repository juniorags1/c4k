---
status: complete
---
# PWA etapa 4 — HTTPS e sessões na LAN

Implementação e publicação concluídas; UAT em Android físico permanece pendente. Usuário confirmou Android; pedido de resultado do teste foi enviado durante a execução.

## Entrega

- Listener HTTPS administrativo opt-in, configurado em mobile-tls.json, bind no IPv4 privado e porta própria 48243. Host, IP remoto e Origin validados; HTTP addon 48240 e admin loopback 48241 preservados. Não reativados tls.json nem CA antiga do Stremio.
- Setup idempotente cria CA móvel exclusiva e servidor com SAN IP, chave Windows CurrentUser não exportável, validade de um ano e renovação quando faltam menos de 30 dias. Apenas CA DER pública é exportada. Confiança do PC por certutil CurrentUser/Root quando solicitada. No Android, instalação manual de CA continua necessária.
- Código aleatório de oito dígitos, uso único, cinco minutos, até cinco erros; limite global de dez resgates/minuto. Convites só pelo PC. Sessões persistentes de 30 dias, cookie __Host Secure/HttpOnly/SameSite Strict; hash do token persistido, CSRF individual e origem exata para mutações. Até 16 sessões ativas. Revogação individual/todas pelo PC e logout próprio pelo celular. Sem tokens em URLs/localStorage.
- Shell e assets públicos sem dados dinâmicos no listener móvel. API exige sessão real; header constante sozinho não autentica. 401 redireciona para página de pareamento. CSP com hashes dos scripts inline, proteção de enquadramento e no-referrer. CA pública disponível para bootstrap sem expor chave privada. SW armazena nove recursos estáticos, sem sessões, respostas privadas, comandos ou vídeos.
- Configurações no PC mostram origem, CA, SHA256, validade, convite e dispositivos. Links loopback Stremio ficam ocultos no celular. docs/MOBILE-ACCESS.md cobre Android, renovação, mudança de IP, desligamento, backups e testes.

## Verificação

- Build/publish Release self-contained win-x64 aprovado.
- 97 testes de lógica, incluindo expiração com relógio controlado, replay, tentativas, concorrência, CSRF, hash em disco, persistência e revogação.
- 105 contratos HTTP no executável publicado; preservados isolamento do addon, Host/Origin, rotas e PWA.
- 27 verificações em scripts/Test-MobileAccess.cjs com Edge real, cadeia e hostname verificados: contexto seguro, pareamento, cookie, proteção CSRF/Origin/Host, gestão exclusiva PC, cadastro/exclusão física de fixture via sessão, reinício, revogação, logout, cache sem dados e responsividade. qBittorrent simulado e diretório isolado. Certificados temporários removidos.
- scripts/Test-PwaLifecycle.cjs aprovado com nove entradas estáticas: abertura/navegação sem servidor, recuperação, atualização aguardando escolha, confirmação de formulário, outra janela preservada, 409 para interface antiga e limpeza de cache anterior.
- Produção verificada por HTTPS normal no Windows e Edge 159.0.4402.55; API responde 401 sem sessão e UI local apresenta configuração móvel em viewport 390px. Isso não comprova Wi-Fi, confiança TLS ou instalação standalone no Android físico.

## Publicação

Backup de executável e dados: artifacts/pwa-stage4-backup-20261218-171450. Diretório artifacts/win-x64 atualizado e servidor reiniciado pelo launcher. Manifesto Stremio e IDs de biblioteca comparados antes/depois e preservados; nenhuma mídia real manipulada nos testes.

CA nova preparada para painel em https://192.168.68.52:48243/admin/. Regra adicional de firewall não pôde ser criada sem elevação. Regras existentes do executável artifacts/win-x64/C4K.App.exe permitem entrada somente no perfil Private; Ethernet está Private. Não foram ampliadas regras nem alterado roteador. Acesso vindo de outro aparelho ainda depende de UAT/rede.

Pendente: usuário instalar CA pública, abrir URL sem aviso, parear e instalar/reabrir no Chrome Android; registrar modelo/Android/Chrome e comprovar biblioteca, reconexão e revogação. Documentação em docs/MOBILE-ACCESS.md. Ausência de acesso ou aviso TLS deve ser investigada sem desabilitar a validação de certificados.
