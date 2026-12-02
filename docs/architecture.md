# OpsBound architecture

ERP-adjacent agent gateway. Business Central is mocked. Kafka is on the path: produce, project, exception, then a gated agent proposal.

Local broker is Redpanda in Docker Compose. Hosted environments use Azure Event Hubs (Kafka protocol) with the same topic names and the same Confluent.Kafka client. Azure AI Search is not part of this build.

## Components

| Component | Responsibility |
| --- | --- |
| OpsBound.Web | The process to run. Blazor console, ops API, mock shop routes, Projector, and Command Reader |
| OpsBound.Gateway | Ops routes mapped by the console. Still runnable alone |
| OpsBound.Agent | Prompt and tool loop. Mutating tools stop at approval |
| OpsBound.Rag | Chunk, embed, and retrieve policy docs with citations |
| OpsBound.MockBc | OData-shaped customers, invoices, items, stock, orders |
| OpsBound.Contracts | Event envelope, topic names, and the shared Kafka options |
| OpsBound.Persistence | EF Core model for Gateway and Projector, including pgvector embeddings |
| OpsBound.Publisher | Seed and burst POS and inventory events |
| OpsBound.Projector | Consume Kafka, update projected stock, emit exceptions |
| OpsBound.CommandReader | Read approved commands and record each one once |

Local ports: Kafka `localhost:19092`, Redpanda Console `http://localhost:8080`, Postgres `localhost:5433` (container port 5432).

Written dates use the British form, such as 29 November 2026. A short date formats as `dd/MM/yyyy`. Timestamps are UTC. An event envelope carries an RFC3339 timestamp with offset `+00:00`.

Diagrams: [system layers and workflows](diagrams/system-architecture.md), [Postgres store](diagrams/persistence-erd.md), [mock Business Central](diagrams/mock-bc-erd.md), [stock projection](diagrams/stock-projection.md).

## Project references

A class library compiles to a DLL. The console is the process to run for a hosted site: it serves the Blazor pages, the ops API, and the mock Business Central routes, and it hosts the Projector and Command Reader. Gateway, MockBc, Publisher, Projector, and CommandReader still start with `dotnet run` when you want that process alone. An arrow below is a compile-time project reference. Web references Gateway, MockBc, Projector, and CommandReader. Rag references Contracts and Persistence. MockBc references Contracts for the UTC clock and the British date format. Tests reference Contracts, MockBc, Rag, and Agent.

```mermaid
flowchart LR
  subgraph libraries [Class libraries]
    Contracts
    Persistence
    Agent
    Rag
  end
  subgraph hosts [Runnable hosts]
    Gateway
    Projector
    CommandReader
    Publisher
    MockBc
    Web
  end
  Web --> Contracts
  Web --> Gateway
  Web --> MockBc
  Web --> Projector
  Web --> CommandReader
  Gateway --> Contracts
  Gateway --> Persistence
  Projector --> Contracts
  Projector --> Persistence
  CommandReader --> Contracts
  CommandReader --> Persistence
  Publisher --> Contracts
  Agent --> Contracts
  Agent --> Persistence
  Agent --> Rag
  MockBc --> Contracts
  Rag --> Contracts
  Rag --> Persistence
  Gateway --> Rag
  Gateway --> Agent
  Tests --> Contracts
  Tests --> MockBc
  Tests --> Rag
  Tests --> Agent
  Tests --> Gateway
```

| Project | Kind | What it does today |
| --- | --- | --- |
| Contracts | Library | Shared topic names, the event envelope, `KafkaOptions`, and the British date format. Timestamps are UTC. Publisher and Projector bind the same `Kafka` section. |
| Persistence | Library | EF Core model, the migrations, and `AddOpsBoundPersistence`. The console opens this database. Gateway, Projector, and CommandReader do too when started alone. |
| Agent | Library | Allow-list of eight tools. The five read tools call Mock Business Central, projected stock, and policy search. A draft writes one Pending approval. `POST /chat` is run by `ChatSession` and the mock model. Approving that row publishes one command. Rejecting it does not. |
| Rag | Library | Splits a policy on its headings, turns each chunk into 1536 numbers, and stores the chunk and vector. Search returns the nearest file name and snippet. |
| Gateway | Web host | Migrates the database on startup and serves `/health`. `POST /chat` asks the mock model, which searches policies and can leave a pending draft. `GET /approvals` lists those rows. `POST /approvals/{id}` records Approved or Rejected. Approved publishes one record to `ops.agent.commands.v1`. `GET /exceptions` lists open exception rows. `GET /audit` lists audit rows in time order. In Development it also ingests policies at `POST /dev/policies/ingest` and searches them at `GET /dev/policies/search`. |
| Projector | Worker | Consumes POS and inventory events in group `opsbound-inventory`, updates `ProjectedStock` once per event id, and publishes low stock to `ops.exceptions.v1`. Poison messages go to `ops.dlq.v1` after 5 attempts. |
| CommandReader | Worker | Consumes `ops.agent.commands.v1` in group `opsbound-commands`. Records each command id once and writes audit kind `command.applied`. Does not send mail, post an order, or change stock. |
| Publisher | Worker | Writes `seed`, `burst-pos`, and `adjust-stock` to `retail.pos.v1` and `retail.inventory.v1`. With no command it stays idle. |
| MockBc | Web host | In-memory Business Central-shaped API for company `opsbound`. No database. An invoice is overdue on the UTC date. |
| Web | Blazor host | Interactive Server console on port 5087. The same process serves the ops API and `/api/v2.0` mock Business Central routes, and it runs the Projector and Command Reader. With `Gateway:BaseUrl` and `MockBc:BaseUrl` empty, those HTTP calls stay on this process. The process acts as role `Operator` for `manager`. Exceptions can publish a POS burst and draft a reorder that stays pending. |
| Tests | Test project | Contract tests, MockBc endpoint tests, Publisher message tests, and stock projection tests. |

## Topics

| Topic | Who writes it today | Who reads it today | Key |
| --- | --- | --- | --- |
| `retail.pos.v1` | Publisher | Projector | `storeId:sku` |
| `retail.inventory.v1` | Publisher | Projector | `sku` |
| `ops.exceptions.v1` | Projector | nobody yet | `exceptionId` |
| `ops.agent.commands.v1` | Gateway, after an approval | CommandReader | `commandId` |
| `ops.dlq.v1` | Projector and Command Reader | nobody yet; visible in Redpanda Console | original key |

`orderId` is a field on the sale payload. The Publisher does not use it as the Kafka key. Gateway is the later reader of `ops.exceptions.v1`. Gateway writes `ops.agent.commands.v1` when a person approves a proposal. The Command Reader records that command. A rejection writes an audit row and does not publish.

Records use a CloudEvents-style envelope: `id`, `type`, `source`, `time`, `data`. Samples and a JSON schema live in `contracts/events/`. Publisher and Projector bind one `Kafka` section. Locally that is `BootstrapServers` `localhost:19092` and `SecurityProtocol` `Plaintext`. A hosted Event Hubs endpoint uses the same keys with `SaslSsl`; `SaslPassword` stays outside the repo. The Projector consumes in group `opsbound-inventory` and skips an event id already stored in `ProcessedEvents`. Low stock is published when on-hand quantity crosses below 10. A record that still fails after 5 attempts is published to `ops.dlq.v1`. See [projection rules](projection-rules.md) and [stock projection](diagrams/stock-projection.md).

## Documents

`Documents` and `Chunks` are already in the database. A chunk belongs to one document. `Chunk.Embedding` is `vector(1536)`, the size of `text-embedding-3-small`. There is no separate embeddings table. Both tables are empty. The synthetic policies are `docs/policies/collections.md`, `reorder.md`, `returns.md`, and `credit-hold.md`. `OpsBound.Rag` splits each file where a heading starts. The heading and the paragraphs under it are one chunk, numbered from 0. Each chunk is turned into 1536 numbers and stored on `Chunks.Embedding`. Running ingest again for the same file name replaces that file’s chunks. Search embeds the question with the same embedder and returns the nearest chunks, default 3, each with the file name and the chunk text. The mock embedder is used when `AzureOpenAI:Endpoint` or `AzureOpenAI:ApiKey` is blank. When both are set, embeddings go to Azure first; a failed call (for example a missing deployment) uses the mock embedder for the rest of the process. Azure AI Search is not part of this build.
