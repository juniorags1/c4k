# Plano PWA C4K

Autorizado em 2026-12-18. Backend .NET e Stremio continuam responsáveis por downloads e reprodução.

1. PWA no PC: manifesto próprio, ícones 192/512, identidade estável, janela standalone, orientação e botão quando o navegador permitir. Acesso em localhost; sem service worker nesta etapa.
2. Interface responsiva: biblioteca, downloads, configurações, navegação e estados de conexão/ações.
3. Cache e atualização: service worker apenas para interface, indisponibilidade explícita, atualização controlada. Não armazenar APIs administrativas, comandos ou vídeos.
4. Celular na LAN: HTTPS confiável, pareamento, autenticação e revogação de sessões antes de expor administração. Validar em dispositivo real.

## Execução atual: etapa 1

- Manter administração restrita ao loopback e manifesto Stremio independente.
- Adicionar manifesto PWA e ícones servidos exclusivamente na origem administrativa.
- Integrar ambas as páginas e orientar instalação no Edge/Chrome.
- Verificar build, contratos HTTP, manifesto, imagens e bloqueio via porta LAN.
- Instalação e reabertura visual devem ser registradas separadamente se não houver navegador automatizável.
