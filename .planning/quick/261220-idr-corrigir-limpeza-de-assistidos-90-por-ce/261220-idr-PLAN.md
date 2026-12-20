# Corre??o de limpeza de assistidos

1. Persistir conclus?o >=90% em pause/stop, watched/unwatched e recuperar hist?rico uma vez, com prazo novo de 72h.
2. Confirmar fim da temporada por metadados e agendar grupo; unwatched cancela temporada. Migrar agendamentos antigos de epis?dios.
3. Validar exclus?o em grupo antes de muta??es, recuperar v?nculos C4K pelo caminho, confirmar tarefas externas e preservar outros itens.
4. Reconciliar ?rf?os, atualizar painel com pr?via de exclus?o e testar fixtures/HTTP.
5. Publicar e reiniciar aplica??o ap?s backup SQLite; verificar recupera??o real sem apagar m?dia manualmente.

Execu??o inline conforme restri??o de subagentes. Opera??es f?sicas s? pelo fluxo expl?cito do painel ou prazo autom?tico.
