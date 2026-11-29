# Returns

Synthetic demo policy. These rules are not a real store procedure.

## A return adds stock

A return increases projected on-hand stock by the returned quantity. A sale decreases it. The two are different events. A return uses line type return. A sale uses line type sale.

Accept a return only for a SKU this store sells. `SKU-100` is the Wool beanie at 18.00. `SKU-200` is the Canvas tote at 12.00. Both are stocked at `STORE-01`.

## Refund

Refund the selling price times the returned quantity. A beanie return of 1 refunds 18.00. A tote return of 1 refunds 12.00. Do not refund a Paid amount twice, and do not refund more units than the customer bought.

## What not to do

Do not treat a return as a new sale. Do not lower the stock count when goods come back. A return that lifts the count from below 10 to 10 or more does not, by itself, clear a reorder proposal that was already raised.
