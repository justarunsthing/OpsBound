# Stock projection

How a shop-floor event becomes an on-hand count. The Publisher writes one envelope. The Projector, in group `opsbound-inventory`, reads `retail.pos.v1` and `retail.inventory.v1` and updates Postgres. Rules are in [projection rules](../projection-rules.md).

A sale subtracts `qty`. A return adds `qty`. A delivery or adjustment adds `qtyDelta`. The count starts at 0 for a new store and SKU. Low stock is raised when the count moves from 10 or more to below 10. The exception topic is written here. A later phase reads it.

## Business flow

```mermaid
flowchart TD
  sale[Sale or return]
  receipt[Delivery or stock adjustment]
  pub[Publisher writes one envelope]
  pos["retail.pos.v1 key storeId:sku"]
  inv["retail.inventory.v1 key sku"]
  proj[Projector group opsbound-inventory]
  seen[Store the event id in ProcessedEvents]
  stock[Set ProjectedStock for that store and SKU]
  line{Count moved from 10 or more to below 10?}
  alert[Write Exceptions and publish ops.exceptions.v1]
  hold[Leave Exceptions unchanged]
  park[After 5 failed tries publish ops.dlq.v1]

  sale --> pub
  receipt --> pub
  pub --> pos
  pub --> inv
  pos --> proj
  inv --> proj
  proj --> seen
  seen --> stock
  stock --> line
  line -->|yes| alert
  line -->|no| hold
  proj -->|record still cannot be applied| park
```

## One record, in order

The Projector stores the event id before it changes the count. A second delivery of that id rolls back and leaves the quantity where it is. The offset is committed either way, so the next record can be read.

```mermaid
sequenceDiagram
  participant Publisher
  participant Topic as retail.inventory.v1
  participant Projector
  participant Db as Postgres

  Publisher->>Topic: Receipt plus 24, id evt-inv-seed-sku-100, key SKU-100
  Projector->>Topic: Read the record
  Projector->>Db: Insert ProcessedEvents
  Projector->>Db: Set STORE-01 SKU-100 to 24
  Projector->>Topic: Commit the offset
  Note over Projector,Db: The same id is delivered again
  Projector->>Db: Insert ProcessedEvents finds the id, roll back
  Projector->>Topic: Commit the offset, quantity stays 24
```

A sale uses `retail.pos.v1` and the key `storeId:sku`. The same steps apply. This sale is the proof case, starting from 24 on hand. It is a different event from seed sale `SO-1001`.

```mermaid
sequenceDiagram
  participant Publisher
  participant Topic as retail.pos.v1
  participant Projector
  participant Db as Postgres
  participant Ex as ops.exceptions.v1

  Note over Db: STORE-01 SKU-100 is 24, which is above 10
  Publisher->>Topic: Sale qty 20, id evt-pos-once, key STORE-01:SKU-100
  Projector->>Topic: Read the record
  Projector->>Db: Insert ProcessedEvents
  Projector->>Db: Set the count to 4
  Projector->>Db: Insert Exceptions
  Projector->>Ex: ops.exception.low-stock-detected
  Projector->>Topic: Commit the offset
  Note over Projector,Db: The same sale id is delivered again
  Projector->>Db: Insert finds the id, roll back
  Note over Db: Count stays 4 and no second exception is written
  Projector->>Topic: Commit the offset
```

## Decision for each record

A failed apply is a bad body, an unknown type, or a sale quantity of 0. The running Projector waits `200 * attempt` milliseconds between tries. After five failures it copies the original record to `ops.dlq.v1` and then commits the offset.

```mermaid
flowchart TD
  read[Read one record]
  apply[Try to apply it]
  ok{Did apply succeed?}
  dup{Is this event id already stored?}
  move[Add or subtract the quantity]
  cross{Did the count cross below 10?}
  alert[Write the low-stock exception and publish it]
  commit[Commit the offset]
  tries{Is this the fifth failure?}
  again[Log a warning and try again]
  dlq["Publish ops.dlq.poison on ops.dlq.v1"]

  read --> apply
  apply --> ok
  ok -->|yes| dup
  dup -->|yes| commit
  dup -->|no| move
  move --> cross
  cross -->|yes| alert
  cross -->|no| commit
  alert --> commit
  ok -->|no| tries
  tries -->|no| again
  again --> apply
  tries -->|yes| dlq
  dlq --> commit
```

```mermaid
sequenceDiagram
  participant Topic as retail.pos.v1
  participant Projector
  participant Dlq as ops.dlq.v1

  Topic->>Projector: Body is not JSON, key STORE-01:SKU-100
  loop Tries 1 to 5
    Projector->>Projector: Apply fails, log a warning
  end
  Projector->>Dlq: ops.dlq.poison, attempts 5, original body
  Projector->>Topic: Commit the offset
```

Nothing in this phase copies a dead letter back onto the retail topic. Redpanda Console shows it under `ops.dlq.v1`.

## Counts these diagrams use

Seed at `STORE-01`. Both SKUs stay above 10, so seed writes no exception.

| Event | SKU | Count after |
| --- | --- | --- |
| Receipt of 24, `evt-inv-seed-sku-100` | SKU-100 | 24 |
| Receipt of 80, `evt-inv-seed-sku-200` | SKU-200 | 80 |
| Sale `SO-1001` qty 2, `evt-pos-seed-so-1001` | SKU-100 | 22 |

Proof that the line is a crossing. Stock is 24 before the sale. The sale id is applied twice.

| Delivery | SKU-100 | Exception |
| --- | --- | --- |
| Sale qty 20, first time | 4 | One low-stock record |
| Same sale id again | 4 | No second record |

Live Compose proof. A new SKU at `STORE-PROOF` starts at 0. Receiving 7 does not cross the line, because 0 was already below 10.

| Delivery | Count | ProcessedEvents |
| --- | --- | --- |
| Receipt of 7, published and applied twice | 7 | One row for that event id |
