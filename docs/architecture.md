# OpsBound architecture

ERP-adjacent agent gateway. Business Central is mocked. Kafka is on the path: produce, project, exception, then a gated agent proposal.

Local broker is Redpanda in Docker Compose. Hosted environments use Azure Event Hubs (Kafka protocol) with the same topic names and the same Confluent.Kafka client. Azure AI Search is not part of this build.

## Components

| Component | Responsibility |
| --- | --- |
| OpsBound.Web | Blazor Interactive Server ops console |
| OpsBound.Gateway | Chat, tool dispatch, approvals, audit APIs |
| OpsBound.Agent | Prompt and tool loop. Mutating tools stop at approval |
| OpsBound.Rag | Chunk, embed, and retrieve policy docs with citations |
| OpsBound.MockBc | OData-shaped customers, invoices, items, stock, orders |
| OpsBound.Contracts | Event envelope, topic names, and the shared Kafka options |
| OpsBound.Persistence | EF Core model for Gateway and Projector, including pgvector embeddings |
| OpsBound.Publisher | Seed and burst POS and inventory events |
| OpsBound.Projector | Consume Kafka, update projected stock, emit exceptions |

Local ports: Kafka `localhost:19092`, Redpanda Console `http://localhost:8080`, Postgres `localhost:5433` (container port 5432).

Written dates use the British form, such as 29 November 2026. A short date formats as `dd/MM/yyyy`. The shop day and the timestamps stored by the Publisher and Projector use `Europe/London`. In winter the offset is `+00:00`. In summer it is `+01:00`. An event envelope still carries an RFC3339 timestamp.

Diagrams: [Postgres store](diagrams/persistence-erd.md), [mock Business Central](diagrams/mock-bc-erd.md), [stock projection](diagrams/stock-projection.md).

## Project references

A class library compiles to a DLL. Gateway, MockBc, Web, Publisher, and Projector are the hosts you can start with `dotnet run`. An arrow below is a compile-time project reference. Web and Rag have none. MockBc references Contracts for the London clock. Tests reference Contracts and MockBc.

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
    Publisher
    MockBc
    Web
  end
  Gateway --> Contracts
  Gateway --> Persistence
  Projector --> Contracts
  Projector --> Persistence
  Publisher --> Contracts
  Agent --> Contracts
  MockBc --> Contracts
  Tests --> Contracts
  Tests --> MockBc
```

| Project | Kind | What it does today |
| --- | --- | --- |
| Contracts | Library | Shared topic names, the event envelope, `KafkaOptions`, and the London clock. Publisher and Projector bind the same `Kafka` section. |
| Persistence | Library | EF Core model, the `InitialCreate` migration, and `AddOpsBoundPersistence`. Gateway and Projector both open this database. |
| Agent | Library | Marker for the later tool loop. It references Contracts. |
| Rag | Library | Marker for later chunking and retrieval. It does not reference Persistence yet. |
| Gateway | Web host | Migrates the database on startup and serves `/health`. Chat, tools, and approvals come later. |
| Projector | Worker | Consumes POS and inventory events in group `opsbound-inventory`, updates `ProjectedStock` once per event id, and publishes low stock to `ops.exceptions.v1`. Poison messages go to `ops.dlq.v1` after 5 attempts. |
| Publisher | Worker | Writes `seed`, `burst-pos`, and `adjust-stock` to `retail.pos.v1` and `retail.inventory.v1`. With no command it stays idle. |
| MockBc | Web host | In-memory Business Central-shaped API for company `opsbound`. No database. An invoice is overdue on the London date. |
| Web | Blazor host | Interactive Server shell. It does not call Gateway yet. |
| Tests | Test project | Contract tests, MockBc endpoint tests, Publisher message tests, and stock projection tests. |

## Topics

| Topic | Who writes it today | Who reads it today | Key |
| --- | --- | --- | --- |
| `retail.pos.v1` | Publisher | Projector | `storeId:sku` |
| `retail.inventory.v1` | Publisher | Projector | `sku` |
| `ops.exceptions.v1` | Projector | nobody yet | `exceptionId` |
| `ops.agent.commands.v1` | nobody yet | nobody yet | `commandId` |
| `ops.dlq.v1` | Projector | nobody yet; visible in Redpanda Console | original key |

`orderId` is a field on the sale payload. The Publisher does not use it as the Kafka key. Gateway is the later reader of `ops.exceptions.v1`. Gateway is the later writer of `ops.agent.commands.v1`, after a person approves a proposal.

Records use a CloudEvents-style envelope: `id`, `type`, `source`, `time`, `data`. Samples and a JSON schema live in `contracts/events/`. Publisher and Projector bind one `Kafka` section. Locally that is `BootstrapServers` `localhost:19092` and `SecurityProtocol` `Plaintext`. A hosted Event Hubs endpoint uses the same keys with `SaslSsl`; `SaslPassword` stays outside the repo. The Projector consumes in group `opsbound-inventory` and skips an event id already stored in `ProcessedEvents`. Low stock is published when on-hand quantity crosses below 10. A record that still fails after 5 attempts is published to `ops.dlq.v1`. See [projection rules](projection-rules.md) and [stock projection](diagrams/stock-projection.md).

## Documents

`Documents` and `Chunks` are already in the database. A chunk belongs to one document. `Chunk.Embedding` is `vector(1536)`, the size of `text-embedding-3-small`. There is no separate embeddings table. Both tables are empty. The synthetic policies are `docs/policies/collections.md`, `reorder.md`, `returns.md`, and `credit-hold.md`. `OpsBound.Rag` does not chunk, embed, or search yet. Azure AI Search is not part of this build.
