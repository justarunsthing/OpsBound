# Projection rules

The Projector reads `retail.pos.v1` and `retail.inventory.v1`. Two rules decide what happens to each record. The flow, sequence, and decision pictures are in [stock projection](diagrams/stock-projection.md).

## One event changes stock once

The event `id` is inserted into `ProcessedEvents` before `ProjectedStock` changes. That column is the primary key. A second delivery of the same id rolls the transaction back and leaves the quantity where it is.

A sale subtracts `qty`. A return adds `qty`. An inventory event adds `qtyDelta`. Quantity starts at 0 when the store and SKU have no row yet. Low stock is raised only when the quantity moves from 10 or more to below 10.

## A poison record is dead-lettered after five attempts

A record that still throws after `Projector:MaxAttempts` (default 5) is published to `ops.dlq.v1` and then its offset is committed. The next record can be read. The dead-letter key is the original record key. The envelope type is `ops.dlq.poison`, and `data` carries:

| Field | Meaning |
| --- | --- |
| `originalTopic` | Topic the record came from |
| `originalKey` | Kafka key of that record |
| `reason` | The last exception message |
| `attempts` | How many tries failed. This is 5 unless `MaxAttempts` was changed |
| `payload` | The original record body |

Each failed try is logged as a warning. The dead-letter itself is logged as an error. Redpanda Console shows the record under `ops.dlq.v1`. Nothing in this phase reads that topic back onto the original topic.

## Run the proof

```powershell
dotnet test tests/OpsBound.Tests --filter ProjectionRuleTests
dotnet test tests/OpsBound.Tests --filter ComposeProjectionTests
```

`ProjectionRuleTests` always runs. It applies one sale envelope twice and dead-letters a poison record on the fifth failure. `ComposeProjectionTests` publishes the same inventory event to Redpanda twice, applies it to Compose Postgres, and reads a poison record back from `ops.dlq.v1`. It skips when Postgres is not listening on `localhost:5433` or Redpanda is not listening on `localhost:19092`.
