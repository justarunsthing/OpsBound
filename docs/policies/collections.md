# Collections

Synthetic demo policy. These rules are not a real finance procedure.

## When an invoice is overdue

An invoice is overdue when its status is Open and its due date is before today. A Paid invoice is never chased. An Open invoice that is not yet due is not chased.

Harbour Market (`CUST-1001`) invoice `INV-2001` for 1250.00 was due on 2025-11-01 and is the overdue example. Invoice `INV-2002` for 480.00 is Open and due on 2026-08-01, so it is not overdue. Invoice `INV-2004` for 50.00 is Paid.

## How to chase

Write a short chase email that names the customer, the invoice number, the open amount, and the due date. One email covers one overdue invoice. Do not include invoices that are Paid or not yet due.

The email is a draft. Sending it waits for a person to approve it.

## What not to do

Do not write off a balance. Do not change the invoice status. Do not promise a payment plan. A customer on credit hold is covered by the credit hold policy, not by a softer chase.
