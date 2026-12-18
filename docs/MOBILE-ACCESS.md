# C4K no Android pela rede doméstica

O painel móvel usa HTTPS e autenticação em uma porta separada. O addon Stremio continua em HTTP na porta 48240, com os mesmos links. A administração local permanece em `http://127.0.0.1:48241/admin/`. Nenhuma porta do roteador deve ser encaminhada para a internet.

## Preparar o PC

Com a versão atual publicada, execute na mesma conta Windows que inicia o C4K:

```powershell
powershell -NoProfile -File scripts/Enable-MobileAccess.ps1 -Address IP-PRIVADO-DO-PC -TrustCurrentUser -OpenFirewall
```

O script cria uma CA própria para o painel e um certificado de servidor com SAN do IP, usando chaves privadas não exportáveis no repositório Windows CurrentUser/My. Exporta somente a CA pública para `%LOCALAPPDATA%\C4K\certificates\C4K-Mobile-Root-CA.crt` e salva referências em `mobile-tls.json`. A porta padrão é 48243. Não usa `tls.json` nem certificados antigos do Stremio.

`-TrustCurrentUser` instala a CA pública no repositório de confiança da conta Windows, para permitir teste local sem ignorar validação TLS. `-OpenFirewall` tenta criar uma regra restrita a Private/LocalSubnet; pode exigir execução elevada na mesma conta. Uma regra existente que permita o executável na rede privada também pode atender. Confira as regras efetivas; uma regra mais ampla não é restringida por outra mais específica.

Reinicie o C4K e abra **Configurações → Celulares e acesso HTTPS** no painel do PC. Reserve o IP do PC no DHCP do roteador para manter a origem estável.

## Conectar o Android

1. No celular, na mesma rede do PC, baixe o certificado público pelo endereço mostrado no painel. A primeira transferência pode usar HTTP; confira a impressão digital SHA-256 com o painel do PC antes de confiar. O arquivo público também pode ser transferido do PC por um canal de sua escolha. Nunca copie chaves privadas, PFX ou arquivos de sessão para o celular.
2. Nas configurações de segurança do Android, procure **Instalar certificado CA**. Os nomes variam por fabricante; escolha CA, não certificado de usuário VPN/aplicativo. O Android pode exigir desbloqueio e avisar que a CA passará a ser confiável. Se não conseguir conferir o arquivo ou sua origem, não o instale.
3. Abra no Chrome a URL HTTPS mostrada no PC. Ela deve abrir **sem aviso de certificado**. Não use “prosseguir mesmo assim” como solução para a PWA.
4. No PC, clique em **Gerar código para celular**. Digite os oito dígitos e um nome para o aparelho na página de pareamento. O código vale por cinco minutos, é de uso único e bloqueia após cinco erros. O resgate é feito por POST; código e sessão não são colocados na URL.
5. Com a biblioteca acessível, use o menu do Chrome para **Instalar aplicativo** ou **Adicionar à tela inicial**, conforme a versão. Abra pelo ícone e confirme o modo de aplicativo.

Confira no teste real: modelo/versão do Android, versão do Chrome, ausência de aviso TLS, abertura standalone, consulta à biblioteca, reconexão após reinício do PC e revogação pelo PC. Simulação no Edge não substitui essa prova no aparelho.

## Sessões, cache e encerramento

Cada dispositivo recebe cookie `Secure`, `HttpOnly`, `SameSite=Strict` com validade absoluta de 30 dias. O servidor persiste somente o hash do token de acesso, junto de identificador, nome, datas e token CSRF da sessão em `mobile-sessions.json`. As mutações exigem origem HTTPS exata, header administrativo e CSRF por sessão. Sessões não usam tokens do addon nem senha qBittorrent.

O PC lista os dispositivos autorizados e permite revogar um ou todos. Revogar todos também invalida o convite vigente. No celular, **Sair deste celular** revoga a própria sessão e remove o cookie. Uma sessão revogada recebe 401 na próxima consulta e volta à tela de pareamento; dados de uma tela já aberta não podem ser apagados remotamente enquanto o celular estiver sem rede.

O service worker guarda somente arquivos estáticos da interface. APIs, códigos, cookies, respostas de sessão, comandos e vídeos ficam fora do cache. Sem conexão, a interface pode abrir, mas consultar dados e enviar ações exige o PC acessível. Nenhum comando é enfileirado para execução futura.

## Renovar, mudar IP ou desativar

- O certificado do servidor dura até um ano. Execute novamente o script antes de vencer; ele reutiliza a CA e renova o servidor quando faltam menos de 30 dias. Reinicie o C4K. A data aparece no painel.
- Se o IP mudar, execute o script com o IP novo e reinicie. O certificado será reemitido. Como a origem muda, instale a PWA na nova URL e faça o pareamento novamente. Revogue as sessões antigas pelo PC. A CA pode ser reutilizada enquanto válida.
- Para desativar, revogue todos os celulares, encerre o C4K, renomeie `mobile-tls.json` para `mobile-tls.disabled.json` e reinicie. O listener HTTPS deixará de existir; o painel local e o addon continuam disponíveis. Desative a regra de firewall criada para a porta móvel se ela não for mais usada.
- Para remover a confiança do Android, remova a CA **C4K Mobile Root CA** nas credenciais confiáveis do usuário. Ela é independente da CA antiga do Stremio.
- Faça backup dos dados com C4K parado. `mobile-tls.json` referencia chaves não exportáveis ligadas à conta Windows; copiar o JSON para outro PC não transfere as chaves. Em outra instalação, crie nova CA/certificado e refaça a confiança e o pareamento.

## Verificação de desenvolvimento

```powershell
dotnet run --project tests/C4K.LibraryTests -c Release
dotnet publish src/C4K.App -c Release -r win-x64 --self-contained true -o artifacts/pwa-stage4
powershell -NoProfile -File scripts/Smoke-Test.ps1 -Published -PublishedDirectory artifacts/pwa-stage4
node scripts/Test-MobileAccess.cjs
node scripts/Test-PwaLifecycle.cjs
```

Os testes de navegador precisam de Edge e Playwright no PC de desenvolvimento (`C4K_PLAYWRIGHT_MODULE` pode indicar o módulo). Não são requisitos de execução do C4K. O teste móvel usa dados isolados, certificado próprio, qBittorrent simulado e valida cadeia/hostname; remove seus certificados ao terminar. Não altera mídia real.

Referências: [Kestrel HTTPS](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0), [certificados no Android](https://support.google.com/pixelphone/answer/2844832), [instalação PWA](https://developer.mozilla.org/en-US/docs/Web/Progressive_web_apps/Guides/Making_PWAs_installable).
