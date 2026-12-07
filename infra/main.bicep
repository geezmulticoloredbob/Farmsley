// Farmsley's Azure resources: App Service plan, web app and budget alert.

@description('Azure region. Defaults to the resource group\'s region (Australia East).')
param location string = resourceGroup().location

@description('Base name for the resources.')
param appName string = 'farmsley'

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

@description('Email of the first admin account, created on first start.')
param adminEmail string

@secure()
@description('Temporary password for the first admin. Only give it on the first deploy.')
param adminPassword string = ''

resource app 'Microsoft.Web/sites@2024-04-01' = {
  name: appName
  location: location
  kind: 'app,linux'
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
        { name: 'Seed__Users__0__Admin', value: 'true' }
      ], empty(adminPassword) ? [] : [
        { name: 'Seed__Users__0__Password', value: adminPassword }
      ])
    }
  }
}

output url string = 'https://${app.properties.defaultHostName}'

@description('Monthly spending limit for this resource group, in your billing currency (AUD).')
param monthlyBudget int = 30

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
