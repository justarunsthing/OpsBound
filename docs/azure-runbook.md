# Azure runbook

`deploy/bicep/main.bicep` describes a hosted trial in UK South. Nothing in CI deploys it. Azure OpenAI, Entra, and Key Vault are not in the file.

The file creates a Log Analytics workspace, Application Insights, a Basic registry, a Container Apps environment, Postgres Flexible Server burstable B1ms with the `vector` extension, an Event Hubs Standard namespace at 1 throughput unit with Kafka enabled, five container apps, a manual Publisher job, and a monthly budget of £100. Notifications fire at 20, 50, and 100 percent of that amount, which is £20, £50, and £100. Web uses sticky sessions. Every app scales to zero replicas when idle.

The console image now contains the ops API, the mock shop routes, and both consumers. The template still describes five container apps, so a deploy of this file would start Gateway, Mock Business Central, Projector, and Command Reader beside Web. Run Web. Leave the other four at zero replicas until the template is reduced to that one app. The manual Deploy workflow still builds every Dockerfile. The image to run is `opsbound-web`.

The default container image is a placeholder. Build the real images with the manual **Deploy** workflow after `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, and `ACR_NAME` exist as repository secrets, then set `containerImage` to the registry tag and deploy the bicep.

Event Hub names in the file match the topic strings in code, including the dots. The portal rejects a dot in an event hub name. Settle that name before the first hosted deploy. Do not rename the topics in code until the hosted name is chosen.

## Start

```powershell
az group create --name rg-opsbound-demo --location uksouth
az deployment group create --resource-group rg-opsbound-demo --template-file deploy/bicep/main.bicep --parameters contactEmail=you@example.com postgresPassword='<password>'
```

The Web app then needs the Postgres connection string and `Kafka:BootstrapServers` for the namespace (`*.servicebus.windows.net:9093`), `Kafka:SecurityProtocol` `SaslSsl`, `Kafka:SaslMechanism` `Plain`, `Kafka:SaslUsername` `$ConnectionString`, and `Kafka:SaslPassword` set as a Container Apps secret. Leave `Gateway:BaseUrl` and `MockBc:BaseUrl` empty so those calls stay in the Web process. The password does not belong in the repo.

## Stop

Set the Web replicas to 0. That is already the minimum in the template, so an idle environment scales the apps down. Postgres Flexible Server and Event Hubs keep billing while the resources exist.

To pause the broker, delete the Event Hubs namespace. To pause the database, stop the flexible server from the portal. Deleting a topic or a container app does not stop the namespace or the server.

## Destroy

```powershell
az group delete --name rg-opsbound-demo --yes
```

Deleting the resource group removes the registry, the environment, Postgres, Event Hubs, and the budget scoped to that group. Confirm the budget resource is gone in Cost Management. A namespace left behind continues to bill.
