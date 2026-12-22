---
title: Eventos
description: La tabla de los eventos que producen los lectores — de qué línea sale cada uno, los campos, y cuáles no ejercita ninguna grabación.
---

Un lector convierte cada línea en ninguno, uno o más eventos tipados. Esta página es su referencia:
el nombre, la línea de la que sale y los campos. **Los nombres son los del formato del resultado
esperado** (ver [Fixtures](../fixtures/#el-resultado-esperado)), en `snake_case`, y no los del
stream: el `cwd` de la línea `system/init` es el `working_directory` del `session_started`. Una
biblioteca en otro lenguaje puede dar otros nombres a sus tipos, pero el resultado esperado que
produce usa estos.

Reglas que valen para todos:

- **El conjunto de campos es fijo.** Un campo sin valor va `null`; no desaparece.
- **Los valores que se pasan tal cual** (el `input` de un `tool_use` y de un `permission_requested`,
  las `suggestions`, el `tool_use_result` y el `response` de un `control_acknowledged`) van como
  `claude` los mandó, con sus nombres de clave.
- **Lector en vivo y lector del archivo.** "stdout" quiere decir el lector de las líneas de
  `claude -p`; "archivo" quiere decir el lector del archivo de la sesión (`.jsonl`). Algunos eventos
  salen de los dos. La columna "Sale de" dice dónde aparece de hecho la línea: las líneas `system` de
  tarea, de hook, de `api_retry`, de `thinking_tokens`, de `commands_changed`, de `bridge_state` y de
  `local_command` las lee el mismo código en los dos lectores, y dan evento en el archivo también
  cuando el archivo las tiene. Las de `init`, `status`, `per_turn_effort_changed`,
  `model_refusal_fallback` y `peer_message_hold` son solo del stdout.

## La sesión y el turno

| Evento | Sale de | Campos |
|---|---|---|
| `session_started` | stdout: `system/init` | `session_id`, `model`, `working_directory`, `permission_mode`, `claude_version`, `terminal_commands`, `fast_mode_state`, `ultrathink_available` |
| `status_changed` | stdout: `system/status` | `status`, `permission_mode` |
| `turn_completed` | stdout: `result` | `subtype`, `is_error`, `duration_ms`, `cost_usd`, `input_tokens`, `output_tokens`, `api_duration_ms`, `error_message`, `fast_mode_state` |
| `system_notice` | stdout y archivo: `system/compact_boundary`, `system/api_retry` | `subtype`, `trigger`, `pre_tokens`, `post_tokens`, `error_message` |
| `informational` | stdout: `system/informational` | `level`, `text` |
| `thinking_tokens` | stdout: `system/thinking_tokens` | `estimated_tokens` |
| `prompt_cache_used` | stdout y archivo: el `usage` de una línea `assistant` de la conversación principal | `ttl`, `at` |

- `turn_completed.input_tokens` suma `input_tokens`, `cache_creation_input_tokens` y
  `cache_read_input_tokens`. `cost_usd` es el `total_cost_usd`.
- `prompt_cache_used.ttl` es 1 h o 5 min, por el `cache_creation` (`ephemeral_1h_input_tokens` o
  `ephemeral_5m_input_tokens`); `null` cuando la respuesta solo leyó la caché.
- `informational.level` es `info`, `warning` o `error` (`info` cuando la línea no lo dice). Un hook
  que bloqueó el prompt manda un `warning` (escenario `hook-blocked`).

## La respuesta mientras llega

| Evento | Sale de | Campos |
|---|---|---|
| `message_started` | stdout: `stream_event` / `message_start` | `message_id`, `parent_tool_use_id` |
| `block_started` | stdout: `stream_event` / `content_block_start` | `message_id`, `index`, `parent_tool_use_id`, `block` |
| `block_delta` | stdout: `stream_event` / `content_block_delta` | `message_id`, `index`, `parent_tool_use_id`, `kind`, `text`, `estimated_tokens` |
| `block_stopped` | stdout: `stream_event` / `content_block_stop` | `message_id`, `index`, `parent_tool_use_id` |

- El `message_id` de los tres últimos es el del último `message_start` del mismo
  `parent_tool_use_id`; vacío si no hubo ninguno.
- `block_delta.kind` es `text`, `thinking` o `input_json`.
- El `block` de un `block_started` de `tool_use` tiene `input` vacío (`{}`).
- Un bloque que el lector no lee no da `block_started`: es el caso de un `server_tool_use` que no
  sea el advisor (una búsqueda en la web, por ejemplo). Los `block_delta` y el `block_stopped` del
  mismo `index` salen igual, así que quien consume ignora los de un `index` que no vio empezar.
- La llamada del advisor no tiene argumentos: después del `block_started` del `advisor_use` viene
  un `block_delta` de `kind` `input_json` con `text` vacío. El veredicto llega entero en el
  `block_started` del `advisor_result`, sin deltas.

## Los mensajes

| Evento | Sale de | Campos |
|---|---|---|
| `assistant_block` | stdout y archivo: `assistant`, uno por bloque | `message_id`, `parent_tool_use_id`, `block`, `timestamp`, `thinking_duration_ms`, `uuid`, `supersedes`, `is_synthetic` |
| `user_block` | stdout y archivo: `user` (y `attachment` de `queued_command`, en el archivo) | `parent_tool_use_id`, `block`, `tool_use_result`, `is_meta`, `is_compact_summary`, `timestamp`, `images`, `is_synthetic`, `origin`, `uuid`, `is_queued_command`, `context` |
| `command_echo` | archivo: el texto `<command-name>` de una línea `user` | `name`, `arguments` |
| `command_output` | stdout y archivo: el texto `<local-command-stdout>`; `system/local_command` | `text` |

- `assistant_block.is_synthetic` es verdadero cuando el `message.model` es `<synthetic>`.
- `assistant_block.supersedes` son los `uuid` de las líneas que esta reemplaza (una respuesta que
  `claude` descartó y escribió de nuevo).
- `user_block.origin` dice de dónde vino el mensaje: `kind` (`human`, `peer`, `channel`,
  `task-notification`, `coordinator`, `plugin`…), `name`, `sender_task_id` y `subkind`.
- `user_block.context` son los bloques de contexto que el IDE manda antes del texto: la salida de
  un terminal, una pestaña del navegador, las instrucciones del navegador o una selección del
  editor. Cada uno tiene `kind` (`terminal`, `browser-tab`, `browser-instructions` o `selection`),
  `subject` y `content`. El lector saca esos bloques del texto, así que solo aparecen aquí. Ninguna
  grabación tiene uno: la lista viene vacía en todas. La regla está en
  [Los bloques de contexto del IDE](#los-bloques-de-contexto-del-ide).
- `command_echo.name` viene sin la barra.

### Los bloques

El campo `block` es un objeto con `kind` y los campos del bloque:

| `kind` | Campos |
|---|---|
| `text` | `text` |
| `thinking` | `text` |
| `tool_use` | `id`, `name`, `input` |
| `tool_result` | `tool_use_id`, `text`, `is_error`, `non_execution_kind`, `images`, `parts` |
| `image` | `media_type`, `data` |
| `advisor_use` | `id` |
| `advisor_result` | `tool_use_id`, `outcome`, `text`, `error_code` |

El `text` de un `tool_result` junta los bloques de texto del `content` con `\n`. El `data` de una
imagen va como `{"length": …, "sha256": …}` en el resultado esperado, no entero.

Los dos últimos son del advisor, una herramienta del servidor (escenario `advisor`). `advisor_use`
es la llamada: un bloque `server_tool_use` de nombre `advisor`. `advisor_result` es el veredicto, un
bloque `advisor_tool_result` que viene en el mensaje del asistente, no en una línea `user`.
`outcome` es `reviewed`, `declined` (el `stop_reason` del veredicto es `refusal`) o `unavailable`
(con el `error_code`). `text` es `null` cuando el veredicto viene cifrado o no viene.

### Los bloques de contexto del IDE

El lector busca esos bloques en un mensaje que la persona escribió: una línea `user` sin `origin`, o
con `origin.kind` igual a `human`, cuyo `content` tiene dos elementos o más y termina en un elemento
de texto. Ese último elemento es el mensaje. Si está en blanco o es un comando (`<command-name>`),
no se saca nada. Si no, cada elemento de texto anterior que tenga una de las formas de abajo sale de
la lista y entra en `context`, en el orden en que vino. Un elemento que no tiene la forma exacta
sigue siendo un `user_block` de texto, como cualquier otro.

El texto del elemento se compara sin el espacio en blanco del final, y tiene que empezar y terminar
como dice la forma:

| `kind` | Forma del texto | `subject` | `content` |
|---|---|---|---|
| `terminal` | `<terminal name="NOMBRE">SALIDA</terminal>` | `NOMBRE` | `SALIDA`, sin un salto de línea al principio y uno al final |
| `browser-tab` | `<browser tabGroupId="GRUPO" tabId="N">DIRECCIÓN</browser>` | el host y la ruta de la `DIRECCIÓN` | `DIRECCIÓN` |
| `browser-instructions` | `<browser_instruction>TEXTO</browser_instruction>` | vacío | `TEXTO` |
| `selection` | `<ide_selection>The user selected the lines A to B from RUTA:`, un salto de línea, `FRAGMENTO` y `</ide_selection>` | el nombre del archivo y `#A-B` | `FRAGMENTO` |

- **`terminal`:** `NOMBRE` va hasta la primera comilla, que tiene que ir seguida de `>`.
- **`browser-tab`:** `GRUPO` tiene de 1 a 256 caracteres, sin `:` y sin espacio en blanco; `N` tiene
  de 1 a 16 dígitos; `DIRECCIÓN` puede estar vacía, no tiene espacio en blanco y tiene hasta 2048
  caracteres. El `subject` de una dirección `http` o `https` es el host, más la ruta cuando no es
  solo `/`. Para otro esquema (`file:`, `data:`, `javascript:`) y para una dirección vacía, el
  `subject` es vacío. Un texto que no es una dirección absoluta va entero.
- **`selection`:** la primera línea también puede ser `The user selected from RUTA:`, sin las
  líneas, y entonces el `subject` es solo el nombre del archivo. `A` y `B` tienen de 1 a 10 dígitos.
  La primera línea termina en `:` (un `\r` después se ignora); sin salto de línea, el `content` es
  vacío. El nombre del archivo es lo que viene después de la última `/` de la `RUTA`, o de la última
  `\` cuando empieza con una letra de unidad (`C:\`). Una ruta que empieza con dos barras va entera.
- **`NOMBRE`, `GRUPO`, `DIRECCIÓN` y `RUTA` van a una etiqueta**, así que el bloque solo se reconoce
  si cada uno no está vacío (la `DIRECCIÓN` puede), tiene hasta 4096 caracteres (el `GRUPO` y la
  `DIRECCIÓN` tienen los límites de arriba), no tiene la marca de cierre del propio bloque y no
  tiene ninguno de estos: carácter de control, U+2028, U+2029, control de la dirección del texto
  (U+202A a U+202E y U+2066 a U+2069), mitad suelta de un par sustituto, o carácter de etiqueta
  invisible (U+E0000 a U+E007F) fuera de las banderas de Inglaterra, Escocia y Gales.
- **El `content` no se filtra:** viene como llegó, con los códigos de terminal y los caracteres
  invisibles que tenga. Quien muestra el texto lo limpia antes.

## Permiso y control

| Evento | Sale de | Campos |
|---|---|---|
| `permission_requested` | stdout: `control_request` / `can_use_tool` | `request_id`, `tool_name`, `display_name`, `description`, `tool_use_id`, `input`, `suggestions`, `agent_id`, `default_to_no`, `suppress_always_allow_rule`, `decision_reason`, `decision_reason_type`, `decision_reason_code`, `mcp_server_source` |
| `permission_cancelled` | stdout: `control_cancel_request` | `request_id` |
| `control_acknowledged` | stdout: `control_response` | `request_id`, `is_error`, `response`, `error` |
| `commands_available` | stdout: el cuerpo de una `control_response` con `commands`; `system/commands_changed` | `commands` |
| `models_available` | stdout: el cuerpo de una `control_response` con `models` | `models` |
| `auth_conflict_reported` | stdout: el cuerpo de una `control_response` con `commands` y `models` o `account` | `conflict` |
| `settings_applied` | stdout: el cuerpo de una `control_response` con `applied` | `model`, `effort`, `has_effort`, `ultrathink_available` |
| `context_usage_reported` | stdout: el cuerpo de una `control_response` con `categories` y `totalTokens` | `usage` |

- Una `control_response` da un `control_acknowledged` y, después de él, los eventos que tenga el
  cuerpo, en el orden de la tabla de [Control](../controle/#cómo-se-lee-el-cuerpo).
- `commands[]`: `name`, `description`, `argument_hint`.
- `models[]`: `value`, `resolved_model`, `display_name`, `description`, `effort_levels`.
- `usage`: `total_tokens`, `max_tokens`, `percentage` (entero, redondeado), `categories[]` (`name`,
  `tokens`, `kind`), `model`, `memory_files[]` (`path`, `tokens`) y `agents[]` (`name`, `tokens`).
- `conflict`: `token_source` y `api_key_source`, o `null` cuando no hay conflicto.
- `settings_applied.has_effort` es falso cuando el `applied` no tiene `effort`.

### Una pregunta (`AskUserQuestion`)

`AskUserQuestion` es la herramienta con la que el modelo le hace preguntas a la persona. Llega como
cualquier solicitud de permiso, un `permission_requested` con `tool_name` `AskUserQuestion`, y el
`input` trae las preguntas. En el escenario `question-answered` son dos, y la solicitud está en la
línea 44:

<!-- fixture: question-answered.stream.ndjson:44 -->
```json
{"type": "control_request", "request_id": "77fde018-913a-467b-bbea-73675b40e7ab", "request": {"subtype": "can_use_tool", "tool_name": "AskUserQuestion", "input": {"questions": [{"question": "Which database should the demo use?", "header": "Database", "options": [{"label": "PostgreSQL", "description": "Relational, with JSON", "preview": "services:\n  db:\n    image: postgres"}, "…"], "multiSelect": false}, "…"]}, "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}}
```

Los campos de `input.questions[]` que la biblioteca lee (`ReadQuestions`):

- `question`: el texto entero de la pregunta, que también es la clave de su respuesta. No puede estar
  vacío ni ser solo espacios, y dos preguntas no pueden tener el mismo texto.
- `header`: un título corto. Vacío cuando falta o no es texto.
- `multiSelect`: `true` cuando se puede marcar más de una opción. Cualquier otro valor, o su falta,
  es falso.
- `options[]`: las opciones, en orden. Una pregunta sin `options` queda con la lista vacía. Cada
  opción tiene `label` (obligatorio: texto que no esté vacío ni sea solo espacios), `description` y
  `preview`. Un `description` o `preview` que no es texto pasa a nulo, y un `preview` de solo
  espacios también.

Los textos vienen como `claude` los mandó, sin recortar. **La lectura es estricta:** si un elemento no
se puede leer (no hay `questions` o la lista está vacía, un elemento no es un objeto, falta el
`question` o un `label`, o no es texto, está vacío, es solo espacios o tiene un sustituto UTF-16
suelto, dos preguntas son iguales, o `options` no es una lista), el `input` entero queda ilegible.
Así nadie responde solo a una parte de las preguntas.

El resultado de la llamada vuelve al modelo como el `tool_result` de la herramienta. El lector de
resultados (`ReadResult`, con las preguntas de la misma solicitud) distingue cinco casos, por el
comienzo del texto:

| Resultado | El texto empieza por | Lo que la biblioteca lee |
|---|---|---|
| Respondida con opciones | `Your questions have been answered: ` | las respuestas |
| Respondida con palabras | `The user answered: ` | las respuestas |
| Respondida en la caja de mensaje | `The user responded: ` | ninguna respuesta: el texto no tiene pares |
| No respondida | `The user did not answer the questions.` (comparada sin los espacios de los extremos) | la lista vacía |
| Otro | cualquier otro texto, o vacío | nada |

Los tres primeros comienzos se comparan tal como vienen, al principio del texto. En el escenario
`question-answered`, el resultado es el primer caso:

<!-- fixture: question-answered.stream.ndjson:48 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "Your questions have been answered: \"Which database should the demo use?\"=\"PostgreSQL\", \"Which checks should run on each commit?\"=\"Lint, Unit tests\". You can now continue with these answers in mind.", "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}]}}
```

En `question-typed`, donde la respuesta fue un texto escrito, el resultado es el segundo caso:

<!-- fixture: question-typed.stream.ndjson:24 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"What should the release be called?\"=\"Call it Granite, after the rock.\". Read the answers carefully…", "tool_use_id": "toolu_01XUxUoVRypXTVqxXic3CZah"}]}}
```

Ninguna grabación tiene el tercer ni el cuarto caso: su formato sale del código de la biblioteca y
de las pruebas unitarias.

**Los pares `"pregunta"="respuesta"`.** Después del comienzo, el texto lista las respuestas separadas
por `, `, cada una como `"` + el texto entero de la pregunta + `"="` + la respuesta + `"`. La
biblioteca halla cada pregunta de la solicitud por la marca `"pregunta"="`, y lo que viene después
de la comilla que cierra la respuesta (una anotación sin comillas, la frase final) se descarta. Las respuestas
salen en el orden de las preguntas, una por cada pregunta que el texto responde. Si el texto no se
puede descifrar (una marca aparece dos veces, hay texto antes de la primera marca, no aparece
ninguna marca, o la solicitud no tiene preguntas), el resultado mantiene su tipo y queda sin
respuestas. Una pregunta con comillas, o una respuesta con `", "`, solo se descifra mientras las
marcas no se repitan; lo que no se puede descifrar aparece crudo.

**Las partes del resultado.** Una nota que la persona escribe junto a la respuesta va en el texto
después de la comilla que cierra la respuesta. Si la nota tiene comillas, el texto por sí solo no
dice dónde acaba la respuesta: la lectura por las marcas mete la nota dentro de la respuesta.
`claude` 2.1.353 manda, junto con el resultado, de qué está hecho el texto (2.1.337 no lo mandaba).
En el escenario `question-noted`, línea 36:

<!-- fixture: question-noted.stream.ndjson:36 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"Which database should the demo use?\"=\"PostgreSQL\" notes: call it \"demo\" for now, \"Which checks should run on each commit?\"=\"Lint\".…", "tool_use_id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q"}]}, "tool_result_meta": [{"id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q", "parts": [{"kind": "wording", "length": 19}, {"kind": "wording", "length": 1}, {"kind": "question", "length": 35}, {"kind": "wording", "length": 3}, {"kind": "answer", "length": 10}, {"kind": "wording", "length": 1}, {"kind": "other", "length": 30}, "…"]}]}
```

`parts` cubre el texto entero, en orden. `length` cuenta unidades UTF-16, y `kind` dice qué es el
trozo: `wording` (palabras de `claude`), `question`, `answer`, `response`, `empty` u `other` (la
nota). En el archivo de la sesión, la misma lista es el campo `toolResultParts` de la línea, y solo
vale en una línea con un único `tool_result`, porque no dice de cuál es. Si una de las partes no se
puede leer (sin `kind`, o con un `length` que no es un entero de cero en adelante), la lista entera
queda vacía.

Cuando recibe las partes, `ReadResult` saca de ellas las respuestas: cada `question` forma par con el
`answer` que viene antes de la siguiente `question`, y el resto queda fuera. Solo valen si la suma de
los `length` es el tamaño del texto y si cada `question` es una pregunta de la solicitud, aparece una
vez y tiene un `answer`. Cuando no valen, o no vinieron, la lectura es la de las marcas. El tipo del
resultado sale siempre del comienzo del texto.

**La respuesta de cada pregunta** es el texto que el host mandó en `answers`: en una elección única,
la etiqueta de la opción; en una elección múltiple, las etiquetas unidas por `, ` en el orden en que
se marcaron; un texto escrito va tal como está, sin recortar, y en una elección múltiple viene
después de las etiquetas. Un texto de solo espacios no cuenta. La biblioteca hace el camino de vuelta
con `SplitAnswer`: dadas la pregunta y la respuesta, devuelve las etiquetas de las opciones que la
respuesta tiene, en orden y una vez cada una, y el texto escrito (lo que no es etiqueta). En una
elección única, la respuesta es la etiqueta de una opción o es texto escrito. En una elección
múltiple, la biblioteca toma desde la izquierda la etiqueta más larga que es todo el resto o va
seguida de `, `; lo que sobra al final es el texto escrito.

**Rechazar** la pregunta es un Denegar con el mensaje `The user doesn't want to proceed with this
tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to
the file). STOP what you are doing and wait for the user to tell you how to proceed.`, sin
`interrupt`. `claude` la graba como un `tool_result` con `is_error: true` y ese texto (escenario
`question-declined`, línea 25). Para el `ReadResult`, ese texto es "Otro".

<!-- fixture: question-declined.stream.ndjson:25 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user doesn't want to proceed with this tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to the file). STOP what you are doing and wait for the user to tell you how to proceed.", "is_error": true, "tool_use_id": "toolu_01WrxtSMqW8K9W1bugXWG5Q6"}]}}
```

## Las tareas en segundo plano

| Evento | Sale de | Campos |
|---|---|---|
| `agent_task_started` | stdout: `system/task_started` | `task_id`, `tool_use_id`, `description`, `agent_type`, `is_background`, `depth`, `task_type`, `prompt` |
| `agent_task_progress` | stdout: `system/task_progress` | `task_id`, `tool_use_id`, `activity`, `tokens`, `tool_uses`, `duration_ms` |
| `agent_task_updated` | stdout: `system/task_updated` | `task_id`, `status`, `is_backgrounded` |
| `agent_task_finished` | stdout: `system/task_notification`; archivo: el texto `<task-notification>` de una línea `user` | `task_id`, `tool_use_id`, `status`, `summary`, `tokens`, `tool_uses`, `duration_ms` |
| `background_tasks_changed` | stdout: `system/background_tasks_changed` | `tasks` |

- `task_type` es `local_agent` para un subagente, `local_bash` para un comando y `local_workflow`
  para un workflow.
- `depth` es el `spawn_depth` (1 cuando la línea no lo dice).
- `tokens`, `tool_uses` y `duration_ms` vienen del `usage` de la línea.
- `background_tasks_changed.tasks[]`: `task_id`, `task_type` y `description`. Cada línea trae la
  lista entera y sustituye a la anterior; una lista vacía quiere decir que nada corre. Una entrada
  sin `task_id` se salta. Una línea que tiene entradas y ninguna con `task_id` no da evento, y la
  lista anterior sigue valiendo. El archivo de la sesión nunca tiene esta línea.

## Los que ninguna grabación ejercita

Estos eventos salen de líneas que las 58 grabaciones no tienen. Su forma está en el código de la
biblioteca .NET y en las pruebas unitarias, y es la que está aquí. Cuando una grabación los traiga,
esta tabla se comprueba contra ella.

| Evento | Sale de | Campos |
|---|---|---|
| `hook_started` | stdout y archivo: `system/hook_started` | `hook_id`, `hook_event` |
| `hook_finished` | stdout y archivo: `system/hook_response` | `hook_id` |
| `command_lifecycle` | stdout: `command_lifecycle` | `command_uuid`, `state`, `ran_ahead` |
| `per_turn_effort_changed` | stdout: `system/per_turn_effort_changed` | ninguno |
| `usage_limits_reported` | stdout: `rate_limit_event`; el cuerpo de una `control_response` con `rate_limits` | `limits` |
| `account_reported` | stdout: el cuerpo de una `control_response` con `account` | `account` |
| `remote_control_changed` | stdout y archivo: `system/bridge_state`; el cuerpo de una `control_response` con `session_url` | `state`, `url`, `detail` |
| `model_refusal_fallback` | stdout: `system/model_refusal_fallback` | `original_model`, `fallback_model`, `category` |
| `peer_message_hold` | stdout: `system/peer_message_hold` | `state`, `from`, `message_uuid`, `from_name`, `cause`, `outcome` |

- `hook_started.hook_event` es el evento que el hook atiende: `SessionStart`, `Setup`,
  `PreToolUse`…
- `command_lifecycle.state` es `queued`, `started`, `completed`, `cancelled`, `discarded` o
  `refused` (ver [Comandos](../comandos/#con-uuid)).
- `per_turn_effort_changed` avisa que la palabra `ultrathink` en un prompt subió el effort del turno.
- `limits`: `windows[]` (`name`, `utilization`, `resets_at`, `model`) e `is_snapshot`. Un
  `rate_limit_event` trae solo las ventanas que cambiaron, con `utilization` de 0 a 1 y `resetsAt`
  en segundos Unix; la respuesta de un `get_usage` es una foto entera (`is_snapshot` verdadero).
- `account`: `auth_method` (`claudeai`, `api-key`, `bedrock`, `vertex`, `foundry`, `gateway` o
  `third-party`), `email`, `organization` y `plan` (el nombre del plan, como "Max").
- `model_refusal_fallback`: las salvaguardas de `claude` cambiaron el modelo, y la respuesta viene
  del `fallback_model`.
- `peer_message_hold.state` es `held`, `released` o `dropped`: un mensaje de otra sesión que `claude`
  retuvo para que el usuario lo revise.

## El evento de la sesión

| Evento | Sale de | Campos |
|---|---|---|
| `control_replied` | `ClaudeSession`, no un lector: la respuesta a una solicitud que ella mandó | `command`, `reply` |

Junta la solicitud que la sesión mandó (`command`) con el `control_acknowledged` que la respondió
(`reply`), por el `request_id`. No aparece en el resultado esperado, porque no sale de una línea.

## Líneas que no dan evento

- `stream_event` de `message_delta` y de `message_stop`;
- `system/model_refusal_no_fallback`;
- cualquier `control_request` que no sea `can_use_tool` (el transporte responde con error, ver
  [Control](../controle/#la-solicitud-que-nadie-atiende));
- toda línea de `type` o `subtype` desconocido.
