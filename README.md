# OpsBound

Built by Arun Pun, tailored for the senior software engineer role at Dynavics.

A shop-operations console. A question about an overdue invoice, or a sale that drops the stock, does not become an email or a purchase order by itself. The answer cites the written policy, and a person decides before anything is sent or ordered.

The hosted site is https://justarunsthing-opsbound.onrender.com/. The source is https://github.com/justarunsthing/OpsBound.

Business Central in this repo is a mock OData-shaped API. It is not Business Central, it does not use a Business Central license, and it is not Business Central Copilot. Local Kafka is Redpanda in Docker. The hosted broker is Redpanda Cloud.

## The problem

A person asks about the overdue Harbour Market invoice. Someone else rings up a sale that takes a shelf count from a safe level to below 10. Either one can turn into a message sent, or an order placed, before anyone has agreed.

The answer has to cite the written policy. A person has to decide. Until then, nothing is sent and nothing is ordered.

## How it is solved

One process serves the pages, the ops API, the mock shop routes, and both workers.

On the question path, chat searches four policy files, cites the files it used, and leaves one draft waiting. Approve writes one command to Kafka. The command reader records that command once. It does not send the email, post an order, or change stock. Reject writes an audit row and publishes nothing.

On the stock path, a sale is an event. The projector applies it once to a stock count. An exception appears only when the count crosses from 10 or more to below 10. A reorder drafted from that row also waits for approval. It does not post an order and it does not change the count.

Shop records are a mock Business Central API, not a tenant. The chat model is a script for one question, and the policy vectors are built from the words in each chunk until an Azure OpenAI key is set. Postgres, the Kafka log, the allow-list, the approval row, and the audit trail are the real path.

## Walk through it

Open the site and use **Reset the demo** before the first step. Confirm in the dialog. That clears chat, approvals, exceptions, audit, and stock, then loads the four policies and sets `SKU-100` to 22 and `SKU-200` to 80 at `STORE-01`. Decisions on this console are stored as `manager`.

1. **Reset.** Start from that ready slate. Policies are loaded, so a citation can name a file. Stock is the count the burst subtracts from.
2. **Chat.** Use the Harbour Market question, then Send. The reply names the policy files and customer `CUST-1001`, invoice `INV-2001`. The email is not sent. Any other sentence gets a short reply and no draft.
3. **Approvals, then Audit.** Approve publishes one command. The command reader records it once. Reject publishes nothing. Audit shows the citation, the decision, and `command.applied`, oldest first.
4. **Exceptions.** Run a POS burst. Two sales of 20 for `SKU-100` at `STORE-01`. The count crosses from 22 to 2, so one low-stock row appears. The second sale is already below 10, so it does not add another row. Propose a reorder drafts enough units to return the count to 10. That draft stays pending until someone approves it.

`POST /dev/reset` is the clear-only call, for a rehearsal that shows policy ingest and the seed as their own steps. It does not load policies or publish stock. The site button does both. Neither call deletes old Kafka records.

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
| Gateway | The ops routes the console maps. Still starts alone on port 5092 | Azure OpenAI chat is not connected |
| Agent | Eight allowed tools. Reads do not change anything. Drafts insert one `Pending` approval | `MockChatModel` answers one scripted question |
| Rag | One chunk per heading. 1536 numbers per chunk. Search returns the file name and the text | `MockEmbedder` while the Azure key is blank |
| Mock Business Central | Company `opsbound`: customers, invoices, items, orders. Served by the console at `/api/v2.0` | Fixed seed. No tenant and no licence. The project still starts alone on port 5242 |
| Persistence | Conversations, messages, tool calls, approvals, audit, projected stock, exceptions, documents, chunks | Local Compose Postgres on port 5433. The hosted site uses Neon |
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

A rejection writes the audit row and does not publish. A second decision on the same row is refused. The email is not sent. The scripted question is `Draft a chase email for the overdue Harbour Market invoice`.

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

## Local infra

Requires the .NET 10 SDK (see `global.json`) and Docker Desktop.

```powershell
docker compose -f deploy/docker-compose.yml up -d
dotnet build
dotnet test
```

GitHub Actions runs `dotnet test` on every push to `main` and on every pull request. Tests that need Postgres or Redpanda skip when those ports are closed, so that workflow does not start Docker.

The same compose file can start the app. One container serves the console, the ops API, and the mock Business Central routes, and it runs the Projector and Command Reader in that process. The Publisher stays a one-shot command.

```powershell
docker compose -f deploy/docker-compose.yml -f deploy/docker-compose.apps.yml up -d --build
```

The console is on port 5087. `GET /health` checks Postgres. `GET /alive` only checks that the process is up. In Development, ingest policies with `POST /dev/policies/ingest`. Inside that image the files are at `/policies` and at `docs/policies`. A hosted trial is described in [docs/azure-runbook.md](docs/azure-runbook.md) and is not created by CI. Logs go to the console through OpenTelemetry, with `event_id`, `conversationId`, and `approvalId` on the chat, approval, stock, and command lines.

| Service | Address | Notes |
| --- | --- | --- |
| Kafka (Redpanda) | `localhost:19092` | Inside Compose, brokers use `redpanda:9092`. Publisher and Projector read `Kafka:BootstrapServers` and `Kafka:SecurityProtocol` (`Plaintext`). |
| Redpanda Console | http://localhost:8080 | Topic browser |
| Postgres 16 + pgvector | `localhost:5433` | Database `opsbound`, user `opsbound`, password `opsbound`. Host port 5433 leaves a local Postgres on 5432 alone. |

The Postgres password is for local development only. Do not reuse it anywhere else. Setting names are listed in `.env.example`. The hosts do not load that file. The choices behind the broker, the vector store, and the console are in [docs/trade-offs.md](docs/trade-offs.md).

Compose creates the five topics. Envelope samples are in `contracts/events/`. See `docs/architecture.md` for producers, consumers, partition keys, and which projects reference each other.

The console process consumes `retail.pos.v1` and `retail.inventory.v1` in group `opsbound-inventory`. A sale decreases stock and a return or receipt increases it. The same event id is applied once. When quantity crosses below `Projector:LowStockThreshold` (default 10), it writes an `Exceptions` row and publishes `ops.exceptions.v1`. A message that still fails after `Projector:MaxAttempts` (default 5) is published to `ops.dlq.v1` and logged. The same process consumes `ops.agent.commands.v1` in group `opsbound-commands`. It records each command id once in `AppliedCommands` and writes an audit row `command.applied`. A repeat of the same command id is skipped. A message that still fails after five attempts goes to `ops.dlq.v1`.

`OpsBound.Projector` and `OpsBound.CommandReader` still start on their own if you want a separate process. Leave them stopped when the console is running, or the two consumers in one group will split the messages.

```powershell
dotnet run --project src/OpsBound.Projector
dotnet run --project src/OpsBound.CommandReader
```

Stock appears in `ProjectedStock`. Low-stock rows appear in `Exceptions`. The duplicate-event and dead-letter rules are described in [docs/projection-rules.md](docs/projection-rules.md). The flow pictures are in [docs/diagrams/stock-projection.md](docs/diagrams/stock-projection.md).

## Publisher

With Compose up, `OpsBound.Publisher` writes envelopes to Redpanda. A sale uses the key `storeId:sku` on `retail.pos.v1`. A stock change uses the key `sku` on `retail.inventory.v1`. With no command, the process stays idle.

```powershell
dotnet run --project src/OpsBound.Publisher -- seed
dotnet run --project src/OpsBound.Publisher -- burst-pos --sku SKU-100 --qty 2
dotnet run --project src/OpsBound.Publisher -- adjust-stock --sku SKU-100 --qty 20
```

`seed` publishes a receipt of 24 for `SKU-100`, a receipt of 80 for `SKU-200`, and sale `SO-1001` for 2 of `SKU-100`, all at `STORE-01`. `burst-pos` accepts `--count` (default 1) and `--store`. `adjust-stock` accepts `--store` and `--reason` (default `adjust`); `--qty` is the stock delta and may be negative. Records show up in Redpanda Console. Stock tables do not change until the Projector consumes them.

Stop the stack with `docker compose -f deploy/docker-compose.yml down`. Add `-v` to drop the local volumes.

## Mock Business Central

The console serves the mock shop routes for company `opsbound` at http://localhost:5087/api/v2.0/companies/opsbound/customers. There is no Business Central license and no connection to a real tenant. `OpsBound.MockBc` still starts alone when you want Scalar:

```powershell
dotnet run --project src/OpsBound.MockBc
```

| | |
| --- | --- |
| API | http://localhost:5242/api/v2.0/companies/opsbound/customers |
| Health | http://localhost:5242/health |
| Scalar | http://localhost:5242/scalar |

Resources: `customers`, `salesInvoices` (`status`, `overdue`), `items`, `items/{number}/inventory`, `salesOrders`. Seed identities include `CUST-1001`, `INV-2001`, `SKU-100`, `STORE-01`, and `SO-1001`.

## Database

The console applies EF Core migrations on startup. The initial migration enables the `pgvector` `vector` extension and creates conversations, messages, tool invocations, approvals, audit events, processed events, projected stock, exceptions, documents, and chunks. Document and chunk rows stay empty until policy text is ingested. `Chunk.Embedding` is `vector(1536)`.

The database password is not stored in the repo. Put the Compose connection string in User Secrets once. `secrets.json` stays outside the project.

```powershell
dotnet user-secrets set "ConnectionStrings:OpsBound" "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound" --project src/OpsBound.Web
dotnet tool restore
dotnet ef database update --project src/OpsBound.Persistence
dotnet run --project src/OpsBound.Web --launch-profile http
```

The console, Gateway, Projector, and Command Reader share that User Secrets id, so one `secrets.json` covers them. Health: http://localhost:5087/health. Further diagrams are in `docs/diagrams/`.

An embedding key is optional. With no Azure OpenAI settings, a chunk is embedded locally from its words. To use `text-embedding-3-small` instead, set these in the same User Secrets. The key is not written into the repo.

```powershell
dotnet user-secrets set "AzureOpenAI:Endpoint" "https://YOUR-RESOURCE.openai.azure.com/" --project src/OpsBound.Web
dotnet user-secrets set "AzureOpenAI:ApiKey" "<key>" --project src/OpsBound.Web
dotnet user-secrets set "AzureOpenAI:Deployment" "text-embedding-3-small" --project src/OpsBound.Web
```

With the console running in Development, ingest the policies and search them. Postgres must be up. The same file ingested again replaces its chunks instead of adding a second copy. `POST /dev/reset` clears the demo tables when `Demo:ResetKey` is set and the request header `X-Demo-Reset` matches it. An empty key makes that route return 404. It does not load policies or publish stock. The Reset button on the site asks for confirmation, then clears those tables, loads the four policies, and publishes the stock seed. It does not use the header. Neither call deletes old Kafka records. The button waits until `SKU-100` is 22 and `SKU-200` is 80. Mock shop records are fixed in memory and are not part of either call.

```powershell
Invoke-RestMethod -Method Post http://localhost:5087/dev/policies/ingest
Invoke-RestMethod "http://localhost:5087/dev/policies/search?q=which customer is on credit hold"
```

`POST /chat` uses a mock model. It answers one question: draft a chase for the overdue Harbour Market invoice. The model searches the policies, cites the matching file, and writes one Pending approval. It does not send the email. Ingest the policies first, or the citation will be empty.

```powershell
Invoke-RestMethod -Method Post http://localhost:5087/api/chat -ContentType "application/json" -Body '{"message":"Draft a chase email for the overdue Harbour Market invoice"}'
```

`GET /approvals` lists pending drafts. `POST /approvals/{id}` records the decision. `Approved` publishes one `ops.agent.command` record. `Rejected` writes an audit row and publishes nothing. Redpanda must be up for an approval to publish. The Command Reader in the same process records that command. `GET /exceptions` lists open exception rows, newest first. On the Exceptions page, **Run a POS burst** publishes two sales of 20 for `SKU-100` at `STORE-01`. **Propose a reorder** drafts enough units to bring that count back to 10, and only after stock has gone below 10. The draft stays pending until it is approved. `GET /audit` lists audit rows from oldest to newest. Optional `take` caps either list. The default is 50 and the cap is 200.

```powershell
Invoke-RestMethod http://localhost:5087/api/approvals
Invoke-RestMethod http://localhost:5087/api/exceptions
Invoke-RestMethod http://localhost:5087/api/audit
Invoke-RestMethod -Method Post http://localhost:5087/api/approvals/APPROVAL-ID -ContentType "application/json" -Body '{"status":"Approved","decidedBy":"manager"}'
```

To browse the tables, register a second server in pgAdmin. Leave any existing PostgreSQL server on port 5432. The OpsBound server is host `localhost`, port `5433`, database `opsbound`, username `opsbound`, password `opsbound`. The tables are under `opsbound` → Schemas → `public`.

To stop for the day, press Ctrl+C in the console terminal, then run `docker compose -f deploy/docker-compose.yml down`. Omit `-v` so the database volume remains. Next session: start Docker, run `docker compose -f deploy/docker-compose.yml up -d`, then start the console again. The User Secrets entry persists, and startup reports the database is already up to date.
