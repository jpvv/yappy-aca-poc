targetScope = 'resourceGroup'

param prefix string = 'yappypoc'
param location string = resourceGroup().location
param environment string = 'poc'

var vnetName = 'vnet-${prefix}'
var lawName = 'law-${prefix}'
var appiName = 'appi-${prefix}'
var sbName = 'sb-${prefix}'
var acrName = 'acr${replace(prefix, '-', '')}'
var caeName = 'cae-${prefix}'
var stgName = 'st${replace(prefix, '-', '')}'
var kvName = 'kv-${prefix}'
var idName = 'id-${prefix}-worker'

// Log Analytics Workspace
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: lawName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Application Insights
resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appiName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery: 'Enabled'
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Virtual Network
resource vnet 'Microsoft.Network/virtualNetworks@2023-09-01' = {
  name: vnetName
  location: location
  properties: {
    addressSpace: {
      addressPrefixes: [
        '10.0.0.0/16'
      ]
    }
    subnets: [
      {
        name: 'aca-subnet'
        properties: {
          addressPrefix: '10.0.1.0/24'
          delegations: [
            {
              name: 'delegation'
              properties: {
                serviceName: 'Microsoft.App/environments'
              }
            }
          ]
        }
      }
      {
        name: 'pe-subnet'
        properties: {
          addressPrefix: '10.0.2.0/24'
          privateEndpointNetworkPolicies: 'Disabled'
          privateLinkServiceNetworkPolicies: 'Enabled'
        }
      }
    ]
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Container Registry
resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: acrName
  location: location
  sku: {
    name: 'Standard'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    adminUserEnabled: true
    publicNetworkAccess: 'Enabled'
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// User-Assigned Managed Identity
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: idName
  location: location
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Storage Account (for file shares, etc.)
resource storage 'Microsoft.Storage/storageAccounts@2023-01-01' = {
  name: stgName
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    accessTier: 'Hot'
    allowBlobPublicAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Storage File Share
resource fileShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2023-01-01' = {
  name: '${storage.name}/default/yappy'
  properties: {
    shareQuota: 100
    accessTier: 'Hot'
  }
}

// Key Vault
resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: kvName
  location: location
  properties: {
    tenantId: subscription().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
    publicNetworkAccess: 'Enabled'
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Container Apps Environment
resource containerAppsEnv 'Microsoft.App/managedEnvironments@2023-11-02-preview' = {
  name: caeName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: listKeys(logAnalytics.id, '2023-09-01').primarySharedKey
      }
    }
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Service Bus Namespace
resource sbNamespace 'Microsoft.ServiceBus/namespaces@2023-01-01-preview' = {
  name: sbName
  location: location
  sku: {
    name: 'Basic'
    tier: 'Basic'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    disableLocalAuth: false
  }
  tags: {
    environment: environment
    project: 'yappy-poc'
  }
}

// Service Bus Queue
resource sbQueue 'Microsoft.ServiceBus/namespaces/queues@2023-01-01-preview' = {
  parent: sbNamespace
  name: 'yappy-tasks'
  properties: {
    lockDuration: 'PT5M'
    maxSizeInMegabytes: 1024
    requiresDuplicateDetection: false
    requiresSession: false
    defaultMessageTimeToLive: 'P14D'
    deadLetteringOnMessageExpiration: true
    duplicateDetectionHistoryTimeWindow: 'PT10M'
    maxDeliveryCount: 5
    enablePartitioning: false
    enableExpress: false
  }
}

// Service Bus Authorization Rule
resource sbAuthRule 'Microsoft.ServiceBus/namespaces/authorizationRules@2023-01-01-preview' = {
  parent: sbNamespace
  name: 'YappyWorkerRule'
  properties: {
    rights: [
      'Listen'
      'Send'
      'Manage'
    ]
  }
}

// Role Assignment: Managed Identity -> ACR (Pull Images)
resource roleAcrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: acr
  name: guid(acr.id, identity.id, 'AcrPull')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-6e2dd10389fd')
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// Role Assignment: Managed Identity -> Key Vault (Read Secrets)
resource roleKvRead 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: keyVault
  name: guid(keyVault.id, identity.id, 'KvRead')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// Role Assignment: Managed Identity -> Service Bus
resource roleSbListen 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: sbNamespace
  name: guid(sbNamespace.id, identity.id, 'SbListen')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4f6d3b9b-027b-4f4c-9142-0e5a2a2247ff')
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// Outputs
output containerRegistryUrl string = acr.properties.loginServer
output containerRegistryName string = acr.name
output serviceBusNamespace string = sbNamespace.name
output serviceBusQueueName string = sbQueue.name
output serviceBusConnectionString string = listKeys(sbAuthRule.id, '2023-01-01-preview').primaryConnectionString
output storageAccountName string = storage.name
output keyVaultName string = keyVault.name
output keyVaultUri string = keyVault.properties.vaultUri
output logAnalyticsWorkspaceName string = logAnalytics.name
output logAnalyticsWorkspaceId string = logAnalytics.id
output containerAppsEnvironmentName string = containerAppsEnv.name
output containerAppsEnvironmentId string = containerAppsEnv.id
output managedIdentityId string = identity.id
output managedIdentityPrincipalId string = identity.properties.principalId
output managedIdentityClientId string = identity.properties.clientId
output vnetId string = vnet.id
output location string = location
output environment string = environment
output prefix string = prefix
