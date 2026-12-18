# PWA etapa 4 — painel móvel na LAN

Implementação inline GSD quick. O plano de dezembro em docs/FRONTEND-MOBILE-PWA-PLAN.md é referência; preservar remoção anterior de HTTPS no Stremio e não reutilizar tls.json/CA antiga.

1. Listener administrativo HTTPS separado, opt-in via mobile-tls.json, bind no IPv4 privado configurado, portas distintas e validação Host/origem. HTTP addon e admin loopback preservados.
2. CA própria para painel móvel e certificado de servidor no Windows CurrentUser, chave não exportável, SAN correto, validade e orientação de renovação. Exportar só CA pública. Firewall somente Private/LocalSubnet se permitido. Nenhum domínio/túnel/encaminhamento público.
3. Pareamento local gera código 8 dígitos, único, 5 minutos, máximo 5 falhas; sessão aleatória em cookie Secure/HttpOnly/SameSite Strict, 30 dias, persistida somente por hash. CSRF por sessão e origem exata; rejeitar HTTP/header isolado. Revogação individual/todas somente PC e logout próprio no celular.
4. Shell/manifest/SW públicos no listener HTTPS; APIs privadas. Página de pareamento sem código/token em URL, storage ou logs. Cliente redireciona em 401 e limpa contexto. Dados não entram no cache. Mostrar dispositivos e instruções no PC.
5. Testar autenticação, replay/expiração, CSRF/Origin/Host, sessão persistente/revogação, TLS normal sem ignorar erros, PWA worker e migrações existentes. Publicar com backup, configurar origem LAN e validar localmente. Confiança/instalação em telefone real depende de UAT e não será declarada comprovada sem evidência.
