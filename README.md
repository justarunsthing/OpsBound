# OpsBound

A shop-operations console. A question about an overdue invoice, or a sale that drops the stock, does not become an email or a purchase order by itself. The answer cites the written policy, and a person decides before anything is sent or ordered.

The Render demo is offline because the Redpanda Cloud trial ended. The app still runs locally with Docker Redpanda and Postgres.

Business Central in this repo is a mock OData-shaped API. It is not Business Central, it does not use a Business Central license, and it is not Business Central Copilot. Local Kafka is Redpanda in Docker.

## The problem

A person asks about the overdue Harbour Market invoice. Someone else rings up a sale that takes a shelf count from a safe level to below 10. Either one can turn into a message sent, or an order placed, before anyone has agreed.

The answer has to cite the written policy. A person has to decide. Until then, nothing is sent and nothing is ordered.

## How it is solved

One process serves the pages, the ops API, the mock shop routes, and both workers.

On the question path, chat searches four policy files, cites the files it used, and leaves one draft waiting. Approve writes one command to Kafka. The command reader records that command once. It does not send the email, post an order, or change stock. Reject writes an audit row and publishes nothing.

On the stock path, a sale is an event. The projector applies it once to a stock count. An exception appears only when the count crosses from 10 or more to below 10. A reorder drafted from that row also waits for approval. It does not post an order and it does not change the count.

Shop records are a mock Business Central API, not a tenant. The chat model is a script for one question. Azure OpenAI is being worked on for this chat. Policy vectors are built from the words in each chunk until an Azure OpenAI key is set. Postgres, the Kafka log, the allow-list, the approval row, and the audit trail are the real path.

## Walk through it

Open the site and use **Reset the demo** before the first step. Confirm in the dialog. That clears chat, approvals, exceptions, audit, and stock, then loads the four policies and sets `SKU-100` to 22 and `SKU-200` to 80 at `STORE-01`. Decisions on this console are stored as `manager`.

1. **Reset.** Start from that ready slate. Policies are loaded, so a citation can name a file. Stock is the count the burst subtracts from.
2. **Chat.** Azure OpenAI is being worked on, so use the Harbour Market question, then Send. The reply names the policy files and customer `CUST-1001`, invoice `INV-2001`. The email is not sent. Any other sentence gets a short reply and no draft.
3. **Approvals, then Audit.** Approve publishes one command. The command reader records it once. Reject publishes nothing. Audit shows the citation, the decision, and `command.applied`, oldest first.
4. **Exceptions.** Run a POS burst. Two sales of 20 for `SKU-100` at `STORE-01`. The count crosses from 22 to 2, so one low-stock row appears. The second sale is already below 10, so it does not add another row. Propose a reorder on that row drafts enough units to return the count to 10. That draft stays pending until someone approves it.

`POST /dev/reset` is the clear-only call, for a rehearsal that shows policy ingest and the seed as their own steps. It does not load policies or publish stock. The site button does both. Neither call deletes old Kafka records.

## Recorded walkthrough

These screenshots were captured on 30 December 2026 from the local console, with Docker Redpanda and Postgres.

1. **Reset.** Confirm Reset. The dialog reports that the four policies are loaded, `SKU-100` is 22, and `SKU-200` is 80.

![Reset dialog after the demo is ready](docs/screenshots/reset.png)

2. **Chat.** Use the Harbour Market question, then Send. The reply cites the policy files and leaves a draft for `CUST-1001`, invoice `INV-2001`.

![Chat reply and citations for the Harbour Market question](docs/screenshots/chat-harbour-market.png)

3. **Approvals, then Audit.** Approve the draft. Audit shows `policy.cited`, `approval.approved`, and `command.applied`, oldest first.

![Audit rows for the citation, the approval, and the applied command](docs/screenshots/audit.png)

4. **Exceptions.** Run a POS burst. One low-stock row appears for `SKU-100`. Propose a reorder on that row. The draft stays pending.

![Low-stock exception after the POS burst, with a pending reorder](docs/screenshots/exceptions.png)

## System design

```mermaid
flowchart TB
  person["Person"]
  console["OpsBound.Web. Pages, ops API, mock shop routes, Projector, Command Reader"]
  agent["Agent. Allow-list, read tools, drafts, mock chat, approval decision"]
  rag["Rag. Split a policy on headings, embed each chunk, search the nearest"]
  db["Postgres. pgvector. Approvals, audit, stock, policy chunks"]
  broker["Redpanda. Five topics"]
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
| Gateway | The ops routes the console maps. Still starts alone on port 5092 | Azure OpenAI chat is being worked on |
| Agent | Eight allowed tools. Reads do not change anything. Drafts insert one `Pending` approval | `MockChatModel` answers one scripted question while Azure OpenAI chat is being worked on |
| Rag | One chunk per heading. 1536 numbers per chunk. Search returns the file name and the text | `MockEmbedder` while the Azure key is blank |
| Mock Business Central | Company `opsbound`: customers, invoices, items, orders. Served by the console at `/api/v2.0` | Fixed seed. No tenant and no licence. The project still starts alone on port 5242 |
| Persistence | Conversations, messages, tool calls, approvals, audit, projected stock, exceptions, documents, chunks | Local Compose Postgres on port 5433 |
| Contracts | Topic names, the event envelope, UTC timestamps, British date format | Shared by every host |
| Publisher | Writes POS and inventory events | Does not update stock itself. Stays a one-shot command |
| Projector | Inside the console. Group `opsbound-inventory`. Applies each event id once. Raises low stock when the count crosses below 10 | Leave the standalone Projector stopped while the console is running |
| Command Reader | Inside the console. Group `opsbound-commands`. Records each approved command once | Does not send mail, post an order, or change stock |
| Redpanda | Keeps the five topics | Local stand-in for Event Hubs. Same topic names |

## Sequence: question to command

```mermaid
sequenceDiagram
  actor Visitor
  participant Console
  participant Rag
  participant Postgres
  participant Redpanda
  participant Projector
  participant CommandReader

  Visitor->>Console: Reset the demo
  Console->>Postgres: Clear the demo tables
  Console->>Rag: Load the four policies
  Rag->>Postgres: Chunks and vectors
  Console->>Redpanda: Stock seed
  Redpanda->>Projector: Receipts and sale SO-1001
  Projector->>Postgres: SKU-100 is 22, SKU-200 is 80

  Visitor->>Console: Send the Harbour Market question
  Console->>Rag: SearchPolicies
  Rag->>Postgres: Nearest chunks
  Rag-->>Console: collections.md
  Console->>Postgres: DraftCollectionsEmail, status Pending
  Console-->>Visitor: Reply cites the file and the approval id

  Visitor->>Console: Approve
  Console->>Postgres: Status, who, UTC time, audit row
  Console->>Redpanda: ops.agent.commands.v1
  Redpanda->>CommandReader: The command
  CommandReader->>Postgres: command.applied, once
```

A rejection writes the audit row and does not publish. A second decision on the same row is refused. The email is not sent. The scripted question is `Draft a chase email for the overdue Harbour Market invoice`. Azure OpenAI is being worked on for this chat.

## Sequence: sale to exception

This path does not go through chat. The Exceptions page publishes two sales. The projector inside the console is the reader of the retail topics.

```mermaid
flowchart LR
  burst["POS burst"]
  pos["retail.pos.v1"]
  proj[Projector]
  stock[ProjectedStock]
  ex["Exceptions row"]
  topic["ops.exceptions.v1"]
  draft["Pending reorder"]

  burst --> pos --> proj
  proj --> stock
  proj --> ex
  proj --> topic
  ex --> draft
```

From 22, the first sale of 20 lands on 2 and writes the only exception. The second sale lands on −18 and does not write another, because the count was already below 10. Propose a reorder drafts 28 units, enough to return the count to 10. The draft stays pending. Approving it publishes one command. It does not post an order and it does not change the count.

A sale subtracts quantity. A return or a stock adjustment adds quantity. The same event id does not move the count twice. After five failed attempts the record goes to `ops.dlq.v1` and is not replayed. Nothing reads `ops.exceptions.v1` or `ops.dlq.v1`. The Exceptions page reads the database row.

| Topic | Who writes it | Who reads it | Key |
| --- | --- | --- | --- |
| `retail.pos.v1` | Publisher, and the Exceptions burst | Projector | `storeId:sku` |
| `retail.inventory.v1` | Publisher | Projector | `sku` |
| `ops.exceptions.v1` | Projector | nobody yet | `exceptionId` |
| `ops.agent.commands.v1` | Console, after an approval | Command Reader, group `opsbound-commands` | `commandId` |
| `ops.dlq.v1` | Projector and Command Reader | nobody yet | original key |

Each record is an envelope: `id`, `type`, `source`, `time`, `data`. `time` is UTC. The command source is `opsbound://gateway`. The command name is the tool name, such as `DraftCollectionsEmail` or `ProposeReorder`.

`GetStockLevel` prefers `ProjectedStock`. If that row does not exist, it uses the mock on-hand quantity.
