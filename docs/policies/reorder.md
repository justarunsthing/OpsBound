# Reorder

Synthetic demo policy. These rules are not a real purchasing procedure.

## When to propose a reorder

Projected on-hand stock for a store and SKU starts at 0. A delivery adds the quantity received. A sale subtracts the quantity sold. A return adds the quantity returned.

Propose a reorder only when that count moves from 10 or more to below 10. A count that was already below 10 does not raise a new reorder. Receiving stock up to 7 does not raise one, because the count never crossed the line.

`STORE-01` carries `SKU-100` Wool beanie and `SKU-200` Canvas tote. Seed stock of 22 beanies and 80 totes is above 10, so seed data alone does not propose a reorder.

## What the proposal contains

Name the store, the SKU, the count before, the count after, and the event that caused the drop. Ask for enough units to bring the count back to 10. Do not choose a supplier, a price, or a delivery date.

## What not to do

Do not post a purchase order. Do not change on-hand stock. The proposal waits for a person to approve it. The same stock event is counted once, so a repeated event must not create a second proposal.
