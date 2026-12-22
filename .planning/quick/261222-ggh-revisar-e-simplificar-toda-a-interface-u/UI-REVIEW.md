# Revisão UI/UX

## Problemas encontrados

- A fila vinha depois do formulário manual, apesar da automação ser o fluxo principal.
- Regras de limpeza e eventos técnicos competiam com as tarefas do dia a dia.
- Informações de instalação apareciam em todas as páginas antes do conteúdo.
- Cada página mantinha estilos próprios, com pouca diferenciação entre ações primárias, secundárias e destrutivas.
- A biblioteca expunha exclusão de temporada com o mesmo destaque da exclusão individual.

## Implementação

- Fila em primeiro plano, contagem de pendências e estado da automação; solicitação manual recolhida.
- Próximos episódios e limpeza em painéis expansíveis; diagnóstico nas configurações.
- Configurações agrupadas por Stremio, downloads, armazenamento e acesso móvel.
- Biblioteca com resumo compacto, busca, cadastro local recolhido e ações de temporada em Mais ações.
- CSS compartilhado: espaçamento, tipografia, contraste, estados de foco e botões consistentes.
- Pareamento com instruções curtas; links de PC ocultos no celular.
- Atalho de teclado para o conteúdo sem alterar a rota ativa.

## Evidências e limites

Edge headless com respostas simuladas: Downloads, Configurações e Biblioteca em 1280, 390 e 320 px; pareamento em 320 px. Sem erros JavaScript ou transbordamento horizontal. Verificados expansão do formulário, navegação, fila com falha, repetir/cancelar e foco no conteúdo. Capturas em artifacts/ui-review/.
Build Release sem avisos; 111 verificações HTTP e 112 verificações da biblioteca passaram. Smoke atualizado para identificar a biblioteca pelo elemento estável, sem depender do título antigo.
A primeira execução HTTP falhou na limpeza aos 90%; após build atualizado, a suíte passou. Não foram alteradas regras do backend.
Não houve publicação nem teste físico no Android/TV. Avaliação visual realizada com fixtures, sem fontes reais ou credenciais.
