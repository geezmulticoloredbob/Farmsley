// Farmsley's Azure resources: App Service plan, web app, budget alert and backup storage.

@description('Azure region. Defaults to the resource group\'s region (Australia East).')
param location string = resourceGroup().location

@description('Base name for the resources.')
param appName string = 'farmsley'

@description('Email of the first admin account, created on first start.')
param adminEmail string

@secure()
@description('Temporary password for the first admin. Only give it on the first deploy.')
param adminPassword string = ''

@description('Monthly spending limit for this resource group, in your billing currency (AUD).')
param monthlyBudget int = 30

// GitHub puts the account and repo IDs in its sign-in tokens, so a deleted and re-created repo with the
// same name can't deploy here. Find them with: gh api repos/OWNER/NAME --jq "[.owner.id, .id]"
@description('GitHub repository allowed to deploy, as owner@ownerId/name@repoId.')
param githubRepo string = 'geezmulticoloredbob@110141844/Farmsley@1432742691'

resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: '${appName}-plan'
  location: location
  kind: 'linux'
  sku: {
    name: 'B1'
    tier: 'Basic'
  }
  properties: {
    reserved: true
  }
}

resource app 'Microsoft.Web/sites@2024-04-01' = {
  name: appName
  location: location
  kind: 'app,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    clientAffinityEnabled: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true
      webSocketsEnabled: true
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      healthCheckPath: '/healthz'
      appSettings: concat([
        { name: 'TZ', value: 'Australia/Perth' }
        { name: 'ConnectionStrings__DefaultConnection', value: 'DataSource=/home/data/app.db;Cache=Shared' }
        { name: 'Seed__Users__0__Email', value: adminEmail }
        { name: 'Backup__ContainerUri', value: '${storage.properties.primaryEndpoints.blob}backups' }
        { name: 'Seed__Users__0__Admin', value: 'true' }
      ], empty(adminPassword) ? [] : [
        { name: 'Seed__Users__0__Password', value: adminPassword }
      ])
    }
  }
}

output url string = 'https://${app.properties.defaultHostName}'

resource budget 'Microsoft.Consumption/budgets@2023-05-01' = {
  name: '${appName}-monthly'
  properties: {
    category: 'Cost'
    amount: monthlyBudget
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: '2026-12-01'
    }
    notifications: {
      actual80: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 80
        thresholdType: 'Actual'
        contactEmails: [ adminEmail ]
      }
      forecast100: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: [ adminEmail ]
      }
    }
  }
}
// Backups: a private storage account with a "backups" container. Names must be 3-24 lowercase
// letters and digits, unique across Azure, so a hash of the resource group is added.
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: take('${appName}${uniqueString(resourceGroup().id)}', 24)
  location: location
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource backups 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'backups'
  properties: { publicAccess: 'None' }
}


// Delete backups after 30 days so storage doesn't grow forever.
resource cleanup 'Microsoft.Storage/storageAccounts/managementPolicies@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    policy: {
      rules: [
        {
          name: 'delete-old-backups'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: { blobTypes: ['blockBlob'], prefixMatch: ['backups/'] }
            actions: { baseBlob: { delete: { daysAfterModificationGreaterThan: 30 } } }
          }
        }
      ]
    }
  }
}

// Let the web app's identity write to the backups container (and nothing else). No storage key needed.
var blobDataContributor = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'ba92f5b4-2d11-453d-a403-e96b0029c9fe')

resource appCanWriteBackups 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(backups.id, app.id, blobDataContributor)
  scope: backups
  properties: {
    roleDefinitionId: blobDataContributor
    principalId: app.identity.principalId
    principalType: 'ServicePrincipal'
  }
}


// GitHub Actions signs in as this identity with OIDC: GitHub vouches for the workflow run, so no password
// or secret is stored anywhere. Only runs from the main branch of the repo are trusted.
resource deployer 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: '${appName}-github-deploy'
  location: location
}

resource deployerTrustsGitHub 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: deployer
  name: 'github-main'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: 'repo:${githubRepo}:ref:refs/heads/main'
    audiences: ['api://AzureADTokenExchange']
  }
}

// Website Contributor on the web app only: enough to deploy code, nothing else.
var websiteContributor = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'de139f84-1756-47ae-9be6-808fbbe84772')

resource deployerCanDeploy 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(app.id, deployer.id, websiteContributor)
  scope: app
  properties: {
    roleDefinitionId: websiteContributor
    principalId: deployer.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The three IDs GitHub needs, to store as repository variables (they're identifiers, not secrets).
output deployClientId string = deployer.properties.clientId
output tenantId string = tenant().tenantId
output subscriptionId string = subscription().subscriptionId
