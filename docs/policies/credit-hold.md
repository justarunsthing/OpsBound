# Credit hold

Synthetic demo policy. These rules are not a real credit procedure.

## Who is on hold

A customer with credit hold true cannot take more credit. Ledger Street (`CUST-1003`) is on credit hold. Harbour Market (`CUST-1001`) is not. Bright Goods (`CUST-1002`) is not.

These examples are written for 29 November 2026. Ledger Street invoice `INV-2005` for 300.00 is Open and was due on 20 November 2026. Being a few days overdue is not a reason to lift the hold. Bright Goods invoice `INV-2003` for 90.00 is Open and due on 18 December 2026, and that customer is not on hold.

## What is blocked

Do not open a new sales order for a customer on hold. Do not raise the credit limit. Do not draft a chase email that offers more time or more stock. Collections for an overdue invoice still follow the collections policy, and the hold stays in place.

## What not to do

Do not clear the hold because an invoice is small or not yet due. A person has to decide to release it. Releasing a hold is a proposal, not an automatic change.
