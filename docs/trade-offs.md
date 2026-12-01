# Trade-offs

Choices already in this repo, and what they cost.

## Kafka, not a queue

Retail sales and approved commands are a log. `retail.pos.v1` and `retail.inventory.v1` stay available for the Projector. `ops.agent.commands.v1` stays available for the Command Reader. A second reader can start at the beginning and build its own view. A queue such as Azure Service Bus hands each message to one consumer and then removes it, so a second projection of the same sale is a second subscription you design up front.

The cost is a broker, retention, and a consumer group per reader. Locally that broker is Redpanda. A hosted environment uses Azure Event Hubs with the same topic names and the same client. The Command Reader uses group `opsbound-commands`, separate from the Projector group `opsbound-inventory`, so the two workers do not share partitions.

## pgvector, not Azure AI Search

The policy set is four short files. Each heading is one chunk, stored in Postgres with a 1536-number vector on the same row. Search is a cosine distance on that column. There is no second index to keep in step with the table.

Azure AI Search earns its place for a large corpus, a managed semantic ranker, or a search service the rest of the estate already runs. This build does not use it. The mock embedder is a stand-in until an Azure OpenAI key is set. After that key is set, the policies have to be ingested again so the stored vectors and the question use the same embedder.

## Blazor Interactive Server

The console keeps a circuit on the server that rendered the page. One process serves the pages and the ops API. More than one web instance needs affinity, so a later request reaches the server that holds that circuit. The browser does not talk to Kafka or Postgres. The pages call the ops API on this same process.

## Tear down Event Hubs

A namespace bills for as long as it exists. Deleting a topic or a deployment leaves the namespace in place. When a hosted trial is finished, delete the Event Hubs namespace. Prefer Standard throughput. Provisioned throughput is a standing monthly charge and is the wrong size for this console.

## The tool loop

The agent calls an allow-list. Reads return data. Drafts insert one `Pending` approval and stop. The model does not publish to Kafka. A person does, by approving. Semantic Kernel could host that same loop. The approval row would still sit outside the model, because the gate is the product rule, not a feature of the library. The chat model in this repo is a script for one question until a chat deployment is configured.
