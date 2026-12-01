# Plano de frontend mobile e PWA Android — C4K

Data: 01/12/2026. Status: proposta para implementação. Escopo: administração e biblioteca. Método: análise estática do código e consulta a documentação oficial; sem inspeção visual em navegador ou validação em Android nesta análise.

## 1. Direção recomendada

Transformar o painel em um aplicativo web que prioriza o celular, com três destinos: Downloads, Biblioteca e Ajustes. Manter ASP.NET Core, HTML, CSS e JavaScript modular; não há necessidade demonstrada de React, SPA complexa ou ferramenta de build para estas telas. Servir os assets junto do executável self-contained.

A PWA gerencia o PC: a instalação no Android não transfere downloads, arquivos ou processamento para o telefone. Downloads e limpeza continuam no backend mesmo com a PWA fechada. O PC precisa estar ligado e acessível pela rede doméstica.

O primeiro incremento deve provar no Android o caminho completo HTTPS confiável → pareamento → abertura standalone → consulta autenticada à biblioteca. Layout responsivo pode ser entregue independentemente, mas a promessa de instalação simples depende dessa prova de transporte.

## 2. Diagnóstico do código atual

| Evidência | Diagnóstico | Consequência para o plano |
|---|---|---|
| `src/C4K.App/LibraryPanel.html` | Uma página reúne configuração qBittorrent, pastas, solicitação, fila, links Stremio, próximos episódios, limpeza e eventos | Separar configuração eventual das tarefas diárias; colocar fila primeiro |
| `LibraryPanel.html`, CSS inicial | Viewport correto, flex com quebra e campos de 16px; sem regra específica de tela pequena | Existe uma base aproveitável; revisar espaçamento, navegação, largura mínima e ações por toque |
| `src/C4K.App/LibraryList.html`, CSS | Cards, busca, tipo, ordenação e breakpoint de 500px já existem | Evoluir a tela preservando estes fluxos; não tratar como uma biblioteca a construir do zero |
| Ambas as páginas | CSS, cliente HTTP, criação de DOM e mensagens duplicados e inline | Extrair assets compartilhados e módulos de página antes da expansão |
| `Program.cs:40–44` | Addon atende qualquer IP em 48240; admin apenas loopback em 48241 por padrão | O celular não consegue acessar o painel atual |
| `Program.cs:53–79` | Middleware exige porta administrativa, IP loopback, Host local; API usa `X-C4K-Admin: 1` e origem HTTP local | Abrir o listener não basta. Header constante não autentica um telefone; criar sessão e política de origem próprias |
| `Program.cs:95–118` | HTML servido por `Results.Content`; status agrega configuração, URLs privadas, mídia, histórico e downloads | Criar entrega explícita de assets e respostas menores para telas; não publicar todo status sem sessão |
| `Program.cs:60` | `Cache-Control: no-store` global | Definir políticas por recurso para shell/manifest/SW sem relaxar a API administrativa |
| `LibraryPanel.html:32–39` | Polling a cada 3s reconstrói cards completos | Evitar perda de foco e trabalho em segundo plano; atualizar por ID e pausar polling quando oculto |
| `LibraryList.html:20–25` | Polling a cada 8s busca a coleção inteira; busca/ordem no cliente; render recria a lista | Preservar contexto/foco e medir volume; limitar DOM antes de introduzir paginação de API |
| `LibraryList.html:24` | Cadastro sem IMDb usa `crypto.randomUUID()` | Exige atenção a contexto seguro; gerar ID no servidor como fallback para o modo web sem recurso disponível |
| `LibraryList.html`, form `local` | Cadastro exige caminho Windows digitado | O seletor de arquivos Android não fornece caminho do PC; manter entrada avançada ou adicionar listagem restrita do servidor em etapa opcional |
| `C4K.App.csproj` | Dois HTML copiados para output/publish; não há manifest PWA, SW ou conjunto de ícones | Incluir todos os novos assets na publicação e validar sem diretório fonte |
| `scripts/Smoke-Test.ps1:63–69` | Testes garantem isolamento LAN/admin, header e Host/Origin | Manter esses contratos no HTTP existente e acrescentar uma fronteira autenticada para o novo acesso móvel |

Pontos a preservar: labels existentes, criação de texto com `textContent`, senha qBittorrent não devolvida ao browser, capas lazy, API de biblioteca separada, confirmação de exclusão, bloqueios de arquivo e mídia completa no backend. Não prometer pausar/cancelar qualquer download: hoje o cancelamento administrativo se aplica somente a tarefas com falha.

## 3. Transporte: decisão que condiciona a PWA

Para a experiência PWA prevista, usar HTTPS confiável no Android. A exceção de desenvolvimento `localhost` corresponde ao próprio telefone, não ao PC da rede. Um endereço `http://192.168.x.x` não satisfaz esse caminho. Adicionar um atalho pelo navegador não comprova os recursos PWA desejados. [MDN: instalação](https://developer.mozilla.org/en-US/docs/Web/Progressive_web_apps/Guides/Making_PWAs_installable).

O histórico em `.planning/quick/20261116-https-local/` e `20261116-remover-https/` registra criação e posterior remoção de HTTPS por solicitação do usuário, após dificuldade na TV. A proposta é um acesso HTTPS separado para administração móvel; não reativar automaticamente certificados antigos ou alterar os URLs Stremio.

| Opção | Instalação no Android | Dependências e limitações | Papel proposto |
|---|---|---|---|
| Certificado público para hostname que resolve ao PC na LAN | Sem instalação manual de CA, se DNS e cadeia funcionarem | Domínio/hostname controlado, emissão e renovação; DNS local/split DNS ou solução equivalente; conferir proteção de DNS rebinding do roteador | Melhor experiência final se o usuário aceitar e tiver esses recursos; provar emissão sem abrir portas públicas, por exemplo DNS-01 |
| CA privada da instalação, confiada manualmente no Android | Exige uma etapa extra nas configurações do telefone | CA, emissão, SAN, renovação e orientação variam por aparelho; confiança precisa ser provada no Chrome/PWA | Primeiro experimento compatível com o histórico de operação sem domínio/túnel; não chamar de instalação em um toque |
| Certificado autoassinado sem confiança ou HTTP LAN | Pode gerar aviso ou apenas atalho | Não comprova o contexto seguro e a experiência requerida | Não aprovar como solução PWA; web responsiva continua sendo uma entrega separada |

Recomendação: fazer a prova com CA privada para medir a fricção real antes de investir na PWA completa. Se instalar CA inviabilizar “fácil instalação”, resolver a opção de hostname/certificado público antes de avançar. A preferência histórica por ausência de domínio/túnel não deve ser reinterpretada como autorização para contratar serviço ou publicar administração na internet.

Adotar uma origem estável para UI e API, por exemplo `https://<host-lan>:<porta-mobile>`, definida na prova. Não reservar 48242 automaticamente: verificar conflito e configuração. Hostname estável é preferível; com IP no SAN, mudança de IP exige reserva DHCP ou reemissão/repareamento documentado. `manifest.id` não elimina o vínculo da instalação com a origem.

Evitar um frontend hospedado na internet que chame a API HTTP do PC: isso acrescenta CORS, permissões de rede local e diferenças de navegador. A origem única local reduz essa complexidade. Mesmo assim, registrar navegador/build e verificar eventuais permissões de rede local no dispositivo alvo. [Chrome: acesso à rede local](https://developer.chrome.com/docs/modern-web-guidance/guides/security/local-network-access).

## 4. Fronteira administrativa móvel

Arquitetura proposta:

```mermaid
flowchart LR
    PC[Painel no PC / HTTP loopback] --> LOCAL[Admin local existente]
    PHONE[PWA Android] -->|HTTPS na LAN + sessão| MOBILE[Entrada administrativa móvel]
    MOBILE --> API[Serviços e contratos administrativos]
    LOCAL --> API
    API --> STATE[SQLite / configuração / worker]
    TV[Stremio na TV] -->|HTTP + tokens existentes| ADDON[Addon e mídia]
    ADDON --> STATE
```

- Mobile desativado por padrão até habilitação no PC. Não expor administração na porta HTTP do addon.
- No PC, gerar convite temporário e de uso único. Exibir QR da URL HTTPS e alternativa digitável; QR contém apenas convite de pareamento, nunca senha qBittorrent ou tokens Stremio. Usuário resolve confiança TLS antes de resgatar o convite.
- Resgatar convite por POST, limitar tentativas e expiração; remover o código da URL imediatamente, não registrar em logs e aplicar `Referrer-Policy: no-referrer`. Preferir fragmento para o código e não propagar para subrecursos.
- Emitir cookie de sessão `Secure`, `HttpOnly`, `SameSite=Strict`, escopo controlado e expiração definida. Persistir chaves de proteção ASP.NET Core no PC e sessões/dispositivos revogáveis; não guardar bearer token no localStorage.
- Proposta inicial: convite de 5 minutos e sessão persistente de até 30 dias, com revogação pelo PC. São parâmetros revisáveis na implementação, não comportamento já existente.
- Validar Host contra a origem configurada; exigir Origin válido e antiforgery nas mutações móveis. Header constante atual não substitui esses controles. Não habilitar CORS `*` no admin.
- Não reutilizar `AddonToken`/`MediaToken` para login. Rotacionar links do addon não deve desconectar celulares, e revogar celular não deve afetar a TV.
- Middleware deve classificar listener, origem e recurso antes de servir estáticos. Manifest, ícones e shell podem ser públicos somente no listener móvel habilitado; APIs e dados continuam autenticados. SW e assets nunca ficam acessíveis pela porta addon por acidente.
- Autorizar firewall só para rede privada/doméstica conforme distribuição. Não exigir port forwarding, qBittorrent na LAN ou credenciais no Android: o backend continua acessando qBittorrent por loopback.
- Não embutir tokens privados ou configuração dentro do HTML cacheável. Aplicar CSP adequada aos módulos externos e restringir enquadramento do admin; permitir capas conforme os hosts efetivamente usados.

## 5. Experiência proposta

### Navegação e layout comum

No celular, navegação inferior com texto e ícone: Downloads, Biblioteca, Ajustes. Cabeçalho com C4K, estado de conexão e ação contextual. No desktop, navegação superior e conteúdo com largura limitada; não esticar formulários por toda a tela.

Usar layout fluido; breakpoints iniciais em 600px e 960px, ajustados pelo conteúdo. Validar desde 320px sem rolagem horizontal, inclusive nomes, magnets, URLs e caminhos extensos. Espaçamento de 16px no celular, alvos de toque de pelo menos 48×48px como meta de produto, fonte de campos ≥16px, `min-width:0` em colunas e quebra de texto longo.

Tratar `safe-area-inset-bottom`, teclado virtual e altura dinâmica (`dvh` com fallback). Barra inferior e ações fixas não podem esconder campo focado ou mensagem. Respeitar redução de movimento, contraste AA, foco visível e zoom de 200%.

### Downloads — entrada `/admin/`

1. Resumo curto: conexão ao servidor, automação ativa/inativa e quantidade de tarefas ativas/com falha.
2. Fila ativa com título, episódio, estado, progresso em texto e barra acessível, erro recuperável e ações já suportadas.
3. Ação “Adicionar” abre formulário em página ou painel adequado ao teclado. Filme/série e IMDb primeiro; magnet/índice em opções avançadas. Evitar exigir magnet para o fluxo do provedor.
4. Próximos episódios e limpeza prevista aparecem em blocos secundários; eventos detalhados vão para Ajustes → Diagnóstico.
5. Mostrar hora da última atualização e estado “Sem conexão com o PC”. Não afirmar que o PC está desligado apenas porque fetch falhou.

### Biblioteca — entrada `/list`

- Busca visível; filtros e ordenação compactos com rótulos; mostrar contagem e espaço ocupado. O total atual soma arquivos cadastrados, não espaço livre do volume: rotular corretamente.
- Cards com capa, título, episódio, tamanho e disponibilidade. Caminho completo e ações avançadas em detalhes; manter layout compacto para séries extensas, com agrupamento por série/temporada como evolução após medir necessidade.
- “Apagar vídeo” em ação secundária; confirmação acessível com título, episódio, arquivo e efeito físico. Foco retorna ao item seguinte ou ao cabeçalho da lista após sucesso.
- Bloquear reenvio enquanto exclui; conflito 409 explica bloqueio sem retirar o item. Nenhuma exclusão otimista ou promessa de desfazer após apagar arquivo.
- Manter busca, tipo, ordem e posição ao navegar/atualizar. Preferir query string para filtros sem dados sensíveis.
- Cadastro de completo permanece disponível em área avançada: explicar “arquivo no PC”, não upload do telefone. Melhorar labels e teclado; não adicionar cópia/importação externa inadvertidamente.
- Inicialmente renderizar em lotes, por exemplo 50 itens com “Carregar mais”, mantendo busca sobre a coleção carregada integralmente. Se a medição exigir paginação no servidor, busca/ordem/contagem passam a ser globais na API, com desempate estável por ID.

### Ajustes — nova entrada `/admin/settings`

Grupos: Automação e provedor; qBittorrent; Armazenamento; Conectar Stremio; Dispositivos e instalação; Diagnóstico. Alterações perigosas e caminhos do PC ficam secundários, com suas mensagens e validações atuais.

Não preencher novamente campos que o usuário já alterou. Usar estado de formulário por seção e aviso de alterações não salvas. Senha vazia continua significando manter a salva, com limpeza do campo após sucesso.

Separar claramente “Instalar C4K neste celular” de “Conectar Stremio”. Links PC/TV existentes continuam identificados; links para abrir Stremio no telefone usam endereço LAN, nunca `127.0.0.1` do PC. Exibir conteúdo privado apenas após ação consciente de revelar/copiar.

## 6. Organização técnica

Estrutura proposta, ajustável sem migração de dados de mídia:

```text
src/C4K.App/
  LibraryPanel.html                 # downloads; rota existente
  LibraryList.html                  # biblioteca; rota existente
  AdminSettings.html                # ajustes
  WebAssets/
    css/app.css
    js/api.js                       # fetch, timeout, sessão e erro
    js/ui.js                        # mensagens, diálogo, foco
    js/navigation.js
    js/downloads.js
    js/library.js
    js/settings.js
    js/pwa.js
    icons/                          # PNG 192, 512 e maskable
    manifest.webmanifest
    offline.html
    sw.js
  Web/                              # extrações pequenas do Program.cs
    AdminWebEndpoints.cs
    MobileAccess.cs
    MobilePairing.cs
```

Mapear assets explicitamente ou usar static files com diretório/política limitados. Configurar cópia para output/publish sem duplicação de itens do SDK. Não servir dataDir, certificados, chaves ou raízes de mídia como pasta estática.

Não é necessário reescrever o worker/repository para este escopo. Extrair do `Program.cs` somente o necessário para segurança móvel e entrega web; compartilhar serviços administrativos entre os listeners sem encaminhamento HTTP interno.

Cliente HTTP: AbortController com timeout, mensagens por tipo de falha, tratamento de 401/403/sessão expirada. Consultas GET podem repetir com backoff limitado; POST/DELETE não são repetidos automaticamente após perda de resposta. Após resultado incerto, reconciliar com o servidor e orientar o usuário.

Atualização: manter polling simples inicialmente, só na tela visível, sem requests sobrepostos; iniciar em 5s para fila ativa e 15–30s para telas estáveis, com backoff até 60s em falha e retomada imediata em `visibilitychange`/reconexão. Intervalos são metas iniciais a medir. Atualizar DOM por identidade para manter foco e formulários. Não introduzir WebSocket/SSE antes de justificar por medição.

Reutilizar `/admin/api/library` inicialmente. Dividir projeções pesadas de `/admin/api/status` para downloads/resumo, ajustes e diagnóstico quando necessário; limitar histórico no servidor. Compatibilidade do status antigo é preservada até migrar consumidores/testes. Respostas móveis não devem trazer payloads brutos do provedor, credenciais ou URLs privadas desnecessárias.

## 7. Contrato PWA

- Manifest com `id` estável, `name: C4K`, `short_name`, `lang: pt-BR`, `start_url: /admin/`, `scope: /`, `display: standalone`, cores, ícones 192/512 e máscara apropriada. Validar conteúdo real e área segura dos ícones. `scope: /` refere-se à origem móvel separada, não ao listener addon.
- Servir `/sw.js` na raiz da origem móvel com MIME JavaScript, sem redirect para login, `Cache-Control: no-cache`; manifesto sem segredo e com política de revalidação. Assets versionados podem ter cache longo.
- Service worker intercepta somente GETs de navegação/arquivos do shell em allowlist. Não interceptar ou cachear `/admin/api/*`, pareamento, sessão, `/a/*`, aliases curtos do addon, `/m/*`, `/s/*`, Range, tokens ou requisições externas. Cache não deve funcionar como bypass de sessão.
- Offline inicial: shell e tela de indisponibilidade com “Tentar novamente”. Sem persistir biblioteca/configuração privada no dispositivo no MVP; preservar último resultado apenas em memória com indicação explícita de desatualizado. Mutações desabilitadas ao detectar falha e nunca enfileiradas para execução posterior.
- Capas externas continuam opcionais, com placeholder; não precachear catálogo de imagens ou mídias. A primeira instalação precisa de conectividade; offline é tolerância à queda, não independência do PC.
- Instalação: botão aparece quando houver evento de instalação disponível e gesto do usuário; fallback com instrução do menu do Chrome. Detectar modo standalone e ocultar convite quando instalado. Dispensa do convite não bloqueia uso web.
- Atualização: preparar cache versionado, manter worker novo aguardando e mostrar “Atualização disponível”. Aplicar após confirmação e fora de envio/formulário sujo; recarregar de forma controlada. Falha de instalação do novo shell mantém versão anterior. [web.dev: ciclo do SW](https://web.dev/articles/service-worker-lifecycle).
- Logout/revogação limpa estado de tela e eventuais caches privados futuros. Shell sem dados pode permanecer. Se houver migração de origem, tratar reinstalação e pareamento explicitamente.

## 8. Sequência de implementação

Cada entrega termina com evidência reproduzível antes de iniciar a seguinte. Esforço abaixo é relativo, não promessa de prazo.

| Entrega | Dependência / esforço | Trabalho e arquivos principais | Aceite para concluir |
|---|---|---|---|
| E0 — prova vertical Android | Nenhuma; médio, maior incerteza | `Program.cs`, módulos `Mobile*`, certificado configurável, sessão mínima, página/projeção autenticada de biblioteca, manifest/SW mínimos, documentação do experimento | Android real confia no TLS sem ignorar erro, pareia, instala e abre standalone, consulta biblioteca após reinício do PC; HTTP Stremio preservado. Registrar quantos passos exigiu e decidir CA vs hostname |
| E1 — base e navegação responsiva | E0 para modo móvel; pode começar no loopback; médio | Extrair CSS/JS das duas páginas, novo shell/navegação, rota de ajustes, publicação dos assets | 320–1440px sem overflow; navegação/Voltar funcionam; contratos atuais e publicação standalone aprovados |
| E2 — biblioteca completa no celular | E1; médio | `library.js`, `LibraryList.html`, componentes de filtro/diálogo e API atual | Buscar, filtrar, ordenar, carregar mais, cadastrar completo por caminho e excluir fixture com confirmação; foco/scroll preservados; 409 e arquivo ausente visíveis |
| E3 — downloads e ajustes | E1; médio | `downloads.js`, `settings.js`, `AdminSettings.html`, projeções de status | Solicitar manual/provedor, acompanhar fila, repetir/cancelar falha, configurar/testar qBittorrent, diretórios, rede, rotação de links e diagnóstico sem perder formulário |
| E4 — PWA pronta para uso | E2 + E3; médio | SW com allowlist, cache versionado, ícones finais, instalação/atualização, offline e dispositivos revogáveis | Instalar, fechar/abrir, deep link `/list`, perder/recuperar rede, expirar/revogar sessão, atualizar com formulário sujo e reiniciar PC sem repetir mutações |
| E5 — distribuição e aceite | E4; médio | scripts de publicação/início, orientação firewall/TLS/renovação, smoke e evidências Android | Build self-contained em pasta isolada; roteiro de instalação reproduzido por usuário; renovação TLS/origem estável e regressão Stremio verificadas |

E0 inclui apenas o mínimo de shell/PWA para provar o percurso real; E4 endurece e completa esses componentes. Não construir toda a identidade visual antes de resolver confiança TLS e estabilidade de endereço.

## 9. Validação planejada

### Automação isolada

- `dotnet build src/C4K.App/C4K.App.csproj` e publicação self-contained win-x64 conforme scripts existentes.
- `dotnet run --project tests/C4K.LibraryTests/C4K.LibraryTests.csproj` e `scripts/Smoke-Test.ps1`, usando seus diretórios/portas de teste; não operar a biblioteca real.
- Acrescentar contratos para listener móvel: recusa sem sessão, convite expirado/reutilizado, Host/Origin inválidos, CSRF, cookie, revogação, sessão após restart e distinção de tokens.
- Acrescentar contratos para assets e rotas diretas, MIME e cache, recusa de assets/admin na porta addon e preservação de Range/HEAD/416 e manifest antigo.
- Testes de navegador, por exemplo Playwright em ambiente de desenvolvimento: navegação 360/768/1280px, teclado/foco em confirmação, edição durante polling, sessão expirada e falha de rede. Tooling de teste não vira requisito de execução do usuário.
- Verificar CacheStorage/Network em navegador: nenhuma API, URL privada, resposta de sessão ou mídia no cache; SW não mascara 401/403 e não repete mutações.

### UAT em Android real

Registrar modelo do celular, Android, Chrome/build, URL/origem, modo de certificado, rede Wi-Fi e versão C4K. Emulação desktop não comprova instalação Android.

1. PC exibe orientação de confiança e QR; usuário abre, pareia e instala. Medir tempo, passos e dificuldade; meta de até 2 minutos após confiança/DNS já preparados, reportando separadamente o custo dessa preparação.
2. Abrir pelo ícone com visual standalone; navegar Downloads → Biblioteca → Ajustes e voltar sem perder filtros.
3. Testar retrato/paisagem, 320/360/412px, teclado aberto, TalkBack, zoom e alvos de toque.
4. Buscar entre 500 itens de fixture, com títulos longos, capas ausentes e episódios; meta inicial de resposta de filtro <200ms no aparelho alvo. Se falhar, medir antes de escolher paginação no servidor/virtualização.
5. Biblioteca utilizável em até 3s na LAN medida, com shell próprio comprimido ≤200KB como orçamento inicial, excluindo capas. Não prometer isso em qualquer rede.
6. Excluir somente fixture autorizada; testar bloqueio por uso/compartilhamento, falha de resposta e atualização concorrente por outro celular. Nada desaparece antes da confirmação do servidor.
7. Desconectar Wi-Fi/PC, abrir shell já instalado e verificar mensagem e bloqueio de ações. Retomar sem criar tarefa/exclusão duplicada.
8. Colocar app em segundo plano e retornar; verificar suspensão do polling e reconciliação imediata. Downloads continuam no PC.
9. Atualizar versão com formulário sujo e mais de uma aba; verificar aplicação controlada e recuperação após falha de precache.
10. Revogar aparelho no PC: próxima consulta/mutação móvel falha por sessão revogada, tela privada é limpa e TV continua funcionando.
11. Renovar certificado e reiniciar PC; testar IP alterado conforme solução E0. Não aceitar apenas a primeira instalação como prova de manutenção.
12. Confirmar addon e reprodução básica na TCL sem mudar os links existentes. Este UAT não substitui as pendências gerais de longa reprodução/eventos da TV.

## 10. Limites e decisões futuras

Decisão necessária antes de concluir E0: aceitar a etapa de CA no telefone ou adotar hostname com certificado público. Não há informação no código que permita garantir facilidade universal de instalação preservando HTTP LAN puro.

Ficam fora do primeiro escopo: player de vídeo no browser, download offline de filmes no celular, publicação em Play Store/APK, notificações push, acesso pela internet, múltiplos usuários/perfis, reescrita do backend e troca de banco. Busca pública por títulos, agrupamento avançado de séries, navegação de arquivos no servidor e paginação da API são evoluções condicionadas a necessidade medida.

A identidade visual final e os intervalos/limites propostos são revisáveis. A implementação deve conservar os dados, a senha protegida no PC, os tokens Stremio e as regras de disponibilidade/exclusão já existentes.

## Referências consultadas

- [MDN — Making PWAs installable](https://developer.mozilla.org/en-US/docs/Web/Progressive_web_apps/Guides/Making_PWAs_installable): HTTPS, manifesto e integração com instalação.
- [web.dev — The service worker lifecycle](https://web.dev/articles/service-worker-lifecycle): instalação, ativação e atualização sem interromper a versão em uso.
- [Chrome — Local Network Access](https://developer.chrome.com/docs/modern-web-guidance/guides/security/local-network-access): permissões e fronteiras de acesso à rede local.
- Código: `src/C4K.App/Program.cs`, `LibraryPanel.html`, `LibraryList.html`, `AppSettings.cs`, `C4K.App.csproj`; `scripts/Smoke-Test.ps1`, `scripts/Start-C4K.ps1` e testes existentes.
- Histórico: `.planning/STATE.md`, revisão `docs/ARCHITECTURE-AND-DESIGN-REVIEW.md`, quick tasks de HTTPS/remover HTTPS e separação de `/list`.
