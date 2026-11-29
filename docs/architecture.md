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

Diagrams: [Postgres store](diagrams/persistence-erd.md), [mock Business Central](diagrams/mock-bc-erd.md), [stock projection](diagrams/stock-projection.md).

## Project references

A class library compiles to a DLL. Gateway, MockBc, Web, Publisher, and Projector are the hosts you can start with `dotnet run`. An arrow below is a compile-time project reference. MockBc, Web, and Rag have none. Tests reference Contracts and MockBc.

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
  Tests --> Contracts
  Tests --> MockBc
```

| Project | Kind | What it does today |
| --- | --- | --- |
| Contracts | Library | Shared topic names, the event envelope, and `KafkaOptions`. Publisher and Projector bind the same `Kafka` section. |
| Persistence | Library | EF Core model, the `InitialCreate` migration, and `AddOpsBoundPersistence`. Gateway and Projector both open this database. |
| Agent | Library | Marker for the later tool loop. It references Contracts. |
| Rag | Library | Marker for later chunking and retrieval. It does not reference Persistence yet. |
| Gateway | Web host | Migrates the database on startup and serves `/health`. Chat, tools, and approvals come later. |
| Projector | Worker | Consumes POS and inventory events in group `opsbound-inventory`, updates `ProjectedStock` once per event id, and publishes low stock to `ops.exceptions.v1`. Poison messages go to `ops.dlq.v1` after 5 attempts. |
| Publisher | Worker | Writes `seed`, `burst-pos`, and `adjust-stock` to `retail.pos.v1` and `retail.inventory.v1`. With no command it stays idle. |
| MockBc | Web host | In-memory Business Central-shaped API for company `opsbound`. No database. |
| Web | Blazor host | Interactive Server shell. It does not call Gateway yet. |
| Tests | Test project | Contract tests, MockBc endpoint tests, Publisher message tests, and stock projection tests. |

## Topics

| Topic | Producers | Consumers | Key |
| --- | --- | --- | --- |
| `retail.pos.v1` | Publisher | Projector | `storeId:sku` or `orderId` |
| `retail.inventory.v1` | Publisher | Projector | `sku` |
| `ops.exceptions.v1` | Projector | Gateway, Blazor via API | `exceptionId` |
| `ops.agent.commands.v1` | Gateway after approval | Optional mock BC writer | `commandId` |
| `ops.dlq.v1` | Consumers on poison messages | Ops tooling | original key |

Records use a CloudEvents-style envelope: `id`, `type`, `source`, `time`, `data`. Samples and a JSON schema live in `contracts/events/`. Publisher and Projector bind one `Kafka` section. Locally that is `BootstrapServers` `localhost:19092` and `SecurityProtocol` `Plaintext`. A hosted Event Hubs endpoint uses the same keys with `SaslSsl`; `SaslPassword` stays outside the repo. The Projector consumes in group `opsbound-inventory` and skips an event id already stored in `ProcessedEvents`. Low stock is published when on-hand quantity crosses below 10. A record that still fails after 5 attempts is published to `ops.dlq.v1`. See [projection rules](projection-rules.md). Embeddings are a `vector(1536)` column on `Chunks`, not a separate table.
