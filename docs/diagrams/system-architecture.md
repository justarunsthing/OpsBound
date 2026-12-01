# System architecture

OpsBound is a layered shop-operations service. One console process serves the pages, the ops API, and the mock shop routes, and it runs both Kafka consumers. A person asks that process a question. The agent may read mock shop data, search the policy files, and leave a draft waiting. A person approves or rejects that draft. Only an approval is written to Kafka.

Two things are stand-ins on purpose. Shop records come from Mock Business Central, not a tenant. The chat model is a script for one question, and policy vectors are built from the words in each chunk, until an Azure OpenAI key is set. Postgres, Redpanda, the allow-list, the approval row, and the Kafka envelopes are the real path.

## Layers

```mermaid
flowchart TB
  person["Person. Browser or PowerShell on :5087"]
  console["OpsBound.Web. Pages, ops API, mock shop routes, Projector, Command Reader"]
  agent["Agent. Allow-list, read tools, drafts, mock chat, approval decision"]
  rag["Rag. Split a policy on headings, embed each chunk, search the nearest"]
  db["Postgres :5433. pgvector. Approvals, audit, stock, policy chunks"]
  broker["Redpanda :19092. Five topics. Redpanda Console on :8080"]
  publisher["Publisher. seed, burst-pos, adjust-stock. Does not touch Postgres"]

  person --> console
  console --> agent
  agent --> rag
  agent --> db
  rag --> db
  console --> broker
  publisher --> broker
  broker --> console
```

| Layer | What it does | What stands in today |
| --- | --- | --- |
| Web | The process to run. Blazor pages, ops API, mock shop routes, both consumers. Migrates Postgres on startup | Loopback HTTP when `Gateway:BaseUrl` and `MockBc:BaseUrl` are empty |
| Gateway | The ops routes the console maps. Still starts alone on port 5092 | Azure OpenAI chat is not connected |
| Agent | Eight allowed tools. Reads do not change anything. Drafts insert one `Pending` approval | `MockChatModel` answers one scripted question |
| Rag | One chunk per heading. 1536 numbers per chunk. Search returns the file name and the text | `MockEmbedder` while the Azure key is blank |
| Mock Business Central | Company `opsbound`: customers, invoices, items, orders. Served by the console at `/api/v2.0` | Fixed seed. No tenant and no licence. The project still starts alone on port 5242 |
| Persistence | Conversations, messages, tool calls, approvals, audit, projected stock, exceptions, documents, chunks | Compose Postgres on port 5433 |
| Contracts | Topic names, the event envelope, UTC timestamps, British date format | Shared by every host |
| Publisher | Writes POS and inventory events | Does not update stock itself. Stays a one-shot command |
| Projector | Inside the console. Group `opsbound-inventory`. Applies each event id once. Raises low stock when the count crosses below 10 | Leave the standalone Projector stopped while the console is running |
| Command Reader | Inside the console. Group `opsbound-commands`. Records each approved command once | Does not send mail, post an order, or change stock |
| Redpanda | Keeps the five topics | Local stand-in for Event Hubs. Same topic names |

## Workflow: question to command

This is the path that runs today. Ingest the four policies first, or the citation is empty.

```mermaid
sequenceDiagram
  actor Person
  participant Console
  participant MockModel
  participant Rag
  participant Postgres
  participant Redpanda

  Person->>Console: POST /dev/policies/ingest
  Console->>Rag: Split each policy on its headings
  Rag->>Postgres: Store chunks and 1536-number vectors

  Person->>Console: POST /chat with the Harbour Market question
  Console->>MockModel: One scripted question
  MockModel->>Rag: SearchPolicies
  Rag->>Postgres: Nearest chunks
  Rag-->>MockModel: collections.md
  MockModel->>Postgres: DraftCollectionsEmail, status Pending
  Console-->>Person: Reply cites collections.md and returns the approval id

  Person->>Console: GET /approvals
  Console-->>Person: The pending chase

  Person->>Console: POST /approvals/{id} Approved
  Console->>Postgres: Status, who, UTC time, audit row
  Console->>Redpanda: ops.agent.commands.v1
  Note over Console: The Command Reader in this process records the command. It does not send mail or post an order.
```

A rejection writes the audit row and does not publish. A second decision on the same row is refused. The email is not sent.

The scripted question is: `Draft a chase email for the overdue Harbour Market invoice`. Any other sentence gets a short reply and no draft.

## Workflow: shop event to stock

This path does not go through chat. The Publisher writes an envelope. The Projector inside the console is the reader of the two retail topics.

```mermaid
flowchart LR
  pub[Publisher]
  pos["retail.pos.v1"]
  inv["retail.inventory.v1"]
  proj[Projector]
  stock[ProjectedStock]
  ex["ops.exceptions.v1"]
  dlq["ops.dlq.v1"]

  pub --> pos
  pub --> inv
  pos --> proj
  inv --> proj
  proj --> stock
  proj --> ex
  proj --> dlq
```

A sale subtracts quantity. A return or a stock adjustment adds quantity. The same event id does not move the count twice. Low stock is raised only when the count crosses from 10 or more to below 10. After five failed attempts the record goes to the dead-letter topic and is not replayed.

`GetStockLevel` prefers `ProjectedStock`. If that row does not exist, it uses the mock on-hand quantity.

## Topics

| Topic | Who writes it | Who reads it | Key |
| --- | --- | --- | --- |
| `retail.pos.v1` | Publisher | Projector | `storeId:sku` |
| `retail.inventory.v1` | Publisher | Projector | `sku` |
| `ops.exceptions.v1` | Projector | nobody yet | `exceptionId` |
| `ops.agent.commands.v1` | Console, after an approval | Command Reader in that process, group `opsbound-commands` | `commandId` |
| `ops.dlq.v1` | Projector and Command Reader | nobody yet; visible in Redpanda Console | original key |

Each record is an envelope: `id`, `type`, `source`, `time`, `data`. `time` is UTC. The command source is `opsbound://gateway`. The command name is the tool name, such as `DraftCollectionsEmail` or `ProposeReorder`.
