---
status: verified
trigger: episódio baixado ausente na biblioteca; corrigir e publicar
created: 2026-12-11
---

## Symptoms
Andor T02E09 ausente; tarefa Downloading com Progress=1, sem erro.

## Evidence
qBittorrent informa uploading, amount_left=0, arquivo índice 8 completo e tamanho 2224097089.
Arquivo real em D:\media\done tem 2223939263 bytes. Worker retorna silenciosamente na divergência.

## Current Focus
hypothesis: arquivo truncado com conclusão obsoleta no qBittorrent impede registro; falta recuperação e diagnóstico.
next_action: recuperação real depende da conclusão do download no qBittorrent.

## Resolution
Worker solicita recheck uma vez ao detectar arquivo ausente ou tamanho divergente com conclusão declarada. Mantém diagnóstico até recuperação e só registra mídia completa. Versão 0.3.1 publicada self-contained e servidor reiniciado com backup SQLite prévio.

## Verification
Regressão reproduzida antes da correção. 84 verificações da biblioteca; 78 HTTP no fonte; 78 HTTP na publicação; restore locked e build Release sem avisos.
Servidor confirma health 0.3.1. Recheck real reduziu progresso de Andor T02E09 de 100% para 99,9498%, confirmando dados faltantes; também detectou T02E10 incompleto. Aguardando conclusão remota para registro real. Não comprovada reprodução na TV.
