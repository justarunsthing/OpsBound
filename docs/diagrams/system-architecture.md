# System architecture

OpsBound is a layered shop-operations service. A person asks Gateway a question. The agent may read mock shop data, search the policy files, and leave a draft waiting. A person approves or rejects that draft. Only an approval is written to Kafka.

Two things are stand-ins on purpose. Shop records come from Mock Business Central, not a tenant. The chat model is a script for one question, and policy vectors are built from the words in each chunk, until an Azure OpenAI key is set. Postgres, Redpanda, the allow-list, the approval row, and the Kafka envelopes are the real path.

## Layers

```mermaid
flowchart TB
  caller["Caller: PowerShell today. Blazor Web calls nothing yet"]
  gateway["Gateway :5092. Health, chat, approvals, exceptions, audit, policy ingest and search"]
  agent["Agent. Allow-list, read tools, drafts, mock chat, approval decision"]
  rag["Rag. Split a policy on headings, embed each chunk, search the nearest"]
  mockbc["Mock Business Central :5242. In-memory customers, invoices, stock, orders"]
  db["Postgres :5433. pgvector. Approvals, audit, stock, policy chunks"]
  broker["Redpanda :19092. Five topics. Console on :8080"]
  publisher["Publisher. seed, burst-pos, adjust-stock. Does not touch Postgres"]
  projector["Projector. Group opsbound-inventory. Updates projected stock"]

  caller --> gateway
  gateway --> agent
  agent --> rag
  agent --> mockbc
  agent --> db
  rag --> db
  gateway --> broker
  publisher --> broker
  broker --> projector
  projector --> db
  projector --> broker
```

| Layer | What it does | What stands in today |
| --- | --- | --- |
| Web | Blazor Interactive Server shell | It does not call Gateway |
| Gateway | HTTP API. Migrates Postgres on startup | Azure OpenAI chat is not connected |
| Agent | Eight allowed tools. Reads do not change anything. Drafts insert one `Pending` approval | `MockChatModel` answers one scripted question |
| Rag | One chunk per heading. 1536 numbers per chunk. Search returns the file name and the text | `MockEmbedder` while the Azure key is blank |
| Mock Business Central | Company `opsbound`: customers, invoices, items, orders | Fixed seed. No tenant and no licence |
| Persistence | Conversations, messages, tool calls, approvals, audit, projected stock, exceptions, documents, chunks | Compose Postgres on port 5433 |
| Contracts | Topic names, the event envelope, UTC timestamps, British date format | Shared by every host |
| Publisher | Writes POS and inventory events | Does not update stock itself |
| Projector | Applies each event id once. Raises low stock when the count crosses below 10. Parks poison on the dead-letter topic | Nobody reads `ops.exceptions.v1` yet |
| Redpanda | Keeps the five topics | Local stand-in for Event Hubs. Same topic names |

## Workflow: question to command

This is the path that runs today. Ingest the four policies first, or the citation is empty.

```mermaid
sequenceDiagram
  actor Person
  participant Gateway
  participant MockModel
  participant Rag
  participant Postgres
  participant Redpanda

  Person->>Gateway: POST /dev/policies/ingest
  Gateway->>Rag: Split each policy on its headings
  Rag->>Postgres: Store chunks and 1536-number vectors

  Person->>Gateway: POST /chat with the Harbour Market question
  Gateway->>MockModel: One scripted question
  MockModel->>Rag: SearchPolicies
  Rag->>Postgres: Nearest chunks
  Rag-->>MockModel: collections.md
  MockModel->>Postgres: DraftCollectionsEmail, status Pending
  Gateway-->>Person: Reply cites collections.md and returns the approval id

  Person->>Gateway: GET /approvals
  Gateway-->>Person: The pending chase

  Person->>Gateway: POST /approvals/{id} Approved
  Gateway->>Postgres: Status, who, UTC time, audit row
  Gateway->>Redpanda: ops.agent.commands.v1
  Note over Redpanda: CommandReader records the command. It does not send mail or post an order.
```

A rejection writes the audit row and does not publish. A second decision on the same row is refused. The email is not sent.

The scripted question is: `Draft a chase email for the overdue Harbour Market invoice`. Any other sentence gets a short reply and no draft.

## Workflow: shop event to stock

This path does not go through chat. The Publisher writes an envelope. The Projector is the only reader of the two retail topics.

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
| `ops.agent.commands.v1` | Gateway, after an approval | CommandReader, group `opsbound-commands` | `commandId` |
| `ops.dlq.v1` | Projector | nobody yet; visible in Console | original key |

Each record is an envelope: `id`, `type`, `source`, `time`, `data`. `time` is UTC. The command source is `opsbound://gateway`. The command name is the tool name, such as `DraftCollectionsEmail` or `ProposeReorder`.
