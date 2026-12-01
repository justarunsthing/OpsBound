# OpsBound

A reusable .NET agent gateway and Blazor ops console that answers retail/ERP questions and proposes actions against mock Business Central data, driven by Kafka retail/ops events, with RAG citations, allow-listed tools, human approval, and full audit.

Business Central in this repo is a mock OData-shaped API. It is not Business Central, it does not use a Business Central license, and it is not Business Central Copilot. Local Kafka is Redpanda in Docker, not a production cluster.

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

Compose creates the five topics `retail.pos.v1`, `retail.inventory.v1`, `ops.exceptions.v1`, `ops.agent.commands.v1`, and `ops.dlq.v1`. Envelope samples are in `contracts/events/`. See `docs/architecture.md` for producers, consumers, partition keys, and which projects reference each other.

The console process consumes `retail.pos.v1` and `retail.inventory.v1` in group `opsbound-inventory`. A sale decreases stock and a return or receipt increases it. The same event id is applied once. When quantity crosses below `Projector:LowStockThreshold` (default 10), it writes an `Exceptions` row and publishes `ops.exceptions.v1`. A message that still fails after `Projector:MaxAttempts` (default 5) is published to `ops.dlq.v1` and logged. The same process consumes `ops.agent.commands.v1` in group `opsbound-commands`. It records each command id once in `AppliedCommands` and writes an audit row `command.applied`. A repeat of the same command id is skipped. It does not send the email, post a purchase order, or change stock. A message that still fails after five attempts goes to `ops.dlq.v1`.

`OpsBound.Projector` and `OpsBound.CommandReader` still start on their own if you want a separate process. Leave them stopped when the console is running, or the two consumers in one group will split the messages.

```powershell
dotnet run --project src/OpsBound.Projector
dotnet run --project src/OpsBound.CommandReader
```

Stock appears in `ProjectedStock`. Low-stock rows appear in `Exceptions`. The duplicate-event and dead-letter rules are described in [docs/projection-rules.md](docs/projection-rules.md). The flow and sequence pictures are in [docs/diagrams/stock-projection.md](docs/diagrams/stock-projection.md).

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

The console, Gateway, Projector, and Command Reader share that User Secrets id, so one `secrets.json` covers them. Health: http://localhost:5087/health. Diagrams are in `docs/diagrams/`.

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
