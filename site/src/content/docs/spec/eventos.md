---
title: Eventos
description: A tabela dos eventos que os leitores produzem — de que linha cada um sai, os campos, e quais nenhuma gravação exercita.
---

Um leitor transforma cada linha em nenhum, um ou mais eventos tipados. Esta página é a referência
deles: o nome, a linha de que sai e os campos. **Os nomes são os do formato do resultado esperado**
(ver [Fixtures](../fixtures/#o-resultado-esperado)), em `snake_case`, e não os do stream: o `cwd` da
linha `system/init` é o `working_directory` do `session_started`. Uma lib em outra linguagem pode dar
outros nomes aos seus tipos, mas o resultado esperado que ela produz usa estes.

Regras que valem para todos:

- **O conjunto de campos é fixo.** Um campo sem valor vai `null`; ele não some.
- **Os valores repassados** (o `input` de um `tool_use` e de um `permission_requested`, as
  `suggestions`, o `tool_use_result` e o `response` de um `control_acknowledged`) vão como o `claude`
  mandou, com os nomes de chave dele.
- **Leitor ao vivo e leitor do arquivo.** "stdout" quer dizer o leitor das linhas do
  `claude -p`; "arquivo" quer dizer o leitor do arquivo da sessão (`.jsonl`). Alguns eventos saem
  dos dois. A coluna "Sai de" diz onde a linha aparece de fato: as linhas `system` de tarefa, de
  hook, de `api_retry`, de `thinking_tokens`, de `commands_changed`, de `bridge_state` e de
  `local_command` são lidas pelo mesmo código nos dois leitores, e dão evento no arquivo também
  quando o arquivo as tem. As de `init`, `status`, `per_turn_effort_changed`,
  `model_refusal_fallback` e `peer_message_hold` são só do stdout.

## A sessão e o turno

| Evento | Sai de | Campos |
|---|---|---|
| `session_started` | stdout: `system/init` | `session_id`, `model`, `working_directory`, `permission_mode`, `claude_version`, `terminal_commands`, `fast_mode_state`, `ultrathink_available` |
| `status_changed` | stdout: `system/status` | `status`, `permission_mode` |
| `turn_completed` | stdout: `result` | `subtype`, `is_error`, `duration_ms`, `cost_usd`, `input_tokens`, `output_tokens`, `api_duration_ms`, `error_message`, `fast_mode_state` |
| `system_notice` | stdout e arquivo: `system/compact_boundary`, `system/api_retry` | `subtype`, `trigger`, `pre_tokens`, `post_tokens`, `error_message` |
| `informational` | stdout: `system/informational` | `level`, `text` |
| `thinking_tokens` | stdout: `system/thinking_tokens` | `estimated_tokens` |
| `prompt_cache_used` | stdout e arquivo: o `usage` de uma linha `assistant` da conversa principal | `ttl`, `at` |

- `turn_completed.input_tokens` soma `input_tokens`, `cache_creation_input_tokens` e
  `cache_read_input_tokens`. `cost_usd` é o `total_cost_usd`.
- `prompt_cache_used.ttl` é 1 h ou 5 min, pelo `cache_creation` (`ephemeral_1h_input_tokens` ou
  `ephemeral_5m_input_tokens`); `null` quando a resposta só leu o cache.
- `informational.level` é `info`, `warning` ou `error` (`info` quando a linha não diz). Um hook que
  bloqueou o prompt manda um `warning` (cenário `hook-blocked`).

## A resposta enquanto chega

| Evento | Sai de | Campos |
|---|---|---|
| `message_started` | stdout: `stream_event` / `message_start` | `message_id`, `parent_tool_use_id` |
| `block_started` | stdout: `stream_event` / `content_block_start` | `message_id`, `index`, `parent_tool_use_id`, `block` |
| `block_delta` | stdout: `stream_event` / `content_block_delta` | `message_id`, `index`, `parent_tool_use_id`, `kind`, `text`, `estimated_tokens` |
| `block_stopped` | stdout: `stream_event` / `content_block_stop` | `message_id`, `index`, `parent_tool_use_id` |

- `message_id` dos três últimos é o do último `message_start` do mesmo `parent_tool_use_id`; vazio
  se não houve nenhum.
- `block_delta.kind` é `text`, `thinking` ou `input_json`.
- O `block` de um `block_started` de `tool_use` tem `input` vazio (`{}`).
- Um bloco que o leitor não lê não dá `block_started`: é o caso de um `server_tool_use` que não seja
  o advisor (uma busca na web, por exemplo). Os `block_delta` e o `block_stopped` do mesmo `index`
  saem do mesmo jeito, então quem consome ignora os de um `index` que não viu começar.
- A chamada do advisor não tem argumentos: depois do `block_started` do `advisor_use` vem um
  `block_delta` de `kind` `input_json` com `text` vazio. O veredito chega inteiro no `block_started`
  do `advisor_result`, sem deltas.

## As mensagens

| Evento | Sai de | Campos |
|---|---|---|
| `assistant_block` | stdout e arquivo: `assistant`, um por bloco | `message_id`, `parent_tool_use_id`, `block`, `timestamp`, `thinking_duration_ms`, `uuid`, `supersedes`, `is_synthetic` |
| `user_block` | stdout e arquivo: `user` (e `attachment` de `queued_command`, no arquivo) | `parent_tool_use_id`, `block`, `tool_use_result`, `is_meta`, `is_compact_summary`, `timestamp`, `images`, `is_synthetic`, `origin`, `uuid`, `is_queued_command`, `context` |
| `command_echo` | arquivo: o texto `<command-name>` de uma linha `user` | `name`, `arguments` |
| `command_output` | stdout e arquivo: o texto `<local-command-stdout>`; `system/local_command` | `text` |

- `assistant_block.is_synthetic` é verdadeiro quando o `message.model` é `<synthetic>`.
- `assistant_block.supersedes` são os `uuid` das linhas que esta substitui (uma resposta que o
  `claude` descartou e escreveu de novo).
- `user_block.origin` diz de onde veio a mensagem: `kind` (`human`, `peer`, `channel`,
  `task-notification`, `coordinator`, `plugin`…), `name`, `sender_task_id` e `subkind`.
- `user_block.context` são os blocos de contexto que a IDE manda antes do texto: a saída de um
  terminal, uma aba do navegador, as instruções do navegador ou uma seleção do editor. Cada um tem
  `kind` (`terminal`, `browser-tab`, `browser-instructions` ou `selection`), `subject` e `content`.
  O leitor tira esses blocos do texto, então é só aqui que eles aparecem. Nenhuma gravação tem um:
  a lista vem vazia em todas. A regra está em
  [Os blocos de contexto da IDE](#os-blocos-de-contexto-da-ide).
- `command_echo.name` vem sem a barra.

### Os blocos

O campo `block` é um objeto com `kind` e os campos do bloco:

| `kind` | Campos |
|---|---|
| `text` | `text` |
| `thinking` | `text` |
| `tool_use` | `id`, `name`, `input` |
| `tool_result` | `tool_use_id`, `text`, `is_error`, `non_execution_kind`, `images`, `parts` |
| `image` | `media_type`, `data` |
| `advisor_use` | `id` |
| `advisor_result` | `tool_use_id`, `outcome`, `text`, `error_code` |

O `text` de um `tool_result` junta os blocos de texto do `content` com `\n`. O `data` de uma imagem
vai como `{"length": …, "sha256": …}` no resultado esperado, não inteiro.

Os dois últimos são do advisor, uma ferramenta do servidor (cenário `advisor`). `advisor_use` é a
chamada: um bloco `server_tool_use` de nome `advisor`. `advisor_result` é o veredito, um bloco
`advisor_tool_result` que vem na mensagem do assistente, não numa linha `user`. `outcome` é
`reviewed`, `declined` (o `stop_reason` do veredito é `refusal`) ou `unavailable` (com o
`error_code`). `text` é `null` quando o veredito vem cifrado ou não vem.

### Os blocos de contexto da IDE

O leitor procura esses blocos numa mensagem que a pessoa escreveu: uma linha `user` sem `origin`, ou
com `origin.kind` igual a `human`, cujo `content` tem dois itens ou mais e termina num item de texto.
Esse último item é a mensagem. Se ele estiver em branco ou for um comando (`<command-name>`), nada é
tirado. Senão, cada item de texto antes dele que tenha uma das formas abaixo sai da lista e entra em
`context`, na ordem em que veio. Um item que não tem a forma exata continua sendo um `user_block` de
texto, como qualquer outro.

O texto do item é comparado sem o espaço em branco do fim, e tem de começar e terminar como a forma
diz:

| `kind` | Forma do texto | `subject` | `content` |
|---|---|---|---|
| `terminal` | `<terminal name="NOME">SAÍDA</terminal>` | `NOME` | `SAÍDA`, sem uma quebra de linha no começo e uma no fim |
| `browser-tab` | `<browser tabGroupId="GRUPO" tabId="N">ENDEREÇO</browser>` | o host e o caminho do `ENDEREÇO` | `ENDEREÇO` |
| `browser-instructions` | `<browser_instruction>TEXTO</browser_instruction>` | vazio | `TEXTO` |
| `selection` | `<ide_selection>The user selected the lines A to B from CAMINHO:`, uma quebra de linha, `TRECHO` e `</ide_selection>` | o nome do arquivo e `#A-B` | `TRECHO` |

- **`terminal`:** `NOME` vai até a primeira aspa, que tem de ser seguida de `>`.
- **`browser-tab`:** `GRUPO` tem de 1 a 256 caracteres, sem `:` e sem espaço em branco; `N` tem de 1
  a 16 dígitos; `ENDEREÇO` pode ser vazio, não tem espaço em branco e tem até 2048 caracteres. O
  `subject` de um endereço `http` ou `https` é o host, mais o caminho quando ele não é só `/`. Para
  outro esquema (`file:`, `data:`, `javascript:`) e para um endereço vazio, o `subject` é vazio. Um
  texto que não é um endereço absoluto vai inteiro.
- **`selection`:** a primeira linha também pode ser `The user selected from CAMINHO:`, sem as linhas,
  e aí o `subject` é só o nome do arquivo. `A` e `B` têm de 1 a 10 dígitos. A primeira linha termina
  em `:` (um `\r` depois dele é ignorado); sem quebra de linha, o `content` é vazio. O nome do
  arquivo é o que vem depois da última `/` do `CAMINHO`, ou da última `\` quando ele começa com uma
  letra de unidade (`C:\`). Um caminho que começa com duas barras vai inteiro.
- **`NOME`, `GRUPO`, `ENDEREÇO` e `CAMINHO` vão para um rótulo**, então o bloco só é reconhecido se
  cada um deles não for vazio (o `ENDEREÇO` pode), tiver até 4096 caracteres (o `GRUPO` e o
  `ENDEREÇO` têm os limites acima), não tiver a marca de fechamento do próprio bloco e não tiver
  nenhum destes: caractere de controle, U+2028, U+2029, controle de direção do texto (U+202A a
  U+202E e U+2066 a U+2069), metade solta de um par substituto, ou caractere de marca invisível
  (U+E0000 a U+E007F) fora das bandeiras da Inglaterra, da Escócia e do País de Gales.
- **O `content` não é filtrado:** vem como chegou, com os códigos de terminal e os caracteres
  invisíveis que tiver. Quem mostra o texto limpa antes.

## Permissão e controle

| Evento | Sai de | Campos |
|---|---|---|
| `permission_requested` | stdout: `control_request` / `can_use_tool` | `request_id`, `tool_name`, `display_name`, `description`, `tool_use_id`, `input`, `suggestions`, `agent_id`, `default_to_no`, `suppress_always_allow_rule`, `decision_reason`, `decision_reason_type`, `decision_reason_code`, `mcp_server_source` |
| `permission_cancelled` | stdout: `control_cancel_request` | `request_id` |
| `control_acknowledged` | stdout: `control_response` | `request_id`, `is_error`, `response`, `error` |
| `commands_available` | stdout: o corpo de uma `control_response` com `commands`; `system/commands_changed` | `commands` |
| `models_available` | stdout: o corpo de uma `control_response` com `models` | `models` |
| `auth_conflict_reported` | stdout: o corpo de uma `control_response` com `commands` e `models` ou `account` | `conflict` |
| `settings_applied` | stdout: o corpo de uma `control_response` com `applied` | `model`, `effort`, `has_effort`, `ultrathink_available` |
| `context_usage_reported` | stdout: o corpo de uma `control_response` com `categories` e `totalTokens` | `usage` |

- Uma `control_response` dá um `control_acknowledged` e, depois dele, os eventos que o corpo tiver,
  na ordem da tabela de [Controle](../controle/#como-o-corpo-é-lido).
- `commands[]`: `name`, `description`, `argument_hint`.
- `models[]`: `value`, `resolved_model`, `display_name`, `description`, `effort_levels`.
- `usage`: `total_tokens`, `max_tokens`, `percentage` (inteiro, arredondado), `categories[]`
  (`name`, `tokens`, `kind`), `model`, `memory_files[]` (`path`, `tokens`) e `agents[]` (`name`,
  `tokens`).
- `conflict`: `token_source` e `api_key_source`, ou `null` quando não há conflito.
- `settings_applied.has_effort` é falso quando o `applied` não tem `effort`.

### Uma pergunta (`AskUserQuestion`)

O `AskUserQuestion` é a ferramenta com que o modelo faz perguntas à pessoa. Ela chega como qualquer
pedido de permissão, um `permission_requested` de `tool_name` `AskUserQuestion`, e o `input` traz as
perguntas. No cenário `question-answered` são duas, e o pedido está na linha 44:

<!-- fixture: question-answered.stream.ndjson:44 -->
```json
{"type": "control_request", "request_id": "77fde018-913a-467b-bbea-73675b40e7ab", "request": {"subtype": "can_use_tool", "tool_name": "AskUserQuestion", "input": {"questions": [{"question": "Which database should the demo use?", "header": "Database", "options": [{"label": "PostgreSQL", "description": "Relational, with JSON", "preview": "services:\n  db:\n    image: postgres"}, "…"], "multiSelect": false}, "…"]}, "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}}
```

Os campos de `input.questions[]` que a lib lê (`ReadQuestions`):

- `question`: o texto inteiro da pergunta, que também é a chave da resposta. Não pode ser vazio nem
  só espaços, e duas perguntas não podem ter o mesmo texto.
- `header`: um título curto. Vazio quando falta ou não é texto.
- `multiSelect`: `true` quando se pode marcar mais de uma opção. Qualquer outro valor, ou a falta
  dele, é falso.
- `options[]`: as opções, na ordem. Uma pergunta sem `options` fica com a lista vazia. Cada opção
  tem `label` (obrigatório: texto que não seja vazio nem só espaços), `description` e `preview`. Um
  `description` ou `preview` que não é texto vira nulo, e um `preview` só de espaços também.

Os textos vêm como o `claude` os mandou, sem aparar. **A leitura é estrita:** se um item não dá
para ler (não há `questions` ou a lista está vazia, um item não é objeto, falta o `question` ou um
`label`, ou ele não é texto, está vazio, é só espaços ou tem um substituto UTF-16 solto, duas
perguntas são iguais, ou `options` não é uma lista), o `input` inteiro fica ilegível. Assim ninguém
responde só a uma parte das perguntas.

O resultado da chamada volta ao modelo como o `tool_result` da ferramenta. O leitor de resultados
(`ReadResult`, com as perguntas do mesmo pedido) separa cinco casos, pelo começo do texto:

| Resultado | O texto começa por | O que a lib lê |
|---|---|---|
| Respondida com opções | `Your questions have been answered: ` | as respostas |
| Respondida com palavras | `The user answered: ` | as respostas |
| Respondida na caixa de mensagem | `The user responded: ` | nenhuma resposta: o texto não tem pares |
| Não respondida | `The user did not answer the questions.` (comparada sem os espaços das pontas) | a lista vazia |
| Outro | qualquer outro texto, ou vazio | nada |

Os três primeiros começos são comparados como vêm, no começo do texto. No cenário
`question-answered`, o resultado é o primeiro caso:

<!-- fixture: question-answered.stream.ndjson:48 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "Your questions have been answered: \"Which database should the demo use?\"=\"PostgreSQL\", \"Which checks should run on each commit?\"=\"Lint, Unit tests\". You can now continue with these answers in mind.", "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}]}}
```

No `question-typed`, em que a resposta foi um texto digitado, o resultado é o segundo caso:

<!-- fixture: question-typed.stream.ndjson:24 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"What should the release be called?\"=\"Call it Granite, after the rock.\". Read the answers carefully…", "tool_use_id": "toolu_01XUxUoVRypXTVqxXic3CZah"}]}}
```

Nenhuma gravação tem o terceiro nem o quarto caso: o formato deles vem do código da lib e dos
testes de unidade.

**Os pares `"pergunta"="resposta"`.** Depois do começo, o texto lista as respostas separadas por
`, `, cada uma como `"` + o texto inteiro da pergunta + `"="` + a resposta + `"`. A lib acha cada
pergunta do pedido pela marca `"pergunta"="`, e o que vem depois da aspa que fecha a resposta (uma
anotação sem aspas, a frase final) é descartado. As respostas saem na ordem das perguntas, uma por pergunta
que o texto responde. Se o texto não dá para decifrar (uma marca aparece duas vezes, há texto antes
da primeira marca, nenhuma marca aparece, ou o pedido não tem perguntas), o resultado mantém o seu
tipo e fica sem respostas. Uma pergunta com aspas, ou uma resposta com `", "`, só é decifrada
enquanto as marcas não se repetem; o que não dá para decifrar aparece cru.

**As partes do resultado.** Uma nota que a pessoa escreve ao lado da resposta vai no texto depois da
aspa que fecha a resposta. Se a nota tem aspas, o texto sozinho não diz onde a resposta acaba: a
leitura pelas marcas põe a nota dentro da resposta. O `claude` 2.1.353 manda, junto do resultado, de
que o texto é feito (o 2.1.337 não mandava). No cenário `question-noted`, linha 36:

<!-- fixture: question-noted.stream.ndjson:36 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"Which database should the demo use?\"=\"PostgreSQL\" notes: call it \"demo\" for now, \"Which checks should run on each commit?\"=\"Lint\".…", "tool_use_id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q"}]}, "tool_result_meta": [{"id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q", "parts": [{"kind": "wording", "length": 19}, {"kind": "wording", "length": 1}, {"kind": "question", "length": 35}, {"kind": "wording", "length": 3}, {"kind": "answer", "length": 10}, {"kind": "wording", "length": 1}, {"kind": "other", "length": 30}, "…"]}]}
```

`parts` cobre o texto inteiro, na ordem. O `length` conta unidades UTF-16, e o `kind` diz o que é o
pedaço: `wording` (palavras do `claude`), `question`, `answer`, `response`, `empty` ou `other` (a
nota). No arquivo da sessão, a mesma lista é o campo `toolResultParts` da linha, e só vale
numa linha com um único `tool_result`, porque ela não diz de qual é. Se uma das partes não dá para
ler (sem `kind`, ou com um `length` que não é um inteiro de zero para cima), a lista inteira é vazia.

Quando recebe as partes, o `ReadResult` tira delas as respostas: cada `question` faz par com o
`answer` que vem antes da próxima `question`, e o resto fica de fora. Elas só valem se a soma dos
`length` é o tamanho do texto e se cada `question` é uma pergunta do pedido, aparece uma vez e tem
um `answer`. Quando não valem, ou não vieram, a leitura é a das marcas. O tipo do resultado sai
sempre do começo do texto.

**A resposta de cada pergunta** é o texto que o host mandou em `answers`: numa escolha única, o
rótulo da opção; numa escolha múltipla, os rótulos juntados por `, ` na ordem em que foram
marcados; um texto digitado vai como está, sem aparar, e numa escolha múltipla vem depois dos
rótulos. Um texto só de espaços não conta. A lib faz o caminho de volta com `SplitAnswer`: dada a
pergunta e a resposta, devolve os rótulos das opções que a resposta tem, na ordem e uma vez cada, e
o texto digitado (o que não é rótulo). Numa escolha única, a resposta é o rótulo de uma opção ou é
texto digitado. Numa escolha múltipla, a lib tira da esquerda o rótulo mais longo que é o resto
todo ou vem seguido de `, `; o que sobra no fim é o texto digitado.

**Recusar** a pergunta é um Negar com a mensagem `The user doesn't want to proceed with this tool
use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to the
file). STOP what you are doing and wait for the user to tell you how to proceed.`, sem
`interrupt`. O `claude` a grava como um `tool_result` com `is_error: true` e esse texto
(cenário `question-declined`, linha 25). Para o `ReadResult`, esse texto é "Outro".

<!-- fixture: question-declined.stream.ndjson:25 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user doesn't want to proceed with this tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to the file). STOP what you are doing and wait for the user to tell you how to proceed.", "is_error": true, "tool_use_id": "toolu_01WrxtSMqW8K9W1bugXWG5Q6"}]}}
```

## As tarefas em segundo plano

| Evento | Sai de | Campos |
|---|---|---|
| `agent_task_started` | stdout: `system/task_started` | `task_id`, `tool_use_id`, `description`, `agent_type`, `is_background`, `depth`, `task_type`, `prompt` |
| `agent_task_progress` | stdout: `system/task_progress` | `task_id`, `tool_use_id`, `activity`, `tokens`, `tool_uses`, `duration_ms` |
| `agent_task_updated` | stdout: `system/task_updated` | `task_id`, `status`, `is_backgrounded` |
| `agent_task_finished` | stdout: `system/task_notification`; arquivo: o texto `<task-notification>` de uma linha `user` | `task_id`, `tool_use_id`, `status`, `summary`, `tokens`, `tool_uses`, `duration_ms` |
| `background_tasks_changed` | stdout: `system/background_tasks_changed` | `tasks` |

- `task_type` é `local_agent` para um sub-agent, `local_bash` para um comando e `local_workflow`
  para um workflow.
- `depth` é o `spawn_depth` (1 quando a linha não diz).
- `tokens`, `tool_uses` e `duration_ms` vêm do `usage` da linha.
- `background_tasks_changed.tasks[]`: `task_id`, `task_type` e `description`. Cada linha traz a
  lista inteira e substitui a anterior; uma lista vazia quer dizer que nada roda. Uma entrada sem
  `task_id` é pulada. Uma linha que tem entradas e nenhuma com `task_id` não dá evento, e a lista
  anterior continua valendo. O arquivo da sessão nunca tem essa linha.

## Os que nenhuma gravação exercita

Estes eventos saem de linhas que as 58 gravações não têm. A forma deles está no código da lib
.NET e nos testes de unidade, e é o que está aqui. Quando uma gravação os trouxer, esta tabela é
conferida contra ela.

| Evento | Sai de | Campos |
|---|---|---|
| `hook_started` | stdout e arquivo: `system/hook_started` | `hook_id`, `hook_event` |
| `hook_finished` | stdout e arquivo: `system/hook_response` | `hook_id` |
| `command_lifecycle` | stdout: `command_lifecycle` | `command_uuid`, `state`, `ran_ahead` |
| `per_turn_effort_changed` | stdout: `system/per_turn_effort_changed` | nenhum |
| `usage_limits_reported` | stdout: `rate_limit_event`; o corpo de uma `control_response` com `rate_limits` | `limits` |
| `account_reported` | stdout: o corpo de uma `control_response` com `account` | `account` |
| `remote_control_changed` | stdout e arquivo: `system/bridge_state`; o corpo de uma `control_response` com `session_url` | `state`, `url`, `detail` |
| `model_refusal_fallback` | stdout: `system/model_refusal_fallback` | `original_model`, `fallback_model`, `category` |
| `peer_message_hold` | stdout: `system/peer_message_hold` | `state`, `from`, `message_uuid`, `from_name`, `cause`, `outcome` |

- `hook_started.hook_event` é o evento que o hook atende: `SessionStart`, `Setup`, `PreToolUse`…
- `command_lifecycle.state` é `queued`, `started`, `completed`, `cancelled`, `discarded` ou
  `refused` (ver [Comandos](../comandos/#com-uuid)).
- `per_turn_effort_changed` avisa que a palavra `ultrathink` num prompt subiu o effort do turno.
- `limits`: `windows[]` (`name`, `utilization`, `resets_at`, `model`) e `is_snapshot`. Um
  `rate_limit_event` traz só as janelas que mudaram, com `utilization` de 0 a 1 e `resetsAt` em
  segundos Unix; a resposta de um `get_usage` é um retrato inteiro (`is_snapshot` verdadeiro).
- `account`: `auth_method` (`claudeai`, `api-key`, `bedrock`, `vertex`, `foundry`, `gateway` ou
  `third-party`), `email`, `organization` e `plan` (o nome do plano, como "Max").
- `model_refusal_fallback`: as salvaguardas do `claude` trocaram o modelo, e a resposta vem do
  `fallback_model`.
- `peer_message_hold.state` é `held`, `released` ou `dropped`: uma mensagem de outra sessão que o
  `claude` segurou para o usuário revisar.

## O evento da sessão

| Evento | Sai de | Campos |
|---|---|---|
| `control_replied` | a `ClaudeSession`, não um leitor: a resposta a um pedido que ela mandou | `command`, `reply` |

Ele junta o pedido que a sessão mandou (`command`) ao `control_acknowledged` que o respondeu
(`reply`), pelo `request_id`. Não aparece no resultado esperado, porque não sai de uma linha.

## Linhas que não dão evento

- `stream_event` de `message_delta` e de `message_stop`;
- `system/model_refusal_no_fallback`;
- qualquer `control_request` que não seja `can_use_tool` (o transporte responde com erro, ver
  [Controle](../controle/#o-pedido-que-ninguém-atende));
- toda linha de `type` ou `subtype` desconhecido.
