// Hosted shape for a later trial. This file is not deployed by CI.
// It does not create Azure OpenAI, Entra, or Key Vault.
// Passwords stay parameters. Container Apps stores them as secrets on the app.
// The default image is a placeholder. Point containerImage at the registry after the images exist.
// Event Hub names below match the topic strings in code. The portal rejects a dot in an event hub name.
// Resolve that before the first hosted deploy. See docs/azure-runbook.md.

param location string = 'uksouth'
param contactEmail string
@secure()
param postgresPassword string
param containerImage string = 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
param budgetStart string = '2026-12-01'

var suffix = uniqueString(resourceGroup().id)
var topics = [
  'retail.pos.v1'
  'retail.inventory.v1'
  'ops.exceptions.v1'
  'ops.agent.commands.v1'
  'ops.dlq.v1'
]
var apps = [
  { name: 'web', external: true, affinity: 'sticky' }
  { name: 'gateway', external: true, affinity: 'none' }
  { name: 'mockbc', external: false, affinity: 'none' }
  { name: 'projector', external: false, affinity: 'none' }
  { name: 'commandreader', external: false, affinity: 'none' }
]

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-opsbound-${suffix}'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-opsbound-${suffix}'
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
  }
}

resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cropsbound${take(suffix, 8)}'
  location: location
  sku: { name: 'Basic' }
  properties: {
    adminUserEnabled: false
  }
}

resource env 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: 'cae-opsbound-${suffix}'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: 'psql-opsbound-${take(suffix, 10)}'
  location: location
  sku: {
    name: 'Standard_B1ms'
    tier: 'Burstable'
  }
  properties: {
    version: '16'
    administratorLogin: 'opsbound'
    administratorLoginPassword: postgresPassword
    storage: { storageSizeGB: 32 }
    backup: {
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: { mode: 'Disabled' }
  }
}

resource vector 'Microsoft.DBforPostgreSQL/flexibleServers/configurations@2024-08-01' = {
  parent: postgres
  name: 'azure.extensions'
  properties: {
    value: 'VECTOR'
    source: 'user-override'
  }
}

resource hubs 'Microsoft.EventHub/namespaces@2024-01-01' = {
  name: 'evhns-opsbound-${suffix}'
  location: location
  sku: {
    name: 'Standard'
    tier: 'Standard'
    capacity: 1
  }
  properties: {
    kafkaEnabled: true
    zoneRedundant: false
  }
}

resource topic 'Microsoft.EventHub/namespaces/eventhubs@2024-01-01' = [for name in topics: {
  parent: hubs
  name: name
  properties: {
    messageRetentionInDays: 1
    partitionCount: 3
  }
}]

resource app 'Microsoft.App/containerApps@2024-03-01' = [for item in apps: {
  name: 'ca-${item.name}'
  location: location
  identity: { type: 'SystemAssigned' }
  properties: {
    environmentId: env.id
    configuration: {
      ingress: {
        external: item.external
        targetPort: 8080
        stickySessions: { affinity: item.affinity }
      }
      secrets: [
        { name: 'postgres-password', value: postgresPassword }
      ]
    }
    template: {
      containers: [
        {
          name: item.name
          image: containerImage
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          env: [
            { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
}]

resource publisher 'Microsoft.App/jobs@2024-03-01' = {
  name: 'caj-publisher'
  location: location
  properties: {
    environmentId: env.id
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 600
      replicaRetryLimit: 0
    }
    template: {
      containers: [
        {
          name: 'publisher'
          image: containerImage
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
        }
      ]
    }
  }
}

resource budget 'Microsoft.Consumption/budgets@2023-11-01' = {
  name: 'opsbound-monthly'
  properties: {
    category: 'Cost'
    amount: 100
    timeGrain: 'Monthly'
    timePeriod: { startDate: budgetStart }
    notifications: {
      at20: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 20
        contactEmails: [contactEmail]
        thresholdType: 'Actual'
      }
      at50: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 50
        contactEmails: [contactEmail]
        thresholdType: 'Actual'
      }
      at100: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        contactEmails: [contactEmail]
        thresholdType: 'Actual'
      }
    }
  }
}

output registryName string = acr.name
output containerAppsEnvironment string = env.name
output postgresServer string = postgres.name
output eventHubsNamespace string = hubs.name
output publisherJob string = publisher.name
output budgetName string = budget.name
output vectorConfig string = vector.name
